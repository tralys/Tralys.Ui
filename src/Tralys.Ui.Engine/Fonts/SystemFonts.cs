namespace Tralys.Ui.Fonts;

/// <summary>The scalable sfnt fonts installed on the machine, as the platform lists them: the registry and the Fonts
/// folders on Windows, fontconfig on Linux and FreeBSD (the XDG font folders without it), CoreText on macOS, and the
/// system font folders on Android; none anywhere else. The first call reads the tables of every installed face, and
/// what it finds is kept for the process.</summary>
public static partial class SystemFonts
{
    static readonly Lock Gate = new();
    static FontIndex? s_installed;

    /// <summary>The installed families, by the name <see cref="FontCollection.Find"/> matches, sorted ignoring
    /// case.</summary>
    public static IReadOnlyList<string> Families => Installed.Families;

    /// <summary>Every installed face of <paramref name="familyName"/>; empty when none is.</summary>
    public static IReadOnlyList<InstalledFace> Faces(string familyName) =>
        Installed.Faces(familyName);

    /// <summary>The installed face of <paramref name="familyName"/> that <see cref="FontCollection.Find"/> would pick
    /// for <paramref name="weight"/> and slant; null when no face of the family is installed, never a substitute.</summary>
    public static InstalledFace? Find(string familyName, int weight = 400, bool italic = false) =>
        Installed.Find(familyName, weight, italic);

    static FontIndex Installed
    {
        get
        {
            lock (Gate)
                return s_installed ??= FontIndex.Of(Files());
        }
    }

    static IEnumerable<string> Files()
    {
        if (OperatingSystem.IsWindows())
            return WindowsFiles();
        if (OperatingSystem.IsAndroid())
            return Scan(["/system/fonts", "/product/fonts"]);
        if (OperatingSystem.IsMacOS())
            return CoreTextFiles();
        if (OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD())
            return FontConfigFiles() ?? Scan(XdgFolders());
        return [];
    }

    static IEnumerable<string> XdgFolders()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } own
            ? own
            : Path.Combine(home, ".local", "share");
        yield return Path.Combine(data, "fonts");
        yield return Path.Combine(home, ".fonts");
        var shared = Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } dirs
            ? dirs.Split(':', StringSplitOptions.RemoveEmptyEntries)
            : ["/usr/local/share", "/usr/share"];
        foreach (var dir in shared)
            yield return Path.Combine(dir, "fonts");
    }

    static IEnumerable<string> Scan(IEnumerable<string> folders)
    {
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder))
                continue;
            foreach (
                var file in Directory.EnumerateFiles(
                    folder,
                    "*",
                    new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                    }
                )
            )
                yield return file;
        }
    }

    /// <summary>The faces of <paramref name="files"/>, which need not exist or be fonts.</summary>
    internal static FontIndex Index(IEnumerable<string> files) => FontIndex.Of(files);

    internal sealed class FontIndex
    {
        static readonly string[] Extensions = [".ttf", ".otf", ".ttc", ".otc"];

        readonly Dictionary<string, List<InstalledFace>> _byFamily;

        FontIndex(Dictionary<string, List<InstalledFace>> byFamily)
        {
            _byFamily = byFamily;
            Families = [.. byFamily.Keys.Order(StringComparer.OrdinalIgnoreCase)];
        }

        public IReadOnlyList<string> Families { get; }

        public IReadOnlyList<InstalledFace> Faces(string familyName)
        {
            ArgumentNullException.ThrowIfNull(familyName);
            return _byFamily.TryGetValue(familyName, out var faces) ? faces : [];
        }

        public InstalledFace? Find(string familyName, int weight, bool italic)
        {
            InstalledFace? best = null;
            var bestRank = long.MaxValue;
            foreach (var face in Faces(familyName))
            {
                var rank =
                    FontCollection.WeightRank(weight, face.Weight)
                    + (face.IsItalic == italic ? 0L : 1L << 40);
                if (rank < bestRank)
                {
                    best = face;
                    bestRank = rank;
                }
            }
            return best;
        }

        public static FontIndex Of(IEnumerable<string> files)
        {
            var byFamily = new Dictionary<string, List<InstalledFace>>(
                StringComparer.OrdinalIgnoreCase
            );
            var seen = new HashSet<string>(
                OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal
            );
            using var backend = new FreeTypeBackend();
            foreach (var file in files)
            {
                if (
                    !Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
                    || !seen.Add(Path.GetFullPath(file))
                )
                    continue;
                foreach (var face in backend.ReadFaces(file))
                {
                    if (face.FamilyName.Length == 0 || face.FamilyName[0] == '.')
                        continue;
                    if (!byFamily.TryGetValue(face.FamilyName, out var faces))
                        byFamily[face.FamilyName] = faces = [];
                    faces.Add(face);
                }
            }
            return new FontIndex(byFamily);
        }
    }
}
