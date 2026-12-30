using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Foundation;
using Windows.Management.Deployment;
using Windows.UI.Xaml.Media.Imaging;

namespace Sideload.Core
{
    public static class InstalledApps
    {
        public sealed class App
        {
            public string FullName, Name, Version;
            public bool FromStore;
        }

        // Windows' own apps are never listed, so they can't be uninstalled by mistake.
        public static Task<List<App>> ListAsync()
        {
            return Task.Run(() =>
            {
                var apps = new List<App>();
                foreach (var package in new PackageManager().FindPackagesForUserWithPackageTypes("", PackageTypes.Main))
                {
                    try
                    {
                        var kind = package.SignatureKind;
                        if (kind == PackageSignatureKind.System || package.Id.FullName == Package.Current.Id.FullName) continue;
                        var app = new App { FullName = package.Id.FullName, Name = package.Id.Name, Version = Installer.ToVersion(package.Id.Version).ToString(), FromStore = kind == PackageSignatureKind.Store };
                        try { if (!string.IsNullOrEmpty(package.DisplayName)) app.Name = package.DisplayName; } catch (Exception) { }
                        apps.Add(app);
                    }
                    catch (Exception) { /* half-removed packages can't be read */ }
                }
                return apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            });
        }

        public static Item Row(App app)
        {
            return new Item { Name = app.Name, Path = app.FullName, Kind = Kind.Package, Detail = app.Version + (app.FromStore ? "  \u00B7  store" : "") };
        }

        // Asked for one row at a time, when it comes on screen.
        public static async Task LoadIconAsync(Item row)
        {
            if (row.Asked) return;
            row.Asked = true;
            Package package = null;
            try
            {
                package = await Task.Run(() => new PackageManager().FindPackageForUser("", row.Path));
                var entries = await package.GetAppListEntriesAsync();
                var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 48 };
                using (var data = await entries[0].DisplayInfo.GetLogo(new Size(48, 48)).OpenReadAsync()) await picture.SetSourceAsync(data);
                row.Icon = picture;
                return;
            }
            catch (Exception) { /* no picture for Start, as with old Windows Phone apps: try the package's own */ }
            try
            {
                var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 48 };
                row.Icon = picture;                              // only a picture that's shown gets loaded
                picture.ImageFailed += (s, e) => row.Icon = null;      // back to the plain box
                picture.UriSource = package.Logo;
            }
            catch (Exception) { row.Icon = null; }
        }

        public static async Task<Result> RemoveAsync(string fullName, Action<double> progress)
        {
            Log.Write("uninstall " + fullName);
            var result = await Engine.RunAsync(() => new PackageManager().RemovePackageAsync(fullName), new Engine.Watch { Progress = progress });
            Log.Write("  " + result.Outcome + (result.Code == 0 ? "" : " " + Problems.Code(result.Code)));
            return result;
        }

        public static async Task<bool> OpenAsync(string fullName)
        {
            try
            {
                var package = await Task.Run(() => new PackageManager().FindPackageForUser("", fullName));
                var entries = await package.GetAppListEntriesAsync();
                return entries.Count > 0 && await entries[0].LaunchAsync();
            }
            catch (Exception) { return false; }
        }
    }
}
