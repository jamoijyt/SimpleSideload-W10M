#if MOCK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Management.Deployment;
using Windows.Storage;

namespace Sideload.Core
{
    // Installs the same runtime over and over while memory is being cleaned, and counts how often Windows' answer never arrives.
    // Runs when LocalState\lost holds the path of a signed package. Results go to LocalState\lost.log.
    public static class LostAnswers
    {
        public static async void RunIfAsked()
        {
            string folder = ApplicationData.Current.LocalFolder.Path, ask = folder + "\\lost";
            if (!File.Exists(ask)) return;
            var package = new Uri(File.ReadAllText(ask).Trim());
            File.Delete(ask);
            await Task.Run(() => LoopAsync(package, folder + "\\lost.log"));
        }

        private static async Task LoopAsync(Uri package, string log)
        {
            int lost = 0, fine = 0;
            for (int round = 0; round < 12 && lost < 3; round++)
            {
                var answer = Ask(package);
                bool came = false;
                for (int i = 0; i < 60 && !came; i++)
                {
                    GC.Collect();
                    await Task.Delay(50);
                    came = answer.IsCompleted;
                }
                if (came) fine++; else lost++;
                File.AppendAllText(log, came ? "round " + round + " answered: " + answer.Result.Outcome + " " + answer.Result.Text + "\r\n" : "round " + round + " LOST\r\n");
            }
            // And a real cancel, at different moments of an install.
            foreach (int wait in new[] { 0, 40, 120 })
            {
                await new PackageManager().RemovePackageAsync("Microsoft.Midi.GmDls_1.0.1.0_neutral__8wekyb3d8bbwe").AsTask();
                var stop = new System.Threading.CancellationTokenSource(wait);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var result = await Engine.RunAsync(() => new PackageManager().AddPackageAsync(package, null, DeploymentOptions.ForceApplicationShutdown), new Engine.Watch { Cancel = stop.Token });
                bool there = new PackageManager().FindPackagesForUserWithPackageTypes("", PackageTypes.Framework).Any(p => p.Id.Name == "Microsoft.Midi.GmDls");
                File.AppendAllText(log, "cancel after " + wait + " ms: " + result.Outcome + ", " + result.Text + ", there: " + there + ", " + clock.ElapsedMilliseconds + " ms\r\n");
                if (!there) await Engine.RunAsync(() => new PackageManager().AddPackageAsync(package, null, DeploymentOptions.ForceApplicationShutdown), new Engine.Watch());
            }
            File.AppendAllText(log, "answered " + fine + ", lost " + lost + "\r\n");
        }

        private static Task<Result> Ask(Uri package) { return Engine.RunAsync(() => new PackageManager().AddPackageAsync(package, null, DeploymentOptions.ForceApplicationShutdown), new Engine.Watch()); }
    }
}
#endif
