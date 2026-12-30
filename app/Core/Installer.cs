using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;
using Windows.Security.Cryptography.Certificates;
using Windows.Storage;
using Windows.System;

namespace Sideload.Core
{
    public enum Outcome { Installed, AlreadyNewer, HandedOver, Failed, Cancelled }

    public sealed class Result
    {
        public Outcome Outcome;
        public int Code;
        public string Text;
    }

    public interface IInstaller
    {
        Task<bool> CanInstallAsync();
        Task<Result> InstallAsync(Item item, Action<string> step, Action<double> progress, CancellationToken cancel);
    }

    // Installs through Windows' own package engine, which reads the file where it lies. Nothing is copied first, and nothing pops up.
    public sealed class Installer : IInstaller
    {
        // Windows 10 Mobile's own option for packages that aren't signed. A phone only takes about 20 apps installed this way,
        // so it's only used after the normal way was refused. Windows on a PC doesn't know it.
        private const DeploymentOptions Unsigned = (DeploymentOptions)0x8000;

        private const int Denied = unchecked((int)0x80070005), Invalid = unchecked((int)0x80070057), Newer = unchecked((int)0x80073D06);
        // Trying again a different way can't help with these.
        private static readonly uint[] final = { 0x80070070, 0x80073CF4, 0x80073CFB, 0x80073CFD, 0x80073D01, 0x80073D06, 0x80073D10, 0x80073CF3, 0x800705B4 };
        // These can mean the engine couldn't get at the file, which a copy on the phone puts right.
        private static readonly uint[] unreachable = { 0x80073CF0, 0x80070002, 0x80070003, 0x80070005, 0x80070015, 0x80073CF9, 0x80004005 };

        // Null until it's known. Only a phone with the capability part of the interop unlock lets an app install others.
        public static bool? Direct { get; private set; }

        public async Task<bool> CanInstallAsync()
        {
            // Asks for a file that isn't there. "Access denied" means installing isn't allowed at all, and any other error means it is.
            // Just after the app wakes up the first answer can be wrong, so a refusal is asked about again.
            var nothing = new Uri(ApplicationData.Current.LocalFolder.Path + "\\nothing.appx");
            for (int i = 0; ; i++)
            {
                var question = Engine.RunAsync(() => new PackageManager().AddPackageAsync(nothing, null, DeploymentOptions.None), new Engine.Watch());
                var answer = await Engine.Within(question, 10, null);
                // No answer at all means Windows is busy, not that it refuses.
                if (answer == null || answer.Code != Denied) { if (answer != null) Direct = true; Log.Write("direct installs: " + (answer == null ? "no answer" : "on")); return true; }
                if (i == 2) { Direct = false; Log.Write("direct installs: refused"); return false; }
                await Task.Delay(700);
            }
        }

        public async Task<Result> InstallAsync(Item item, Action<string> step, Action<double> progress, CancellationToken cancel)
        {
            if (item.Kind == Kind.Certificate) return await CertificateAsync(item, step, cancel);
            if (Direct != true && !await CanInstallAsync())
            {
                step("waiting for the phone's own installer");
                return await HandOver.OpenAsync(item, cancel) ?? new Result { Outcome = Outcome.HandedOver, Text = "passed to the phone's installer" };
            }

            var info = item.Info ?? (item.Info = await Details.ReadAsync(item));
            step("looking for what it needs");
            var needs = await Engine.Within(Task.Run(() => FindNeedsAsync(item, info, cancel)), 45, new List<Uri>());
            var volume = await Engine.Within(Task.Run(() => PickVolume(info)), 15, null);
            if (cancel.IsCancellationRequested) return Engine.Cancelled(true);
            if (needs.Count > 0) Log.Write("  with " + string.Join(", ", needs.Select(n => Path.GetFileName(n.LocalPath))));
            var started = DateTimeOffset.Now.AddSeconds(-5);
            var watch = new Engine.Watch { Progress = progress, Step = step, Size = item.Size, Cancel = cancel, IsThere = () => IsThere(info, started) };
            step("installing");
            var result = await TryAllAsync(item.Path, needs, volume, watch);
            // Having a newer runtime is fine. Having a newer app means this one wasn't installed.
            if (result.Outcome == Outcome.AlreadyNewer && !info.IsFramework) return new Result { Outcome = Outcome.Failed, Code = Newer, Text = Problems.Explain(Newer, null) };
            if (result.Outcome != Outcome.Failed || result.Code == Engine.TimedOut) return result;
            if (volume != null && Array.IndexOf(final, unchecked((uint)result.Code)) < 0)
            {
                step("trying the phone's usual storage");
                var again = await TryAllAsync(item.Path, needs, null, watch);
                if (again.Outcome != Outcome.Failed) return again;
            }
            // Older versions of Windows 10 Mobile only know .appx, though an .msix is the same inside.
            if (item.Extension.StartsWith(".msix") || Array.IndexOf(unreachable, unchecked((uint)result.Code)) >= 0)
            {
                step("copying it to the phone first");
                var again = await FromCopyAsync(item, needs, volume, watch);
                if (again != null && again.Outcome != Outcome.Failed) return again;
            }
            return result;
        }

