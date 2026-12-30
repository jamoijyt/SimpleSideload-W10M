using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.AccessCache;
using Windows.Storage.Search;

namespace Sideload.Core
{
    // Lists folders. Plain file calls are many times quicker than Windows' storage service, so they're tried first,
    // and the service is only used where Windows allows nothing else.
    public static class Files
    {
        public static readonly string[] Packages = { ".appx", ".appxbundle", ".msix", ".msixbundle", ".xap" };
        public static readonly string[] Certificates = { ".cer", ".crt", ".p7b", ".pfx", ".p12" };
        private const string PublicFolder = @"C:\Data\Users\Public";
        private const int Page = 200;

        public static bool IsPackage(string extension) { return Array.IndexOf(Packages, extension) >= 0; }
        public static bool IsCertificate(string extension) { return Array.IndexOf(Certificates, extension) >= 0; }

        public sealed class Place
        {
            public string Name, Path;
            public StorageFolder Folder;      // null: plain file calls work
            public bool IsList;               // the phone, when Windows only lets us into some of its folders
        }

        public static async Task<List<Place>> PlacesAsync()
        {
            var places = new List<Place>();
#if MOCK
            string test = ApplicationData.Current.LocalFolder.Path;
            if (Directory.Exists(test + "\\phone"))
            {
                places.Add(new Place { Name = "phone", Path = test + "\\phone" });
                places.Add(new Place { Name = "sd card", Path = test + "\\card", Folder = await StorageFolder.GetFolderFromPathAsync(test + "\\card") });
                return places;
            }
#endif
            bool open = Phone.IsPhone && await Task.Run(() => CanList(PublicFolder) && CanList(PublicFolder + "\\Downloads"));
            places.Add(open ? new Place { Name = "phone", Path = PublicFolder } : new Place { Name = Phone.IsPhone ? "phone" : "pc", Path = "", IsList = true });
            try
            {
                foreach (var card in await KnownFolders.RemovableDevices.GetFoldersAsync())
                {
                    string path = card.Path;
                    bool plain = !string.IsNullOrEmpty(path) && await Task.Run(() => CanList(path));
                    places.Add(new Place { Name = places.Count == 1 ? "sd card" : card.DisplayName.ToLower(), Path = string.IsNullOrEmpty(path) ? card.Name : path, Folder = plain ? null : card });
                }
            }
            catch (Exception) { /* no card, or none that can be read */ }
            return places;
        }

        private static bool CanList(string path)
        {
            try
            {
                using (var all = Directory.EnumerateFileSystemEntries(path).GetEnumerator()) all.MoveNext();
                return true;
            }
            catch (Exception) { return false; }
        }

        // Calls "add" with the rows as they're found, on whatever thread.
        public static async Task ListAsync(string path, StorageFolder folder, Action<List<Item>> add, CancellationToken cancel)
        {
            if (folder == null)
            {
                await Task.Run(() => add(ListPlain(path, cancel)), cancel);
                return;
            }
            var folders = ListFoldersAsync(folder, add, cancel);
            await ListFilesAsync(folder, add, cancel);
            await folders;
        }

        private static List<Item> ListPlain(string path, CancellationToken cancel)
        {
            var found = new List<Item>();
            foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
            {
                cancel.ThrowIfCancellationRequested();
                if ((entry.Attributes & (System.IO.FileAttributes.Hidden | System.IO.FileAttributes.System)) != 0) continue;
                var file = entry as FileInfo;
                if (file == null) found.Add(FolderRow(entry.Name, entry.FullName, null, entry.LastWriteTimeUtc));
                else
                {
                    var row = FileRow(file.Name, file.FullName, null);
                    if (row == null) continue;
                    SetFacts(row, file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc);
                    found.Add(row);
                }
            }
            return found;
        }

        private static async Task ListFoldersAsync(StorageFolder folder, Action<List<Item>> add, CancellationToken cancel)
        {
            var found = await folder.GetFoldersAsync().AsTask(cancel).ConfigureAwait(false);
            add(found.Where(f => !f.Name.StartsWith("$") && f.Name != "System Volume Information").Select(f => FolderRow(f.Name, f.Path, f, f.DateCreated)).ToList());
        }

