using System;
using Windows.ApplicationModel;
using Windows.Foundation.Metadata;
using Windows.System.Profile;

namespace Sideload.Core
{
    // Things only a phone has. The phone's own types stay in methods of their own: just running a method that mentions one fails on a PC.
    public static class Phone
    {
        public static readonly bool IsPhone = AnalyticsInfo.VersionInfo.DeviceFamily == "Windows.Mobile";
        public static int Build = (int)(ulong.Parse(AnalyticsInfo.VersionInfo.DeviceFamilyVersion) >> 16 & 0xFFFF);
        public static string Machine = Package.Current.Id.Architecture.ToString().ToLowerInvariant();

        public static void ShowStatusBar()
        {
            if (ApiInformation.IsTypePresent("Windows.UI.ViewManagement.StatusBar")) SetStatusBar();
        }

        private static void SetStatusBar()
        {
            var bar = Windows.UI.ViewManagement.StatusBar.GetForCurrentView();
            bar.ForegroundColor = Windows.UI.Colors.White;
            var ignored = bar.ShowAsync();
        }
    }
}
