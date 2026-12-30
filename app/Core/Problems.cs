namespace Sideload.Core
{
    // What Windows' install errors mean, and what to do about them.
    public static class Problems
    {
        public static string Explain(int code, string windows)
        {
            switch (unchecked((uint)code))
            {
                case 0x80070005: return "Windows refused access. See \"direct installs\" in settings.";
                case 0x80073CFF: return "Developer mode is off. Turn it on in Settings > Update & security > For developers.";
                case 0x800B0109:
                case 0x800B010A: return "The phone doesn't trust its certificate. Install the .cer that came with it, then try again.";
                case 0x800B0100: return "The package isn't signed.";
                case 0x80073CF0:
                case 0x80070570:
                case 0x8007000B: return "The file is damaged or didn't finish downloading. Download it again.";
                case 0x80080204:
                case 0x80080205:
                case 0x80080206:
                case 0x80080207: return "The package is built wrongly or damaged.";
                case 0x80073CF3: return "It needs another package first. Look for a Dependencies folder next to it, and choose those files too.";
                case 0x80070070:
                case 0x80073CF4: return "Not enough space. Free some up, or install to the other storage.";
                case 0x80073CF6: return "Windows couldn't register the app. Restart the phone and try again.";
                case 0x80073CF9: return "Windows couldn't install it and gave no reason. Restart the phone, or install to the other storage.";
                case 0x80073CFB: return "The same version is already installed from a different build. Uninstall it first.";
                case 0x80073CFD: return "It needs a newer version of Windows.";
                case 0x80073CFA: return "Windows couldn't remove the app. Restart the phone and try again.";
                case 0x80073D01: return "A rule on this phone blocks installing apps.";
                case 0x80073D02: return "The app is in use. Close it and try again.";
                case 0x80073D06: return "A newer version is already installed. Uninstall it to go back.";
                case 0x80073D10: return "It's made for a different kind of processor.";
                case 0x80073D11: return "The phone has reached its limit of unsigned apps. Uninstall one first.";
                case 0x800705B4: return "Windows stopped answering. Restart the phone, then try it on its own.";
                case 0x80070002:
                case 0x80070003: return "The file is gone.";
            }
            windows = (windows ?? "").Trim();
            return windows.Length > 0 ? windows : "Windows couldn't install it.";
        }

        public static string Code(int code) { return "0x" + unchecked((uint)code).ToString("X8"); }
    }
}
