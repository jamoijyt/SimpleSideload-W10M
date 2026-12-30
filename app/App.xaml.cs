using System;
using System.Collections.Generic;
using System.Linq;
using Sideload.Controls;
using Sideload.Core;
using Sideload.Pages;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Storage;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace Sideload
{
    // Pages that need the Back button for something before leaving.
    public interface IHandlesBack { bool GoBack(); }

    public sealed partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            UnhandledException += (s, e) => Log.Write("CRASH " + e.Message + " " + e.Exception);
            Suspending += (s, e) => { if (InstallQueue.Current != null && InstallQueue.Current.Running) Log.Write("  the phone put the app to sleep"); };
            Resuming += (s, e) => { if (InstallQueue.Current != null && InstallQueue.Current.Running) Log.Write("  awake again"); };
#if MOCK
            UnhandledException += (s, e) => System.IO.File.AppendAllText(ApplicationData.Current.LocalFolder.Path + "\\crash.log", e.Message + "\r\n" + e.Exception + "\r\n");
#endif
        }

        public static Frame Frame { get { return Window.Current.Content as Frame; } }

        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            Prepare();
            if (e.PrelaunchActivated) return;
            if (Frame.Content == null) Frame.Navigate(typeof(BrowsePage));
            Window.Current.Activate();
        }

        // Packages opened from File Explorer or a download arrive chosen and ready, but nothing installs until you say so.
        protected override void OnFileActivated(FileActivatedEventArgs e)
        {
            Prepare();
            var files = e.Files.OfType<StorageFile>().Where(f => !HandOver.CameBack(f.Path)).ToList();
            if (files.Count > 0 || Frame.Content == null)
            {
                while (Frame.CanGoBack) Frame.GoBack();
                var page = Frame.Content as BrowsePage;
                if (page != null) page.Receive(files); else Frame.Navigate(typeof(BrowsePage), files);
            }
            Window.Current.Activate();
        }

        private void Prepare()
        {
            if (Frame != null) return;
            Log.Begin();
            Look.Apply();
            var frame = new Frame { Background = new SolidColorBrush(Colors.Black), ContentTransitions = null };
            Window.Current.Content = frame;
            Window.Current.VisibilityChanged += (s, a) => HandOver.Visible(a.Visible);
            IInstaller installer = new Installer();
#if MOCK
            if (System.IO.File.Exists(ApplicationData.Current.LocalFolder.Path + "\\pretend")) { installer = new PretendInstaller(); Phone.Machine = "arm"; Phone.Build = 15254; }
#endif
            InstallQueue.Current = new InstallQueue(Window.Current.Dispatcher, installer);
            var ignored = installer.CanInstallAsync();
#if MOCK
            LostAnswers.RunIfAsked();
#endif
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBack;
            var bar = ApplicationView.GetForCurrentView().TitleBar;
            bar.BackgroundColor = bar.InactiveBackgroundColor = bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Colors.Black;
            bar.ForegroundColor = bar.ButtonForegroundColor = Colors.White;
            ApplicationView.GetForCurrentView().SetPreferredMinSize(new Size(320, 320));
            Phone.ShowStatusBar();
            // On a PC the title bar needs a Back button for folders too, so it's always there.
            if (!Phone.IsPhone) SystemNavigationManager.GetForCurrentView().AppViewBackButtonVisibility = AppViewBackButtonVisibility.Visible;
        }

        private static void OnBack(object sender, BackRequestedEventArgs e)
        {
            var page = Frame.Content as IHandlesBack;
            if (page != null && page.GoBack()) { e.Handled = true; return; }
            if (!Frame.CanGoBack) return;
            e.Handled = true;
            Frame.GoBack();
        }
    }
}
