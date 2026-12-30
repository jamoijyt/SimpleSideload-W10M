using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Management.Deployment;

namespace Sideload.Core
{
    // Stands in for a phone, for tests on a PC. What happens depends on the file's name. The waiting, cancelling and giving up are the real ones.
    public sealed class PretendInstaller : IInstaller
    {
        public PretendInstaller() { Engine.QuietBeforeLooking = 5; Engine.QuietBeforeGivingUp = 9; Engine.WaitForCancel = 3; }

        public Task<bool> CanInstallAsync() { return Task.FromResult(true); }

        public async Task<Result> InstallAsync(Item item, Action<string> step, Action<double> progress, CancellationToken cancel)
        {
            if (item.Info == null && item.Kind == Kind.Package) item.Info = await Details.ReadAsync(item);
            step("installing");
            string name = item.Name;
            var watch = new Engine.Watch { Step = step, Progress = progress, Cancel = cancel, IsThere = () => name.Contains("unsaid") };
            var result = await Engine.RunAsync(() =>
            {
                if (name.Contains("busy")) new ManualResetEvent(false).WaitOne();      // Windows doesn't even take the package
                return AsyncInfo.Run<DeploymentResult, DeploymentProgress>(async (stop, report) =>
                {
                    int steps = (int)Math.Min(40, 8 + item.Size / 200000);
                    for (int i = 1; i <= steps; i++)
                    {
                        if (name.Contains("stubborn")) await Task.Delay(Timeout.Infinite);                       // frozen, and ignores a cancel
                        if (name.Contains("frozen") || name.Contains("unsaid")) await Task.Delay(Timeout.Infinite, stop);
                        await Task.Delay(name.Contains("slow") ? 400 : 50, stop);
                        report.Report(new DeploymentProgress { percentage = (uint)(i * 100 / steps) });
                    }
                    return null;
                });
            }, watch);
            if (result.Outcome != Outcome.Installed) return result;
            if (name.Contains("untrusted")) return Installer.Failure(unchecked((int)0x800B0109), null);
            if (item.Kind == Kind.Certificate) return new Result { Outcome = Outcome.HandedOver, Text = "opened in the phone's certificate installer" };
            return result;
        }
    }
}
