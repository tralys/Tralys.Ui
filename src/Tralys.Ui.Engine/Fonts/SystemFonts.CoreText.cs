using System.Runtime.InteropServices;

namespace Tralys.Ui.Fonts;

public static unsafe partial class SystemFonts
{
    const string CoreTextPath = "/System/Library/Frameworks/CoreText.framework/CoreText";
    const string CoreFoundationPath =
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    const int MaxPath = 4096;

    static List<string> CoreTextFiles()
    {
        var files = new List<string>();
        if (
            !NativeLibrary.TryLoad(CoreTextPath, out var coreText)
            || !NativeLibrary.TryLoad(CoreFoundationPath, out var foundation)
        )
            return files;

        var copyUrls = (delegate* unmanaged<nint>)Export(
            coreText,
            "CTFontManagerCopyAvailableFontURLs"
        );
        var count = (delegate* unmanaged<nint, nint>)Export(foundation, "CFArrayGetCount");
        var at = (delegate* unmanaged<nint, nint, nint>)Export(
            foundation,
            "CFArrayGetValueAtIndex"
        );
        var pathOf = (delegate* unmanaged<nint, byte, byte*, nint, byte>)Export(
            foundation,
            "CFURLGetFileSystemRepresentation"
        );
        var release = (delegate* unmanaged<nint, void>)Export(foundation, "CFRelease");

        var urls = copyUrls();
        if (urls == 0)
            return files;
        try
        {
            var buffer = stackalloc byte[MaxPath];
            for (nint i = 0, n = count(urls); i < n; i++)
            {
                if (
                    pathOf(at(urls, i), 1, buffer, MaxPath) != 0
                    && Marshal.PtrToStringUTF8((nint)buffer) is { Length: > 0 } path
                )
                    files.Add(path);
            }
        }
        finally
        {
            release(urls);
        }
        return files;
    }
}
