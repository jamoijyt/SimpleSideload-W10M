using System;
using System.Collections.Generic;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Storage.Streams;
using Windows.UI.Core;
using Windows.UI.Xaml.Media.Imaging;

namespace Sideload.Core
{
    // Fills in names, versions and icons for the rows on screen. The row seen last is read first, so scrolling never waits for a queue.
    public sealed class Details
    {
        private const int Readers = 2, Remembered = 400;
        private readonly CoreDispatcher ui;
        private readonly Stack<Item> waiting = new Stack<Item>();
        private readonly Dictionary<string, PackageInfo> known = new Dictionary<string, PackageInfo>();
        private int running;

        public Details(CoreDispatcher ui) { this.ui = ui; }

        // Both are called on the UI thread, as is everything that touches the fields above.
        public void Forget() { foreach (var item in waiting) item.Asked = false; waiting.Clear(); }

        public void Want(Item item)
        {
            if (!item.IsFile || item.Asked) return;
            item.Asked = true;
            waiting.Push(item);
            if (running < Readers) { running++; var ignored = WorkAsync(); }
        }

        private async Task WorkAsync()
        {
            while (waiting.Count > 0)
            {
                var item = waiting.Pop();
                if (item.Kind == Kind.Certificate)
                {
                    await Files.MeasureAsync(new[] { item });
                    item.Detail = "certificate" + (item.Size == 0 ? "" : "  \u00B7  " + Item.SizeText(item.Size));
                    continue;
                }
                string key = item.Key;
                PackageInfo info;
                if (known.TryGetValue(key, out info)) await Files.MeasureAsync(new[] { item });
                else
                {
                    info = await ReadAsync(item);
                    if (known.Count > Remembered) known.Clear();
                    if (!info.Broken) known[key] = info;      // it may still be downloading
                }
                await ShowAsync(item, info);
            }
            running--;
        }

        // Never null: a package that can't be read says so in Problem.
        public static Task<PackageInfo> ReadAsync(Item item)
        {
            return Task.Run(async () =>
            {
                try { 
                    using (var stream = await item.OpenAsync())
                    {
                        item.Size = stream.Length;
                        return PackageInfo.Read(stream, item.Extension, Phone.Machine, Phone.Build);
                    }
                }
                catch (Exception) { return new PackageInfo { Broken = true, Problem = "damaged or incomplete" }; }
            });
        }

        private static async Task ShowAsync(Item item, PackageInfo info)
        {
            item.Info = info;
            if (info.Name != null) item.Title = info.Name;
            string gap = "  \u00B7  ";
            item.Detail = info.Problem != null ? info.Problem + gap + Item.SizeText(item.Size)
                : (info.Version == null ? "" : info.Version + gap) + item.Extension.Substring(1) + gap + Item.SizeText(item.Size);
            item.Warned = info.Problem != null;
            if (info.Icon == null || item.Icon != null) return;
            try
            {
                var picture = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = 48 };
                using (var data = new InMemoryRandomAccessStream())
                {
                    await data.WriteAsync(info.Icon.AsBuffer());
                    data.Seek(0);
                    await picture.SetSourceAsync(data);
                }
                item.Icon = picture;
            }
            catch (Exception) { /* a broken icon: the plain one stays */ }
        }
    }
}
