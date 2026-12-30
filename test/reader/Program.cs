// Reads every package it's given (files or folders) the way the app does. Usage: reader <arm|x64> <paths...>
using System.Diagnostics;
using Sideload.Core;
string[] kinds = { ".appx", ".appxbundle", ".msix", ".msixbundle", ".xap" };
int ok = 0, bad = 0; double slowest = 0;
foreach (var path in args.Skip(1).SelectMany(a => Directory.Exists(a) ? Directory.EnumerateFiles(a, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }) : new[] { a }))
{
    if (!kinds.Contains(Path.GetExtension(path).ToLowerInvariant())) continue;
    var clock = Stopwatch.StartNew();
    try
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        var i = PackageInfo.Read(file, Path.GetExtension(path).ToLowerInvariant(), args[0], 15254);
        slowest = Math.Max(slowest, clock.Elapsed.TotalMilliseconds);
        ok++;
        Console.WriteLine($"{Path.GetFileName(path)} | {i.Name} | {i.Version} | {string.Join(",", i.Architectures.Distinct())} | fw={i.IsFramework} icon={i.Icon?.Length} needs={string.Join(",", i.Needs.Select(n => n.Name))} | {i.Problem}");
    }
    catch (Exception e) { bad++; Console.WriteLine($"FAILED {path}: {e.GetType().Name} {e.Message}"); }
}
Console.WriteLine($"{ok} read, {bad} failed, slowest {slowest:0} ms");
