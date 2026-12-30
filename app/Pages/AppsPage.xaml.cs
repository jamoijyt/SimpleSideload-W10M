using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Sideload.Controls;
using Sideload.Core;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Sideload.Pages
{
    public sealed partial class AppsPage : Page, IHandlesBack
    {
        private List<InstalledApps.App> all;
        private ObservableCollection<Item> rows = new ObservableCollection<Item>();
        private bool store, asking, busy;

        public AppsPage() { InitializeComponent(); }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            Loaded += (s, a) => Turnstile.In(new UIElement[] { Header, List });
            try { all = await InstalledApps.ListAsync(); }
            catch (Exception)
            {
                Empty.Text = "Windows won't show this app what's installed. That needs the phone's interop unlock: see \"direct installs\" in settings.";
                return;
            }
            Fill();
        }

        private void Fill()
        {
            rows = new ObservableCollection<Item>(all.Where(a => a.FromStore == store).Select(InstalledApps.Row));
            List.ItemsSource = rows;
            ShowEmpty();
            ShowActions();
        }

        private void ShowEmpty()
        {
            Empty.Text = store ? "No Store apps." : "Nothing sideloaded yet. Apps you install here show up in this list.";
            Empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnMine(object sender, RoutedEventArgs e) { Switch(false); }
        private void OnStore(object sender, RoutedEventArgs e) { Switch(true); }

        private void Switch(bool to)
        {
            if (all == null || busy || store == to) return;
            store = to;
            asking = false;
            Mine.Opacity = to ? 0.4 : 1;
            Store.Opacity = to ? 1 : 0.4;
            Fill();
            Motion.Play(Motion.To(ListMove, "X", to ? 70 : -70, 0, 260, 0, Motion.Out), Motion.To(List, "Opacity", 0, 1, 140));
        }

        private void OnRowShown(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue) { var ignored = InstalledApps.LoadIconAsync((Item)args.Item); }
        }

        private void OnItem(object sender, ItemClickEventArgs e)
        {
            if (busy) return;
            var item = (Item)e.ClickedItem;
            item.Selected = !item.Selected;
            asking = false;
            ShowActions();
        }

        private void ShowActions()
        {
            var chosen = rows.Where(r => r.Selected).ToList();
            Actions.Visibility = chosen.Count > 0 && !busy ? Visibility.Visible : Visibility.Collapsed;
            Ask.Visibility = asking ? Visibility.Visible : Visibility.Collapsed;
            string what = chosen.Count == 1 ? chosen[0].Title : chosen.Count + " apps";
            Ask.Text = "Uninstall " + what + "? Saved data goes too.";
            Left.Content = asking ? "keep" : "open";
            Left.IsEnabled = asking || chosen.Count == 1;
            Right.Content = asking ? "yes, uninstall" : "uninstall " + (chosen.Count > 1 ? chosen.Count.ToString() : "");
        }

        private async void OnLeft(object sender, RoutedEventArgs e)
        {
            if (asking) { asking = false; ShowActions(); return; }
            var item = rows.FirstOrDefault(r => r.Selected);
            if (item != null && !await InstalledApps.OpenAsync(item.Path)) Fail(item, "Windows won't open it from here. Open it from Start.");
        }

        private static void Fail(Item item, string text) { item.Detail = text; item.Warned = true; }

        private async void OnRight(object sender, RoutedEventArgs e)
        {
            if (!asking) { asking = true; ShowActions(); return; }
            asking = false;
            busy = true;
            ShowActions();
            foreach (var item in rows.Where(r => r.Selected).ToList())
            {
                item.Detail = "uninstalling";
                var result = await InstalledApps.RemoveAsync(item.Path, part =>
                {
                    var ignored = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => { if (item.Selected && part < 1) item.Detail = "uninstalling " + (int)(part * 100) + "%"; });
                });
                item.Selected = false;
                if (result.Outcome != Outcome.Installed) { Fail(item, result.Text); continue; }
                rows.Remove(item);
                all.RemoveAll(a => a.FullName == item.Path);
            }
            busy = false;
            ShowEmpty();
            ShowActions();
        }

        public bool GoBack()
        {
            if (asking) { asking = false; ShowActions(); return true; }
            if (busy || !rows.Any(r => r.Selected)) return false;
            foreach (var row in rows) row.Selected = false;
            ShowActions();
            return true;
        }
    }
}
