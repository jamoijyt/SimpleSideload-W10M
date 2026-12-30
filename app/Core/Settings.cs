using Windows.Storage;

namespace Sideload.Core
{
    public static class Settings
    {
        private static readonly ApplicationDataContainer store = ApplicationData.Current.LocalSettings;

        private static T Get<T>(string name, T usual) { object v; return store.Values.TryGetValue(name, out v) && v is T ? (T)v : usual; }

        public static bool DeleteAfter { get { return Get("deleteAfter", false); } set { store.Values["deleteAfter"] = value; } }
        public static bool NewestFirst { get { return Get("newestFirst", true); } set { store.Values["newestFirst"] = value; } }
        public static bool Green { get { return Get("green", false); } set { store.Values["green"] = value; } }
        // The name Windows gives the storage new apps go on. Empty means wherever Windows likes.
        public static string Volume { get { return Get("volume", ""); } set { store.Values["volume"] = value; } }
        public static int Place { get { return Get("place", 0); } set { store.Values["place"] = value; } }
        public static string Folder(int place) { return Get("folder" + place, ""); }
        public static void SetFolder(int place, string path) { store.Values["folder" + place] = path; }
    }
}
