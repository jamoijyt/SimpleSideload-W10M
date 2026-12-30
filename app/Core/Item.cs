using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Sideload.Core
{
    public enum Kind { Folder, Package, Certificate, AddFolder }

    // One row in the file list. The name and size show at once; the icon and version arrive when the row is first seen.
    public sealed class Item : INotifyPropertyChanged
    {
        public string Name, Path;
        public Kind Kind;
        public long Size;
        public DateTimeOffset Modified, Arrived;      // when it was made, and when it was put here. "Newest" goes by the second.
        public StorageFile File;          // set when Windows only lets us in through its storage service, as on the SD card
        public StorageFolder Folder;
        public PackageInfo Info;
        public bool Asked;

        private string title, detail;
        private ImageSource icon;
        private bool selected, warned;

        public event PropertyChangedEventHandler PropertyChanged;
        private void Changed([CallerMemberName] string name = null) { PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }

        public string Extension { get { return System.IO.Path.GetExtension(Name).ToLowerInvariant(); } }
        // Two rows with the same key are the same, unchanged file.
        public string Key { get { return Path + "|" + Kind + "|" + Arrived.Ticks + (File == null ? "|" + Size + "|" + Modified.Ticks : ""); } }
        public bool IsFile { get { return Kind == Kind.Package || Kind == Kind.Certificate; } }

        public string Title { get { return title ?? Name; } set { title = value; Changed(); } }
        public string Detail { get { return detail; } set { detail = value; Changed(); Changed(nameof(DetailVisible)); } }
        public Visibility DetailVisible { get { return detail == null ? Visibility.Collapsed : Visibility.Visible; } }
        public bool Warned { get { return warned; } set { warned = value; Changed(nameof(DetailBrush)); } }
        public ImageSource Icon { get { return icon; } set { icon = value; Changed(); Changed(nameof(GlyphVisible)); } }

        public bool Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Changed(nameof(CheckVisible)); Changed(nameof(RowBrush)); }
        }

        public Visibility CheckVisible { get { return selected ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility GlyphVisible { get { return icon == null ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility FolderVisible { get { return Kind == Kind.Folder ? Visibility.Visible : Visibility.Collapsed; } }
        public Brush RowBrush { get { return Controls.Look.Brush(selected ? "ChosenBrush" : "ClearBrush"); } }
        public Brush DetailBrush { get { return Controls.Look.Brush(warned ? "WarnBrush" : "QuietBrush"); } }
        public Brush TileBrush { get { return Controls.Look.Brush(IsFile ? "AccentTileBrush" : "FolderTileBrush"); } }
        public string Glyph { get { return Kind == Kind.Folder ? "" : Kind == Kind.AddFolder ? "\uE710" : Kind == Kind.Certificate ? "\uEB95" : "\uE7B8"; } }

        public async Task<Stream> OpenAsync()
        {
            if (File != null) return await File.OpenStreamForReadAsync();
            return new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 4096);
        }

        public async Task<StorageFile> FileAsync() { return File ?? (File = await StorageFile.GetFileFromPathAsync(Path)); }

        // Read aloud by Narrator, and how the tests find a row.
        public override string ToString() { return Title + (selected ? ", selected" : ""); }

        public static string SizeText(long bytes)
        {
            if (bytes < 1000 * 1024) return Math.Max(1, bytes / 1024) + " KB";
            double mb = bytes / 1048576.0;
            return mb < 1000 ? mb.ToString(mb < 10 ? "0.0" : "0") + " MB" : (mb / 1024).ToString("0.0") + " GB";
        }
    }
}
