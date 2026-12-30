using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace Sideload.Core
{
    using Work = IAsyncOperationWithProgress<DeploymentResult, DeploymentProgress>;

    // Waits for Windows' package engine without ever waiting forever.
    // Version 1.0.0 could freeze here: nothing held on to the running install, so when .NET tidied up its memory halfway through,
    // the part listening for Windows' answer went with it. test/LostAnswers.cs shows it.
    public static class Engine
    {
        public const int TimedOut = unchecked((int)0x800705B4), Stopped = unchecked((int)0x800704C7);

        // Seconds. Tests make them shorter.
        public static int QuietBeforeLooking = 15, QuietBeforeGivingUp = 300, WaitForCancel = 12;

        private static readonly HashSet<object> held = new HashSet<object>();

        public sealed class Watch
        {
            public Action<double> Progress;
            public Action<string> Step;               // told every second how long it's been
            public Func<bool> IsThere;                // is the app installed already, whatever Windows says?
            public long Size;
            public CancellationToken Cancel;
        }

        public static async Task<Result> RunAsync(Func<Work> start, Watch watch)
        {
            // Asking can take a while when Windows is busy, so it's never done on the screen's thread.
            var asking = Task.Run(start);
            int seconds = 0;
            while (!asking.IsCompleted)
            {
                await Task.WhenAny(asking, Task.Delay(1000)).ConfigureAwait(false);
                if (asking.IsCompleted) break;
                seconds++;
                watch.Step?.Invoke("waiting for Windows  \u00B7  " + Time(seconds));
                if (!watch.Cancel.IsCancellationRequested && seconds < QuietBeforeGivingUp) continue;
                // It can't be called back before Windows has taken it, so that happens the moment it does.
                var ignored = asking.ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion) try { t.Result.Cancel(); } catch (Exception) { } else { var seen = t.Exception; } });
                return watch.Cancel.IsCancellationRequested ? Cancelled(false) : GaveUp();
            }
            Work work;
            try { work = await asking.ConfigureAwait(false); }
            catch (Exception e) { return Installer.Failure(e.HResult, e.Message); }

            lock (held) held.Add(work);
            try { return await WatchAsync(work, watch).ConfigureAwait(false); }
            finally { lock (held) held.Remove(work); }
        }

        private static async Task<Result> WatchAsync(Work work, Watch watch)
        {
            var done = new TaskCompletionSource<bool>();
            uint last = 0;
            int quiet = 0, seconds = 0, cancelling = -1;
            // A gigabyte gets about 17 minutes more, for phones that report no progress at all.
            long patience = QuietBeforeGivingUp + watch.Size / (1024 * 1024);
            work.Progress = (o, p) =>
            {
                if (p.percentage == last) return;
                last = p.percentage;
                Interlocked.Exchange(ref quiet, 0);
                watch.Progress?.Invoke(Math.Min(100, p.percentage) / 100.0);
            };
            work.Completed = (o, status) => done.TrySetResult(true);

            // The seconds are counted, not read off the clock, so time the phone spends asleep doesn't count against an install.
            while (true)
            {
                using (var stop = new CancellationTokenSource())
                {
                    var second = Task.Delay(1000, stop.Token);
                    if (cancelling < 0 && watch.Cancel.CanBeCanceled)
                    {
                        var cancelled = new TaskCompletionSource<bool>();
                        using (watch.Cancel.Register(() => cancelled.TrySetResult(true))) await Task.WhenAny(done.Task, second, cancelled.Task).ConfigureAwait(false);
                    }
                    else await Task.WhenAny(done.Task, second).ConfigureAwait(false);
                    stop.Cancel();
                }
                // Asked directly as well, in case the answer went missing while the phone was asleep.
                if (done.Task.IsCompleted || work.Status != AsyncStatus.Started) return Read(work);

                seconds++;
                int silence = Interlocked.Increment(ref quiet);
                if (watch.Cancel.IsCancellationRequested)
                {
                    if (cancelling < 0) { cancelling = 0; Log.Write("  asking Windows to cancel"); try { work.Cancel(); } catch (Exception) { } }
                    else if (++cancelling >= WaitForCancel) { Log.Write("  Windows didn't react to the cancel"); return Cancelled(false); }
                    watch.Step?.Invoke("cancelling");
                    continue;
                }
                if (silence >= QuietBeforeLooking && silence % 10 == 5 && watch.IsThere != null && await Within(Task.Run(watch.IsThere), 8, false).ConfigureAwait(false))
                {
                    Log.Write("  it's installed, though Windows never said so");
                    return new Result { Outcome = Outcome.Installed, Text = "installed" };
                }
                if (silence > patience)
                {
                    Log.Write("  gave up after " + Time(silence) + " without news, at " + last + "%");
                    try { work.Cancel(); } catch (Exception) { }
                    return GaveUp();
                }
                watch.Step?.Invoke((last >= 100 ? "finishing" : "installing") + "  \u00B7  " + Time(seconds)
                    + (silence < 45 ? "" : silence < 120 ? "  \u00B7  big apps can take a while" : "  \u00B7  no news from Windows for " + Time(silence)));
            }
        }

        private static Result Read(Work work)
        {
            try
            {
                if (work.Status == AsyncStatus.Completed) return new Result { Outcome = Outcome.Installed };
                if (work.Status == AsyncStatus.Canceled) return Cancelled(true);
                int code = work.ErrorCode == null ? unchecked((int)0x80004005) : work.ErrorCode.HResult;
                if (code == Stopped) return Cancelled(true);
                string text;
                try { text = work.GetResults().ErrorText; }
                catch (Exception e) { text = e.Message; }
                return Installer.Failure(code, text);
            }
            catch (Exception e) { return Installer.Failure(e.HResult, e.Message); }
        }

        public static Result Cancelled(bool clean)
        {
            return new Result { Outcome = Outcome.Cancelled, Code = Stopped, Text = clean ? "cancelled" : "cancelled, though Windows may still finish it" };
        }

        private static Result GaveUp() { return new Result { Outcome = Outcome.Failed, Code = TimedOut, Text = Problems.Explain(TimedOut, null) }; }

        // For questions that should be quick. If Windows doesn't answer in time, the usual answer stands in.
        public static async Task<T> Within<T>(Task<T> task, int seconds, T usual)
        {
            if (await Task.WhenAny(task, Task.Delay(seconds * 1000)).ConfigureAwait(false) == task && task.Status == TaskStatus.RanToCompletion) return task.Result;
            var ignored = task.ContinueWith(t => { var seen = t.Exception; });
            return usual;
        }

        public static string Time(int seconds) { return seconds / 60 + ":" + (seconds % 60).ToString("00"); }
    }
}
