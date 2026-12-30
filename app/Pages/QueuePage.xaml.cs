using System;
using System.Linq;
using Sideload.Controls;
using Sideload.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace Sideload.Pages
{
    public sealed partial class QueuePage : Page
    {
        private readonly InstallQueue queue = InstallQueue.Current;
        private Job shown;

        public QueuePage() { InitializeComponent(); }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            List.ItemsSource = queue.Jobs;
            queue.Changed += Refresh;
            Refresh();
            Loaded += (s, a) => Turnstile.In(new UIElement[] { Heading, (UIElement)Count.Parent, TotalBar, List });
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e) { queue.Changed -= Refresh; }

        private void Refresh()
        {
            int all = queue.Jobs.Count, failed = queue.Failed, passed = queue.Jobs.Count(j => j.State == State.Passed), done = queue.Finished - failed - passed;
            TotalBar.Value = queue.Progress;
            Total.Text = (int)(queue.Progress * 100) + "%";
            if (queue.Running)
            {
                Heading.Text = "INSTALLING";
                Count.Text = Math.Min(all, queue.Finished + 1) + " of " + all;
                bool more = queue.Jobs.Any(j => j.State == State.Waiting);
                Set(Left, more ? "stop after this" : null);
                Set(Right, "add more");
                if (queue.Now != null && queue.Now != shown) { shown = queue.Now; List.ScrollIntoView(shown); }
            }
            else
            {
                Heading.Text = failed + passed > 0 && done > 0 ? "FINISHED, " + done + " INSTALLED" : "FINISHED";
                Total.Text = "";
                Count.Text = failed > 0 ? failed + " failed" : passed > 0 ? passed + " passed on" : done + " installed";
                Set(Left, failed > 0 ? "try again" : null);
                Set(Right, "done");
                var first = queue.Jobs.FirstOrDefault(j => j.State == State.Failed);
                if (first != null) List.ScrollIntoView(first);
            }
            Grid.SetColumn(Right, Left.Visibility == Visibility.Visible ? 1 : 0);
            Grid.SetColumnSpan(Right, Left.Visibility == Visibility.Visible ? 1 : 2);
        }

        private static void Set(Button button, string text)
        {
            button.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
            if (text != null && !Equals(button.Content, text)) button.Content = text;
        }

        private void OnLeft(object sender, RoutedEventArgs e) { if (queue.Running) queue.Stop(); else queue.Retry(); }
        private void OnRight(object sender, RoutedEventArgs e) { if (Frame.CanGoBack) Frame.GoBack(); }
    }
}
