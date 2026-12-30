# Opens a file in the app, as tapping it in File Explorer does.
param([string]$file)
Add-Type @"
using System; using System.Runtime.InteropServices;
[ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IActivator { int A(string id, string args, int o, out uint pid); [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string id, IShellItemArray items, [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint pid); }
[ComImport, Guid("b63ea76d-1f85-456f-a19c-48159efa858b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IShellItemArray { }
[ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] public class Activator_ { }
public static class Opener {
  [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string p, IntPtr b, [In] ref Guid r, [MarshalAs(UnmanagedType.Interface)] out object o);
  [DllImport("shell32.dll", PreserveSig = false)] static extern void SHCreateShellItemArrayFromShellItem([MarshalAs(UnmanagedType.Interface)] object i, [In] ref Guid r, out IShellItemArray a);
  public static int Open(string id, string path) {
    var g = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"); object item; SHCreateItemFromParsingName(path, IntPtr.Zero, ref g, out item);
    var h = new Guid("b63ea76d-1f85-456f-a19c-48159efa858b"); IShellItemArray all; SHCreateShellItemArrayFromShellItem(item, ref h, out all);
    uint pid; return ((IActivator)new Activator_()).ActivateForFile(id, all, "open", out pid); } }
"@
$family = (Get-AppxPackage SimpleSideload).PackageFamilyName
'0x{0:X8}' -f [Opener]::Open("$family!App", (Resolve-Path $file).Path)
