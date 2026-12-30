using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Sideload.Controls;
using Sideload.Core;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Sideload.Pages
{
    public sealed partial class BrowsePage : Page, IHandlesBack
    {
        private sealed class Step
        {
            public string Name, Path;
            public StorageFolder Folder;
        }

        private readonly Details details;
        private List<Files.Place> places = new List<Files.Place>();
        private readonly Dictionary<int, List<Step>> trails = new Dictionary<int, List<Step>>();       // where you are in each place
        private readonly Dictionary<string, List<Item>> seen = new Dictionary<string, List<Item>>();     // folders already listed show at once
        private readonly Dictionary<string, Item> chosen = new Dictionary<string, Item>();               // kept while you move between folders
        private List<Item> rows = new List<Item>();
        private CancellationTokenSource listing = new CancellationTokenSource();
        private int place;
        private bool received;

        public BrowsePage()
        {
            InitializeComponent();
            details = new Details(Dispatcher);
            SortButton.Content = Settings.NewestFirst ? "newest" : "a to z";
            InstallQueue.Current.Changed += ShowStrip;
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            ShowStrip();
            if (e.NavigationMode == NavigationMode.Back)
            {
                foreach (var item in chosen.Values.ToList()) if (InstallQueue.Current.Jobs.Any(j => j.Item == item)) Choose(item, false);
                ShowChosen();
                if (!received && places.Count > 0) Show(0);      // files may have been deleted after installing
                return;
            }
            var files = e.Parameter as List<StorageFile>;
            if (files != null) Receive(files);
            places = await Files.PlacesAsync();
            place = Math.Max(0, Math.Min(Settings.Place, places.Count - 1));
            for (int i = 0; i < places.Count; i++) trails[i] = Remembered(i);
            ShowPlaces();
            if (!received) Show(1);
        }

        // Opens where you were last time. Only plain paths can be remembered; the storage service would need every folder asked for again.
        private List<Step> Remembered(int index)
        {
            var steps = new List<Step>();
            string root = places[index].Path, last = Settings.Folder(index);
            if (places[index].Folder != null || places[index].IsList || !last.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return steps;
            string path = root;
            foreach (var name in last.Substring(root.Length + 1).Split('\\'))
            {
                path += "\\" + name;
                steps.Add(new Step { Name = name, Path = path });
            }
            return steps;
        }

        public void Receive(List<StorageFile> files)
        {
            received = true;
            listing.Cancel();
            var found = new List<Item>();
            foreach (var file in files)
            {
                var row = Files.Row(file);
                if (row != null) found.Add(row);
            }
            foreach (var row in found) Choose(row, true);
            rows = found;
            List.ItemsSource = new ObservableCollection<Item>(found);
            Empty.Visibility = Visibility.Collapsed;
            Trail.Text = found.Count == 1 ? "opened file" : "opened files";
            Up.Visibility = Visibility.Visible;
            ShowChosen();
        }

        private void ShowPlaces()
        {
            PlaceBar.Children.Clear();
            for (int i = 0; i < places.Count; i++)
            {
                int index = i;
                var button = new Button { Content = new TextBlock { Text = places[i].Name, Style = (Style)Application.Current.Resources["Huge"] }, Style = (Style)Application.Current.Resources["BareButton"], Margin = new Thickness(0, 0, 22, 0), Opacity = i == place ? 1 : 0.4 };
                button.Click += (s, e) => GoTo(index);
                PlaceBar.Children.Add(button);
            }
        }

        private void GoTo(int index)
        {
            int side = index > place ? 1 : -1;
            bool same = index == place && !received;
            received = false;
            place = index;
            Settings.Place = index;
            if (same) trails[index].Clear();      // tapping the open one goes back to its start
            for (int i = 0; i < PlaceBar.Children.Count; i++) PlaceBar.Children[i].Opacity = i == index ? 1 : 0.4;
            Show(same ? -1 : side);
        }

        // direction: 1 slides in from the right (deeper), -1 from the left, 0 doesn't move.
        private async void Show(int direction)
        {
            listing.Cancel();
            var cancel = listing = new CancellationTokenSource();
            details.Forget();
            var from = places[place];
            var trail = trails[place];
            var here = trail.LastOrDefault();
            string path = here == null ? from.Path : here.Path;
            var folder = here == null ? from.Folder : here.Folder;
            bool granted = here == null && from.IsList;
            Settings.SetFolder(place, folder == null && here != null ? path : "");

            Up.Visibility = trail.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Trail.Text = string.Join("  \u203A  ", trail.Select(s => s.Name));
            Empty.Visibility = Visibility.Collapsed;

            string key = place + "|" + path;
            List<Item> old;
            if (seen.TryGetValue(key, out old)) Fill(old); else if (direction != 0) Fill(new List<Item>());
            if (direction != 0) Slide(direction);

            var found = new List<Item>();
            try
            {
                if (granted) found = await Files.ListGrantedAsync();
                else await Files.ListAsync(path, folder, more =>
                {
                    lock (found) found.AddRange(more);
                    if (old != null) return;
                    // The first look at a big folder fills in as it goes.
                    List<Item> soFar;
                    lock (found) soFar = found.ToList();
                    var ignored = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => { if (!cancel.IsCancellationRequested) Fill(soFar); });
                }, cancel.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception)
            {
                if (cancel.IsCancellationRequested) return;
                // The remembered folder is gone, or the card is out: step back to one that's there.
                if (trail.Count > 0) { trail.RemoveAt(trail.Count - 1); Show(-1); return; }
                Say("Windows won't open this folder. If it's an SD card, take it out and put it back.");
                return;
            }
            if (cancel.IsCancellationRequested) return;
            seen[key] = found;
            Fill(found);
            if (found.Count == 0) Say("Nothing to install here. Folders, apps (.appx, .appxbundle, .msix, .xap) and certificates show up in this list.");
        }

        private void Say(string text) { Empty.Text = text; Empty.Visibility = Visibility.Visible; }

        // Changes only the rows that differ, so a list that's already right doesn't flicker or lose its place.
        private void Fill(List<Item> found)
        {
            var now = List.ItemsSource as ObservableCollection<Item>;
            var kept = new Dictionary<string, Item>();
            foreach (var row in rows) if (row.Info == null || !row.Info.Broken) kept[row.Key] = row;
            var sorted = Files.Sort(found, Settings.NewestFirst).Select(r => { Item same; return chosen.TryGetValue(r.Path ?? "", out same) || kept.TryGetValue(r.Key, out same) ? same : r; }).ToList();
            rows = sorted;
            if (now != null && now.SequenceEqual(sorted)) return;
            if (now != null && now.Count > 0 && sorted.Count >= now.Count && sorted.Take(now.Count).SequenceEqual(now)) for (int i = now.Count; i < sorted.Count; i++) now.Add(sorted[i]);
            else List.ItemsSource = new ObservableCollection<Item>(sorted);
        }

        private void Slide(int direction)
        {
            Motion.Play(Motion.To(ListMove, "X", direction * 70, 0, 260, 0, Motion.Out), Motion.To(List, "Opacity", 0, 1, 140));
        }

        private void OnRowShown(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            if (!args.InRecycleQueue) details.Want((Item)args.Item);
        }

        private async void OnItem(object sender, ItemClickEventArgs e)
        {
            var item = (Item)e.ClickedItem;
            if (item.Kind == Kind.Folder)
            {
                trails[place].Add(new Step { Name = item.Name, Path = item.Path, Folder = item.Folder });
                Show(1);
            }
            else if (item.Kind == Kind.AddFolder)
            {
                var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
                picker.FileTypeFilter.Add("*");
                var folder = await picker.PickSingleFolderAsync();
                if (folder == null) return;
                Files.Grant(folder);
                Show(0);
            }
            else
            {
                Choose(item, !item.Selected);
                ShowChosen();
            }
        }

        private void Choose(Item item, bool on)
        {
            item.Selected = on;
            if (on) chosen[item.Path] = item; else chosen.Remove(item.Path);
        }

        private void ShowChosen()
        {
            bool any = chosen.Count > 0, shown = Chosen.Visibility == Visibility.Visible;
            if (any) ShowTotal();
            if (any == shown) return;
            Chosen.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            if (any) Motion.Play(Motion.To(ChosenMove, "Y", 76, 0, 220, 0, Motion.Out));
        }

        private async void ShowTotal()
        {
            int count = chosen.Count;
            if (chosen.Values.Any(i => i.Size == 0))
            {
                InstallButton.Content = "install " + count;
                await Files.MeasureAsync(chosen.Values.ToList());
                if (chosen.Count != count) return;      // chosen again in the meantime, which shows its own total
            }
            InstallButton.Content = "install " + count + "  \u00B7  " + Item.SizeText(chosen.Values.Sum(i => i.Size));
        }

        private void OnAll(object sender, RoutedEventArgs e)
        {
            // Files that can't work here are left out. They can still be tapped one by one.
            var files = rows.Where(r => r.IsFile && !r.Warned).ToList();
            bool on = files.Any(f => !f.Selected);
            foreach (var file in on ? files : rows.Where(r => r.Selected).ToList()) Choose(file, on);
            ShowChosen();
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            foreach (var item in chosen.Values.ToList()) Choose(item, false);
            ShowChosen();
        }

        private void OnSort(object sender, RoutedEventArgs e)
        {
            Settings.NewestFirst = !Settings.NewestFirst;
            SortButton.Content = Settings.NewestFirst ? "newest" : "a to z";
            Fill(rows.ToList());
        }

        private void OnInstall(object sender, RoutedEventArgs e)
        {
            var items = chosen.Values.ToList();
            OnClear(null, null);
            InstallQueue.Current.Add(items);
            Frame.Navigate(typeof(QueuePage));
        }

        private void ShowStrip()
        {
            var queue = InstallQueue.Current;
            Strip.Visibility = queue.Running ? Visibility.Visible : Visibility.Collapsed;
            if (!queue.Running) return;
            StripText.Text = "installing " + Math.Min(queue.Jobs.Count, queue.Finished + 1) + " of " + queue.Jobs.Count + "  \u00B7  " + (queue.Now == null ? "" : queue.Now.Title);
            StripBar.Value = queue.Progress;
        }

        private void OnStrip(object sender, RoutedEventArgs e) { Frame.Navigate(typeof(QueuePage)); }
        private void OnApps(object sender, RoutedEventArgs e) { Frame.Navigate(typeof(AppsPage)); }
        private void OnSettings(object sender, RoutedEventArgs e) { Frame.Navigate(typeof(SettingsPage)); }
        private void OnUp(object sender, RoutedEventArgs e) { GoBack(); }

        public bool GoBack()
        {
            if (received)
            {
                if (places.Count == 0) return false;
                received = false;
                Show(-1);
                return true;
            }
            if (places.Count == 0 || trails[place].Count == 0) return false;
            trails[place].RemoveAt(trails[place].Count - 1);
            Show(-1);
            return true;
        }
    }
}
