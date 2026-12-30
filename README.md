# Simple Sideload for Windows 10 Mobile

Install apps and certificates straight from the phone or its SD card. The file browser is built in, you can pick as many files as you
like, and you see how far each one is.

**[Get the files for the phone](phone)**: no zip to unpack

<img src="docs/browse.png" width="240" alt="Browsing the Downloads folder"> <img src="docs/installing.png" width="240" alt="Installing 3 of 6, with progress"> <img src="docs/finished.png" width="240" alt="Finished, with one error explained">

The apps in these pictures are made up, for testing.

**Real phones so far:** a Lumia 1520, where version 1.0.0 installed one app and froze on two others. 1.0.1 fixes a cause of that, but hasn't
been back on the phone yet. On a PC, it installs signed `.appx` packages through Windows for real, and the rest is tested with a pretend
phone. If something goes wrong, [tell me](https://github.com/jamoijyt/SimpleSideload-W10M/issues) and add the log from the app's settings.

## What it does

- **Installs** `.xap` (Windows Phone 7, 8 and 8.1), `.appx`, `.appxbundle`, `.msix` and `.msixbundle`, and opens `.cer`, `.crt`, `.p7b`,
  `.pfx` and `.p12` certificates.
- **Built-in file browser.** No pickers popping up. Apps show their own icon, name and version, and files that are damaged or made for
  PCs are marked.
- **Bulk installs.** Choose files from any folders and install them in one go. Certificates and runtimes go first, and you can keep
  browsing meanwhile.
- **Progress** for each file and for all of them together.
- **Cancel** one app or all of them, even halfway through. If Windows stops answering, the app says so and moves on.
- **Errors in plain words,** with what to do about them and the code underneath.
- **Installed apps.** Open them, or uninstall several at once. Windows' own apps are left out.
- **Your choice** of phone or SD card, and of deleting files once they're installed.

Needs Windows 10 Mobile build 14393 or later.

## Install it on the phone

1. On the phone: Settings > Update & security > For developers > **Developer mode**. Turn on **Device discovery** and **Device Portal** too.
2. On the PC, download these four files:
   - [SimpleSideload.appx](https://github.com/jamoijyt/SimpleSideload-W10M/raw/main/phone/SimpleSideload.appx)
   - [Microsoft.NET.Native.Framework.1.7.appx](https://github.com/jamoijyt/SimpleSideload-W10M/raw/main/phone/Microsoft.NET.Native.Framework.1.7.appx)
   - [Microsoft.NET.Native.Runtime.1.7.appx](https://github.com/jamoijyt/SimpleSideload-W10M/raw/main/phone/Microsoft.NET.Native.Runtime.1.7.appx)
   - [Microsoft.VCLibs.ARM.14.00.appx](https://github.com/jamoijyt/SimpleSideload-W10M/raw/main/phone/Microsoft.VCLibs.ARM.14.00.appx)
3. Open the address Device Portal shows in the PC's browser, then go to **Apps**. Choose `SimpleSideload.appx`, add the three
   Microsoft files as dependencies, and press **Go**.

To update, install the new `SimpleSideload.appx` over the old one.

If the phone refuses the certificate, copy [SimpleSideload.cer](https://github.com/jamoijyt/SimpleSideload-W10M/raw/main/phone/SimpleSideload.cer) to the phone, open it there, and try again.

## Turn on direct installs

Windows only lets an app install others on a phone with the interop unlock. In Interop Tools, go to **Unlock**, turn on
**Interop/Cap Unlock** and **New Capability Engine Unlock**, and restart the phone. The app's settings show whether it worked.

Without the unlock, each file opens the phone's own installer instead, one at a time.

## Good to know

- **Certificates** always open the phone's own screen, because Windows doesn't let apps trust them silently.
- **`.cer` and `.crt` files on an SD card** may not show up. Copy them to the phone.
- **A phone takes about 20 unsigned apps.** The app tries the normal way first, so only packages that need it count.
- **To open packages here by tapping them,** the phone's registry probably needs a change. The app's settings show what to enter.
- **If an install froze,** restart the phone before trying again. **Save the log** in settings writes what happened to Downloads.
- Only install packages from people you trust.

## Build it

Needs Visual Studio 2022 with the UWP workload, and Windows SDK 19041.

```powershell
.\tools\Build-Phone.ps1
```

The package ends up in `build\phone`, signed with a key the script makes for you. Windows won't install it over a version signed with
another key, so uninstall the downloaded one first.

| | |
| --- | --- |
| `app` | The app, in C# and XAML. `Core/Installer.cs` does the installing |
| `phone` | The finished app, ready to install |
| `test` | The pretend phone, and a check that packages can be read |
| `tools` | Build and test scripts |

To try it on a PC, run `python tools/make-test-phone.py` once (needs Pillow), then `tools\Start-TestApp.ps1`. Add `-Native` to use the phone's compiler.
`tools/test-flow.sh` clicks through the app and takes pictures, and `tools/test-lost.sh` checks that no install's answer goes missing.

## Thanks

How Windows 10 Mobile installs packages was learned from [Megler](https://github.com/Computershik73/megler-w10m),
[CMD Injector](https://github.com/fadilfadz01/CMD.Injector), [WinDroid](https://github.com/WindySha/WinDroid) and
[Interop Tools](https://github.com/InteropTools). None of their code is in here.

Licensed under the [MIT License](LICENSE).
