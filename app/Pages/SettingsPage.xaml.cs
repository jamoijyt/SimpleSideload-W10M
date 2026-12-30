using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sideload.Controls;
using Sideload.Core;
using Windows.ApplicationModel;
using Windows.Management.Deployment;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Sideload.Pages
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsPage() { InitializeComponent(); }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            DeleteSwitch.IsOn = Settings.DeleteAfter;
            GreenSwitch.IsOn = Settings.Green;
            FamilyText.Text = Package.Current.Id.FamilyName;
            AboutText.Text = "Simple Sideload " + Installer.ToVersion(Package.Current.Id.Version);
            VolumePart.Visibility = Visibility.Collapsed;
            ShowDirect();
            Loaded += (s, a) => Turnstile.In(Body.Children.Take(8));

            var volumes = await Task.Run(() => Installer.Volumes());
            if (volumes.Count < 2) return;      // nothing to choose
            AddVolume("where Windows puts new apps", "");
            foreach (var volume in volumes) AddVolume(Label(volume), volume.Name);
            VolumePart.Visibility = Visibility.Visible;
        }

        private static string Label(PackageVolume volume)
        {
            string drive = volume.MountPoint.TrimEnd('\\');
            return volume.IsSystemVolume ? "phone" : drive.StartsWith("D:") && Phone.IsPhone ? "sd card" : drive;
        }

        private void AddVolume(string text, string name)
        {
            var choice = new RadioButton { Content = text, GroupName = "volume", IsChecked = Settings.Volume == name, FontSize = 16 };
            choice.Checked += (s, e) => Settings.Volume = name;
            VolumeList.Children.Add(choice);
        }

        private void ShowDirect()
        {
            bool? direct = Installer.Direct;
            DirectText.Text = direct == null ? "checking" : direct == true ? "on" : "off";
            DirectNote.Text = direct != false
                ? "Everything installs right here, one after another, with nothing to confirm. Certificates still open the phone's own screen, because Windows only trusts them from there."
                : "Windows won't let this app install others, so each file opens the phone's own installer instead. To turn this on, open Interop Tools, go to Unlock, switch on Interop/Cap Unlock and New Capability Engine Unlock, and restart the phone.";
        }

        private async void OnLog(object sender, RoutedEventArgs e)
        {
            try { LogNote.Text = await Log.SaveAsync(); }
            catch (System.Exception problem) { LogNote.Text = "It couldn't be saved: " + problem.Message; }
        }

        private void OnDelete(object sender, RoutedEventArgs e) { Settings.DeleteAfter = DeleteSwitch.IsOn; }
        private void OnGreen(object sender, RoutedEventArgs e) { Settings.Green = GreenSwitch.IsOn; Look.Apply(); }
    }
}
