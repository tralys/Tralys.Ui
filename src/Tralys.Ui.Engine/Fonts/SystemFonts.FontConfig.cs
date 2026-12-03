using System.Runtime.InteropServices;

namespace Tralys.Ui.Fonts;

public static unsafe partial class SystemFonts
{
    const int FcResultMatch = 0;

    [StructLayout(LayoutKind.Sequential)]
    struct FcFontSet
    {
        public int Count;
        public int Size;
        public nint* Fonts;
    }

    /// <summary>The files fontconfig lists; null when the machine has no fontconfig library.</summary>
    static List<string>? FontConfigFiles()
    {
        if (
            !NativeLibrary.TryLoad("libfontconfig.so.1", out var library)
            && !NativeLibrary.TryLoad("libfontconfig.so", out library)
        )
            return null;
        try
        {
            return FontConfigList(library);
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    static List<string> FontConfigList(nint library)
    {
        var init = (delegate* unmanaged<nint>)Export(library, "FcInitLoadConfigAndFonts");
        var createPattern = (delegate* unmanaged<nint>)Export(library, "FcPatternCreate");
        var createObjects = (delegate* unmanaged<nint>)Export(library, "FcObjectSetCreate");
        var addObject = (delegate* unmanaged<nint, byte*, int>)Export(library, "FcObjectSetAdd");
        var list = (delegate* unmanaged<nint, nint, nint, FcFontSet*>)Export(library, "FcFontList");
        var getString = (delegate* unmanaged<nint, byte*, int, byte**, int>)Export(
            library,
            "FcPatternGetString"
        );
        var destroySet = (delegate* unmanaged<FcFontSet*, void>)Export(library, "FcFontSetDestroy");
        var destroyObjects = (delegate* unmanaged<nint, void>)Export(library, "FcObjectSetDestroy");
        var destroyPattern = (delegate* unmanaged<nint, void>)Export(library, "FcPatternDestroy");
        var destroyConfig = (delegate* unmanaged<nint, void>)Export(library, "FcConfigDestroy");

        var files = new List<string>();
        var config = init();
        if (config == 0)
            return files;
        var pattern = createPattern();
        var objects = createObjects();
        try
        {
            fixed (byte* file = "file\0"u8)
            {
                addObject(objects, file);
                var set = list(config, pattern, objects);
                if (set == null)
                    return files;
                try
                {
                    for (var i = 0; i < set->Count; i++)
                    {
                        byte* path;
                        if (
                            getString(set->Fonts[i], file, 0, &path) == FcResultMatch
                            && Marshal.PtrToStringUTF8((nint)path) is { Length: > 0 } found
                        )
                            files.Add(found);
                    }
                }
                finally
                {
                    destroySet(set);
                }
            }
        }
        finally
        {
            destroyObjects(objects);
            destroyPattern(pattern);
            destroyConfig(config);
        }
        return files;
    }

    static nint Export(nint library, string name) => NativeLibrary.GetExport(library, name);
}