        private async Task<Result> TryAllAsync(string path, List<Uri> needs, PackageVolume volume, Engine.Watch watch)
        {
            var ways = new List<DeploymentOptions> { DeploymentOptions.ForceApplicationShutdown };
            if (Phone.IsPhone) { ways.Add(Unsigned | DeploymentOptions.ForceApplicationShutdown); ways.Add(Unsigned); }
            Result worst = null;
            foreach (var way in ways)
            {
                var package = new Uri(path);
                var result = await Engine.RunAsync(() =>
                {
                    var manager = new PackageManager();
                    return volume == null ? manager.AddPackageAsync(package, needs, way) : manager.AddPackageAsync(package, needs, way, volume);
                }, watch);
                Log.Write("  option 0x" + ((uint)way).ToString("X") + (volume == null ? "" : " on " + volume.MountPoint) + ": " + result.Outcome + (result.Code == 0 ? "" : " " + Problems.Code(result.Code)));
                if (result.Outcome != Outcome.Failed) return result;
                if (worst == null || result.Code != Invalid) worst = result;
                if (Array.IndexOf(final, unchecked((uint)result.Code)) >= 0) break;
            }
            return worst;
        }

        public static Result Failure(int code, string text)
        {
            if (code == Newer) return new Result { Outcome = Outcome.AlreadyNewer, Code = code, Text = "the same or a newer version is already there" };
            return new Result { Outcome = Outcome.Failed, Code = code, Text = Problems.Explain(code, text) };
        }

        private async Task<Result> FromCopyAsync(Item item, List<Uri> needs, PackageVolume volume, Engine.Watch watch)
        {
            StorageFile copy = null;
            try
            {
                string extension = item.Extension.Replace(".msix", ".appx");
                var file = await item.FileAsync();
                copy = await file.CopyAsync(ApplicationData.Current.LocalCacheFolder, "package" + extension, NameCollisionOption.ReplaceExisting).AsTask(watch.Cancel);
                return await TryAllAsync(copy.Path, needs, volume, watch);
            }
            catch (OperationCanceledException) { return Engine.Cancelled(true); }
            catch (Exception) { return null; }     // no room for a copy: the first error is the one worth showing
            finally
            {
                if (copy != null) try { await copy.DeleteAsync(StorageDeleteOption.PermanentDelete); } catch (Exception) { }
            }
        }

        // Finds the runtime packages an app needs, next to it or in its Dependencies folder, unless the phone has them already.
        private static async Task<List<Uri>> FindNeedsAsync(Item item, PackageInfo info, CancellationToken cancel)
        {
            var found = new List<Uri>();
            if (info.Needs.Count == 0) return found;
            List<PackageInfo.Need> missing;
            try
            {
                var here = new PackageManager().FindPackagesForUserWithPackageTypes("", PackageTypes.Framework).Select(p => p.Id)
                    .Where(id => id.Architecture == Package.Current.Id.Architecture || id.Architecture == ProcessorArchitecture.Neutral).ToList();
                missing = info.Needs.Where(n => !here.Any(id => id.Name == n.Name && ToVersion(id.Version) >= n.Least)).ToList();
            }
            catch (Exception) { missing = info.Needs.ToList(); }
            if (missing.Count == 0) return found;

            foreach (var row in await NeighboursAsync(item))
            {
                if (missing.Count == 0 || cancel.IsCancellationRequested) break;
                if (row.Extension != ".appx" && row.Extension != ".msix" || row.Path == item.Path || row.Size > 60 * 1024 * 1024) continue;
                var other = row.Info ?? await Details.ReadAsync(row);
                Version version;
                if (!other.IsFramework || other.Problem != null || !Version.TryParse(other.Version ?? "", out version)) continue;
                var need = missing.FirstOrDefault(n => n.Name == other.Identity && version >= n.Least);
                if (need == null) continue;
                found.Add(new Uri(row.Path));
                missing.Remove(need);
            }
            return found;
        }

        private static async Task<List<Item>> NeighboursAsync(Item item)
        {
            var rows = new List<Item>();
            string folder = Path.GetDirectoryName(item.Path);
            foreach (var place in new[] { folder, folder + "\\Dependencies", folder + "\\Dependencies\\" + Phone.Machine })
            {
                try
                {
                    StorageFolder through = item.File == null ? null : await StorageFolder.GetFolderFromPathAsync(place);
                    await Files.ListAsync(place, through, more => { lock (rows) rows.AddRange(more.Where(r => r.Kind == Kind.Package)); }, default(System.Threading.CancellationToken));
                }
                catch (Exception) { /* most packages have no such folder */ }
            }
            return rows;
        }

        public static Version ToVersion(PackageVersion v) { return new Version(v.Major, v.Minor, v.Build, v.Revision); }

