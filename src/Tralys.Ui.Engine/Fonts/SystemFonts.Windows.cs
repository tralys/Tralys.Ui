using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Tralys.Ui.Fonts;

public static partial class SystemFonts
{
    const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";

    [SupportedOSPlatform("windows")]
    static IEnumerable<string> WindowsFiles()
    {
        var system = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "Fonts"
        );
        var user = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "Windows",
            "Fonts"
        );
        foreach (var hive in (RegistryKey[])[Registry.LocalMachine, Registry.CurrentUser])
        {
            using var key = hive.OpenSubKey(FontsKey);
            if (key is null)
                continue;
            foreach (var name in key.GetValueNames())
            {
                if (key.GetValue(name) is string { Length: > 0 } file)
                    yield return Path.IsPathRooted(file) ? file : Path.Combine(system, file);
            }
        }
        foreach (var file in Scan([system, user]))
            yield return file;
    }
}