        private static async Task ListFilesAsync(StorageFolder folder, Action<List<Item>> add, CancellationToken cancel)
        {
            // Only names. Sizes cost a slow call for every file, so they come later, for the files that are looked at or chosen.
            var options = new QueryOptions(CommonFileQuery.DefaultQuery, Packages.Concat(Certificates)) { IndexerOption = IndexerOption.DoNotUseIndexer, FolderDepth = FolderDepth.Shallow };
            var query = folder.CreateFileQueryWithOptions(options);
            for (uint at = 0; ; at += Page)
            {
                var files = await query.GetFilesAsync(at, Page).AsTask(cancel).ConfigureAwait(false);
                var rows = files.Select(Row).Where(r => r != null).ToList();
                cancel.ThrowIfCancellationRequested();
                if (rows.Count > 0) add(rows);
                if (files.Count < Page) return;
            }
        }

        public static Item Row(StorageFile file)
        {
            var row = FileRow(file.Name, file.Path, file);
            if (row != null) SetFacts(row, 0, file.DateCreated, file.DateCreated);
            return row;
        }

        // Finds the sizes that aren't known yet, several at a time.
        public static async Task MeasureAsync(IEnumerable<Item> rows)
        {
            var left = new Queue<Item>(rows.Where(r => r.Size == 0 && r.File != null));
            await Task.WhenAll(Enumerable.Range(0, 6).Select(async n =>
            {
                while (left.Count > 0)
                {
                    var row = left.Dequeue();
                    try { row.Size = (long)(await row.File.GetBasicPropertiesAsync()).Size; }
                    catch (Exception) { }
                }
            }));
        }

        // The folders we were let into, when the phone doesn't open them all at once.
        public static async Task<List<Item>> ListGrantedAsync()
        {
            var rows = new List<Item>();
            var list = StorageApplicationPermissions.FutureAccessList;
            foreach (var entry in list.Entries.ToList())
            {
                try
                {
                    var folder = await list.GetFolderAsync(entry.Token);
                    rows.Add(FolderRow(folder.DisplayName, folder.Path, folder, folder.DateCreated));
                }
                catch (Exception) { list.Remove(entry.Token); }     // it was deleted, or its card was taken out
            }
            foreach (var known in new Func<StorageFolder>[] { () => KnownFolders.DocumentsLibrary, () => KnownFolders.PicturesLibrary, () => KnownFolders.MusicLibrary, () => KnownFolders.VideosLibrary })
            {
                try { var folder = known(); rows.Add(FolderRow(folder.DisplayName, "library:" + folder.DisplayName, folder, folder.DateCreated)); }
                catch (Exception) { }
            }
            rows.Add(new Item { Name = "add a folder", Kind = Kind.AddFolder, Detail = "choose Downloads once and it stays here" });
            return rows;
        }

        public static void Grant(StorageFolder folder) { StorageApplicationPermissions.FutureAccessList.Add(folder); }

        private static Item FolderRow(string name, string path, StorageFolder folder, DateTimeOffset modified)
        {
            return new Item { Name = name, Path = path, Folder = folder, Kind = Kind.Folder, Modified = modified };
        }

        private static Item FileRow(string name, string path, StorageFile file)
        {
            string extension = Path.GetExtension(name).ToLowerInvariant();
            bool package = IsPackage(extension);
            if (!package && !IsCertificate(extension)) return null;
            return new Item { Name = name, Path = path, File = file, Kind = package ? Kind.Package : Kind.Certificate };
        }

        private static void SetFacts(Item row, long size, DateTimeOffset modified, DateTimeOffset arrived)
        {
            row.Size = size;
            row.Modified = modified;
            row.Arrived = arrived;
            row.Detail = (row.Kind == Kind.Certificate ? "certificate" : row.Extension.Substring(1)) + (size == 0 ? "" : "  \u00B7  " + Item.SizeText(size));
        }

        public static IEnumerable<Item> Sort(IEnumerable<Item> rows, bool newestFirst)
        {
            var folders = rows.Where(r => !r.IsFile).OrderBy(r => r.Kind).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase);
            var files = rows.Where(r => r.IsFile);
            return folders.Concat(newestFirst ? files.OrderByDescending(r => r.Arrived).ThenBy(r => r.Name) : files.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase));
        }
    }
}
