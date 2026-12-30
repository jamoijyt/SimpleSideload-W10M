using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace Sideload.Core
{
    // What a package says about itself: name, version, icon, what it needs, and whether this phone can run it.
    public sealed class PackageInfo
    {
        public sealed class Need
        {
            public string Name;
            public Version Least;
        }

        public string Name, Identity, Publisher, Version, Problem;
        public bool IsFramework, Broken;
        public byte[] Icon;
        public readonly List<string> Architectures = new List<string>();
        public readonly List<Need> Needs = new List<Need>();

        private const int ManifestLimit = 4 * 1024 * 1024, IconLimit = 1024 * 1024;

        // machine: "arm" on a phone. build: the phone's Windows build. Neither is asked of Windows here, so this can be tested anywhere.
        public static PackageInfo Read(Stream stream, string extension, string machine, int build)
        {
            var zip = new MiniZip(stream);
            var info = new PackageInfo();
            if (extension == ".xap") info.ReadXap(zip);
            else if (zip.Entries.ContainsKey("AppxMetadata/AppxBundleManifest.xml")) info.ReadBundle(zip, machine, build);
            else info.ReadAppx(zip, build);
            if (info.Problem == null && info.Architectures.Count > 0 && !info.Architectures.Any(a => Runs(a, machine)))
                info.Problem = "made for " + string.Join(" and ", info.Architectures.Distinct()) + ", not " + machine;
            return info;
        }

        private static bool Runs(string architecture, string machine)
        {
            return architecture == "neutral" || architecture == machine || machine == "x64" && architecture == "x86";
        }

        private static XElement Load(MiniZip zip, string name)
        {
            var data = zip.Read(name, ManifestLimit);
            if (data == null) throw new InvalidDataException("No manifest");
            using (var reader = XmlReader.Create(new MemoryStream(data), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                return XDocument.Load(reader).Root;
        }

        // Manifests from Windows 8.1, Phone 8.1 and 10 use different namespaces for the same things, so only the local names count.
        private static IEnumerable<XElement> All(XElement root, string name) { return root.Descendants().Where(e => e.Name.LocalName == name); }
        private static XElement First(XElement root, string name) { return All(root, name).FirstOrDefault(); }
        private static string Get(XElement e, string name) { return e == null ? null : (string)e.Attribute(name); }

        private void ReadBundle(MiniZip zip, string machine, int build)
        {
            var root = Load(zip, "AppxMetadata/AppxBundleManifest.xml");
            var identity = First(root, "Identity");
            var apps = All(root, "Package").Where(p => (Get(p, "Type") ?? "resource") == "application").ToList();
            var best = apps.FirstOrDefault(p => Arch(p) == machine) ?? apps.FirstOrDefault(p => Runs(Arch(p), machine)) ?? apps.FirstOrDefault();
            MiniZip.Entry inner;
            string file = Get(best, "FileName");
            if (file != null && zip.Entries.TryGetValue(file.Replace('\\', '/'), out inner) && inner.Method == 0)
                using (var stream = zip.Open(inner)) ReadAppx(new MiniZip(stream), build);
            Architectures.Clear();
            Architectures.AddRange(apps.Select(Arch));
            Identity = Get(identity, "Name") ?? Identity;
            Publisher = Get(identity, "Publisher") ?? Publisher;
            if (Name == null) Name = Tidy(Identity);
            if (Version == null) Version = Get(identity, "Version");
        }

        private static string Arch(XElement e) { return (Get(e, "Architecture") ?? Get(e, "ProcessorArchitecture") ?? "neutral").ToLowerInvariant(); }

        private void ReadAppx(MiniZip zip, int build)
        {
            var root = Load(zip, "AppxManifest.xml");
            var identity = First(root, "Identity");
            Identity = Get(identity, "Name");
            Publisher = Get(identity, "Publisher");
            Version = Get(identity, "Version");
            Architectures.Add(Arch(identity));
            IsFramework = All(root, "Framework").Any(e => e.Value.Trim().ToLowerInvariant() == "true");

            var properties = First(root, "Properties");
            string name = properties == null ? null : First(properties, "DisplayName")?.Value.Trim();
            // A translated name is only a pointer into another file, so the identity stands in for it.
            Name = string.IsNullOrEmpty(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) || IsFramework ? Tidy(Identity) : name;

            foreach (var need in All(root, "PackageDependency"))
            {
                Version least;
                System.Version.TryParse(Get(need, "MinVersion") ?? "0.0.0.0", out least);
                if (Get(need, "Name") != null) Needs.Add(new Need { Name = Get(need, "Name"), Least = least ?? new Version(0, 0, 0, 0) });
            }

            var families = All(root, "TargetDeviceFamily").ToList();
            if (families.Count > 0 && !IsFramework)
            {
                var usable = families.Where(f => { var n = Get(f, "Name") ?? ""; return n == "Windows.Universal" || n == "Windows.Mobile"; }).ToList();
                if (usable.Count == 0) Problem = "made for " + (Get(families[0], "Name") ?? "").Replace("Windows.", "").Replace("Desktop", "PCs") + ", not phones";
                else
                {
                    int least = usable.Min(f => { Version v; return System.Version.TryParse(Get(f, "MinVersion") ?? "", out v) ? v.Build : 0; });
                    if (least > build) Problem = "needs Windows build " + least;
                }
            }

            var look = First(root, "VisualElements");
            Icon = FindIcon(zip, Get(look, "Square44x44Logo") ?? Get(look, "Square30x30Logo") ?? Get(look, "SmallLogo"), properties == null ? null : First(properties, "Logo")?.Value);
        }

        private void ReadXap(MiniZip zip)
        {
            var app = First(Load(zip, "WMAppManifest.xml"), "App");
            if (app == null) throw new InvalidDataException("No manifest");
            string title = Get(app, "Title");
            Name = string.IsNullOrEmpty(title) || title.StartsWith("@", StringComparison.Ordinal) ? null : title;
            Identity = Get(app, "ProductID");
            Publisher = Get(app, "Publisher");
            Version = Get(app, "Version");
            Icon = FindIcon(zip, First(app, "IconPath")?.Value.Trim(), "ApplicationIcon.png");
        }

        private static byte[] FindIcon(MiniZip zip, params string[] paths)
        {
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path)) continue;
                string name = path.Trim().Replace('\\', '/');
                int dot = name.LastIndexOf('.');
                if (dot <= name.LastIndexOf('/')) continue;
                string stem = name.Substring(0, dot) + ".", tail = name.Substring(dot);
                // "Logo.png" is usually there as "Logo.scale-200.png" and so on.
                var found = zip.Entries.Values
                    .Where(e => e.Name.StartsWith(stem, StringComparison.OrdinalIgnoreCase) && e.Name.EndsWith(tail, StringComparison.OrdinalIgnoreCase)
                        && e.Name.IndexOf("contrast-", StringComparison.OrdinalIgnoreCase) < 0 && e.Size > 0 && e.Size <= IconLimit)
                    .OrderByDescending(e => Score(e.Name.ToLowerInvariant())).FirstOrDefault();
                if (found == null) continue;
                var data = zip.Read(found, IconLimit);
                if (data != null && data.Length > 0) return data;
            }
            return null;
        }

        private static int Score(string name)
        {
            return name.Contains("scale-200") ? 5 : name.Contains("scale-240") ? 4 : name.Contains("scale-") ? 3 : name.Contains("targetsize-") ? 1 : 2;
        }

        private static string Tidy(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return null;
            // Store identities look like "12345Someone.AppName".
            int dot = identity.IndexOf('.');
            return dot > 0 && char.IsDigit(identity[0]) && dot + 1 < identity.Length ? identity.Substring(dot + 1) : identity;
        }
    }
}