        // Whether Windows lists this version as installed since the given moment.
        private static bool IsThere(PackageInfo info, DateTimeOffset since)
        {
            Version version;
            if (info.Identity == null || !Version.TryParse(info.Version ?? "", out version)) return false;
            string name = info.Identity.Trim('{', '}');      // Windows Phone 8 apps are listed by their ID, without the brackets
            foreach (var package in new PackageManager().FindPackagesForUser(""))
            {
                try
                {
                    if (string.Equals(package.Id.Name, name, StringComparison.OrdinalIgnoreCase) && ToVersion(package.Id.Version) == version && package.InstalledDate >= since) return true;
                }
                catch (Exception) { }
            }
            return false;
        }

        private static PackageVolume PickVolume(PackageInfo info)
        {
            string wanted = Settings.Volume;
            if (wanted.Length == 0 || info.IsFramework) return null;
            try
            {
                var manager = new PackageManager();
                var volume = manager.FindPackageVolumes().FirstOrDefault(v => v.Name == wanted && !v.IsOffline);
                if (volume == null || info.Identity == null || info.Publisher == null) return volume;
                // An update has to go where the app already is.
                bool elsewhere = manager.FindPackagesForUser("", info.Identity, info.Publisher).Any() && !volume.FindPackagesForUser("", info.Identity, info.Publisher).Any();
                return elsewhere ? null : volume;
            }
            catch (Exception) { return null; }
        }

        public static List<PackageVolume> Volumes()
        {
            try { return new PackageManager().FindPackageVolumes().Where(v => !v.IsOffline && !string.IsNullOrEmpty(v.MountPoint)).ToList(); }
            catch (Exception) { return new List<PackageVolume>(); }
        }

        // Windows only lets its own screen trust a certificate, so the file is opened there. Afterwards the phone's list shows whether it was accepted.
        private static async Task<Result> CertificateAsync(Item item, Action<string> step, CancellationToken cancel)
        {
            string wanted = null;
            if (item.Extension == ".cer" || item.Extension == ".crt")
            {
                try
                {
                    byte[] print = new Certificate(await FileIO.ReadBufferAsync(await item.FileAsync())).GetHashValue();
                    wanted = BitConverter.ToString(print);
                }
                catch (Exception) { /* a text (PEM) certificate: Windows can still open it */ }
            }
            if (wanted != null && await IsTrustedAsync(wanted)) return new Result { Outcome = Outcome.AlreadyNewer, Text = "already installed" };
            step("confirm it on the next screen");
            var refused = await HandOver.OpenAsync(item, cancel);
            if (refused != null) return refused;
            if (wanted != null && await IsTrustedAsync(wanted)) return new Result { Outcome = Outcome.Installed };
            return new Result { Outcome = Outcome.HandedOver, Text = "opened in the phone's certificate installer" };
        }

        private static async Task<bool> IsTrustedAsync(string print)
        {
            foreach (var store in new[] { "Root", "CA", "TrustedPeople" })
            {
                try
                {
                    foreach (var found in await CertificateStores.FindAllAsync(new CertificateQuery { StoreName = store, IncludeDuplicates = true }))
                        if (BitConverter.ToString(found.GetHashValue()) == print) return true;
                }
                catch (Exception) { }
            }
            return false;
        }
    }

    // Opens a file with Windows' own installer and waits for the user to come back.
    public static class HandOver
    {
        private static TaskCompletionSource<bool> back;
        private static string passed;
        private static bool returned;
        private static bool left;

        // Null when it went well. Has to be called on the UI thread.
        public static async Task<Result> OpenAsync(Item item, CancellationToken cancel)
        {
            try
            {
                var file = await item.FileAsync();
                back = new TaskCompletionSource<bool>();
                passed = file.Path; returned = left = false;
                var stopped = new TaskCompletionSource<bool>();
                using (cancel.Register(() => stopped.TrySetResult(true)))
                {
                    var opening = Launcher.LaunchFileAsync(file).AsTask();
                    if (await Task.WhenAny(opening, stopped.Task) == stopped.Task) return Engine.Cancelled(true);
                    if (!await opening) return new Result { Outcome = Outcome.Failed, Text = "Windows won't open " + item.Extension + " files from an app. Tap it in File Explorer instead." };
                    // If no other screen shows up within 4 seconds there's nothing to wait for.
                    for (int i = 0; i < 40 && !left && !returned && !cancel.IsCancellationRequested; i++) await Task.Delay(100);
                    if (left && !returned && await Task.WhenAny(back.Task, stopped.Task) == stopped.Task) return Engine.Cancelled(false);
                }
                if (returned) return new Result { Outcome = Outcome.Failed, Text = "Windows opened it here again, because this app is the default for " + item.Extension + " files." };
                return null;
            }
            catch (Exception e) { return new Result { Outcome = Outcome.Failed, Code = e.HResult, Text = Problems.Explain(e.HResult, e.Message) }; }
            finally { passed = null; back = null; }
        }

        public static void Visible(bool visible)
        {
            if (back == null) return;
            if (!visible) left = true;
            else if (left) back.TrySetResult(true);
        }

        // True if this is the file that was just passed on, sent straight back.
        public static bool CameBack(string path)
        {
            if (passed == null || !string.Equals(passed, path, StringComparison.OrdinalIgnoreCase)) return false;
            returned = true;
            back?.TrySetResult(true);
            return true;
        }
    }
}
