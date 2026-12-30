using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.Security.ExchangeActiveSyncProvisioning;
using Windows.Storage;

namespace Sideload.Core
{
    // What happened to each install, kept on the phone so it's still there after a restart. It never leaves the phone by itself.
    public static class Log
    {
        private const int Kept = 400;
        private static readonly string path = ApplicationData.Current.LocalFolder.Path + "\\log.txt";
        private static readonly object gate = new object();

        public static void Begin()
        {
            Task.Run(() =>
            {
                lock (gate)
                {
                    try
                    {
                        var old = File.Exists(path) ? File.ReadAllLines(path) : new string[0];
                        if (old.Length > Kept) File.WriteAllLines(path, old.Skip(old.Length - Kept / 2));
                    }
                    catch (Exception) { }
                }
                string device = "";
                try { var about = new EasClientDeviceInformation(); device = about.SystemManufacturer + " " + about.SystemProductName; } catch (Exception) { }
                Write("--- Simple Sideload " + Installer.ToVersion(Package.Current.Id.Version) + ", " + device + ", Windows build " + Phone.Build + " " + Phone.Machine);
            });
        }

        public static void Write(string line)
        {
            line = DateTime.Now.ToString("MM-dd HH:mm:ss ") + line + "\r\n";
            lock (gate)
            {
                try { File.AppendAllText(path, line); }
                catch (Exception) { /* no room: the install matters more */ }
            }
        }

        // Says where it went.
        public static async Task<string> SaveAsync()
        {
            string text;
            lock (gate) text = File.Exists(path) ? File.ReadAllText(path) : "";
            const string name = "Simple Sideload log.txt";
            if (Phone.IsPhone)
            {
                bool saved = await Task.Run(() =>
                {
                    try { File.WriteAllText(@"C:\Data\Users\Public\Downloads\" + name, text); return true; }
                    catch (Exception) { return false; }
                });
                if (saved) return "Saved in Downloads as \"" + name + "\".";
            }
            var data = new DataPackage();
            data.SetText(text);
            Clipboard.SetContent(data);
            return "Copied. Paste it into a message.";
        }
    }
}
