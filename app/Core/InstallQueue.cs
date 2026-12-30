using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.ExtendedExecution;
using Windows.Storage;
using Windows.System.Display;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Sideload.Core
{
    public enum State { Waiting, Working, Done, Passed, Failed, Cancelled }

    public sealed class Job : INotifyPropertyChanged
    {
        public readonly Item Item;
        private State state;
        private string status = "waiting";
        private double part;
        public CancellationTokenSource Stop = new CancellationTokenSource();
        private string more;

        public Job(Item item)
        {
            Item = item;
            item.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Item.Title) || e.PropertyName == nameof(Item.Icon)) Changed(e.PropertyName); };
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string name = null) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }

        public string Title { get { return Item.Title; } }
        public ImageSource Icon { get { return Item.Icon; } }
        public string Glyph { get { return Item.Glyph; } }
        public string More { get { return more; } set { more = value; Changed(); Changed(nameof(MoreVisible)); } }
        public Visibility MoreVisible { get { return more == null ? Visibility.Collapsed : Visibility.Visible; } }
        public string Status { get { return status; } set { if (status == value) return; status = value; Changed(); } }
        public double Part { get { return part; } set { part = value; Changed(); Changed(nameof(Percent)); Changed(nameof(Busy)); } }
        // Windows hasn't said how far it is, so the bar moves by itself.
        public bool Busy { get { return state == State.Working && part == 0; } }
        public string Percent { get { return state == State.Working && part > 0 ? (int)(part * 100) + "%" : ""; } }

        public State State
        {
            get { return state; }
            set { state = value; Changed(); Changed(nameof(Mark)); Changed(nameof(StatusBrush)); Changed(nameof(Percent)); Changed(nameof(BarVisible)); Changed(nameof(CancelVisible)); Changed(nameof(Busy)); }
        }

        public string Mark { get { return state == State.Done ? "\uE73E" : state == State.Failed ? "\uE783" : state == State.Passed ? "\uE8A7" : ""; } }
        public Brush StatusBrush { get { return Controls.Look.Brush(state == State.Failed ? "WarnBrush" : state == State.Done ? "AccentLightBrush" : "QuietBrush"); } }
        public Visibility BarVisible { get { return state == State.Working ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility CancelVisible { get { return state < State.Done ? Visibility.Visible : Visibility.Collapsed; } }
        public string CancelName { get { return "cancel " + Title; } }
        public override string ToString() { return Title + ", " + status; }
    }

    // Installs one package after another and keeps going while you look at other pages. Windows' engine only does one at a time anyway.
    public sealed class InstallQueue
    {
        public static InstallQueue Current;

        private readonly CoreDispatcher ui;
        private readonly IInstaller installer;
        public readonly ObservableCollection<Job> Jobs = new ObservableCollection<Job>();
        public bool Running { get; private set; }
        public Job Now { get; private set; }
        public event Action Changed;

        public InstallQueue(CoreDispatcher ui, IInstaller installer) { this.ui = ui; this.installer = installer; }

        public int Finished { get { return Jobs.Count(j => j.State >= State.Done); } }
        public int Failed { get { return Jobs.Count(j => j.State == State.Failed); } }
        public int Cancelled { get { return Jobs.Count(j => j.State == State.Cancelled); } }

        // Counted by size, so one big game doesn't sit at "7 of 8" for ages.
        public double Progress
        {
            get
            {
                double all = 0, done = 0;
                foreach (var job in Jobs)
                {
                    double weight = Math.Max(1, job.Item.Size) + 2 * 1024 * 1024;
                    all += weight;
                    done += job.State >= State.Done ? weight : weight * job.Part;
                }
                return all == 0 ? 0 : done / all;
            }
        }

        public void Add(IEnumerable<Item> items)
        {
            if (!Running) Jobs.Clear();
            // Certificates first, so the packages they sign are trusted. Then runtimes, then the apps that need them.
            foreach (var item in items.OrderBy(i => i.Kind == Kind.Certificate ? 0 : IsRuntime(i) ? 1 : 2))
                if (!Jobs.Any(j => j.Item.Path == item.Path && j.State < State.Done)) Jobs.Add(new Job(item));
            Start();
        }

        // Rows that were never on screen haven't been read yet, so their names have to do. The installer looks for runtimes itself too.
        private static bool IsRuntime(Item item)
        {
            if (item.Info != null) return item.Info.IsFramework;
            return item.Name.StartsWith("Microsoft.VCLibs", StringComparison.OrdinalIgnoreCase) || item.Name.StartsWith("Microsoft.NET.", StringComparison.OrdinalIgnoreCase)
                || item.Name.StartsWith("Microsoft.UI.Xaml", StringComparison.OrdinalIgnoreCase);
        }

        public void Retry()
        {
            foreach (var job in Jobs.Where(j => j.State == State.Failed || j.State == State.Cancelled)) { job.Stop = new CancellationTokenSource(); job.Part = 0; job.More = null; job.Status = "waiting"; job.State = State.Waiting; }
            Start();
        }

        // Windows takes back what it had done so far, so a cancelled app isn't left half installed.
        public void Cancel(Job job)
        {
            if (job.State == State.Waiting) { job.Status = "cancelled"; job.State = State.Cancelled; }
            else if (job.State == State.Working && !job.Stop.IsCancellationRequested) { Log.Write("  cancel pressed"); job.Status = "cancelling"; job.Stop.Cancel(); }
            Changed?.Invoke();
        }

        public void CancelAll()
        {
            foreach (var job in Jobs.OrderByDescending(j => j.State == State.Waiting).ToList()) Cancel(job);
        }

        private async void Start()
        {
            Changed?.Invoke();
            if (Running || !Jobs.Any(j => j.State == State.Waiting)) return;
            Running = true;
            var awake = new DisplayRequest();
            ExtendedExecutionSession session = null;
            try
            {
                awake.RequestActive();
                // Asks Windows to let the queue go on when you switch to another app.
                session = new ExtendedExecutionSession { Reason = ExtendedExecutionReason.Unspecified, Description = "Installing apps" };
                await Engine.Within(session.RequestExtensionAsync().AsTask(), 3, ExtendedExecutionResult.Denied);
            }
            catch (Exception) { }
            try
            {
                while ((Now = Jobs.FirstOrDefault(j => j.State == State.Waiting)) != null) await RunAsync(Now);
            }
            finally
            {
                Running = false;
                Now = null;
                try { awake.RequestRelease(); } catch (Exception) { }
                session?.Dispose();
                Changed?.Invoke();
            }
        }

        private async Task RunAsync(Job job)
        {
            job.State = State.Working;
            job.Status = "getting ready";
            Changed?.Invoke();
            int shown = -1;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Log.Write(job.Item.Name + ", " + Item.SizeText(job.Item.Size) + (job.Item.File == null ? "" : ", through the storage service"));
            Result result;
            try
            {
                result = await installer.InstallAsync(job.Item,
                    text => { var ignored = ui.RunAsync(CoreDispatcherPriority.Normal, () => { if (job.State == State.Working && !job.Stop.IsCancellationRequested) job.Status = text; }); },
                    part =>
                    {
                        int percent = (int)(part * 100);
                        if (percent == shown) return;
                        shown = percent;
                        var ignored = ui.RunAsync(CoreDispatcherPriority.Normal, () => { if (job.State == State.Working) { job.Part = part; Changed?.Invoke(); } });
                    }, job.Stop.Token);
            }
            catch (Exception e) { result = new Result { Outcome = Outcome.Failed, Code = e.HResult, Text = Problems.Explain(e.HResult, e.Message) }; }

            Log.Write("  " + result.Outcome + " after " + (int)clock.Elapsed.TotalSeconds + " s" + (result.Code == 0 ? "" : ", " + Problems.Code(result.Code)) + (shown < 0 ? ", no progress reported" : ", last at " + shown + "%"));
            job.Part = 1;
            job.More = result.Code == 0 || result.Outcome != Outcome.Failed ? null : Problems.Code(result.Code);
            job.Status = result.Text ?? "installed";
            job.State = result.Outcome == Outcome.Failed ? State.Failed : result.Outcome == Outcome.Cancelled ? State.Cancelled : result.Outcome == Outcome.HandedOver ? State.Passed : State.Done;
            if (result.Outcome == Outcome.Installed && Settings.DeleteAfter) job.Status = await DeleteAsync(job.Item) ? "installed, file deleted" : "installed, but the file couldn't be deleted";
            Changed?.Invoke();
        }

        private static async Task<bool> DeleteAsync(Item item)
        {
            try
            {
                if (item.File != null) await item.File.DeleteAsync(StorageDeleteOption.PermanentDelete);
                else await Task.Run(() => File.Delete(item.Path));
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
