using System.Buffers.Binary;

namespace Tralys.Ui.Fonts.Tests;

public sealed class SystemFontsTests
{
    static string Font(string name) => Path.Combine(AppContext.BaseDirectory, "Fonts", name);

    static InstalledFace Listed(InstalledFace? face) =>
        face ?? throw new InvalidOperationException("The index lists no such face.");

    [Test]
    public async Task A_family_is_listed_by_the_name_a_collection_finds_it_by()
    {
        var index = SystemFonts.Index([
            Font("Inter-Regular.otf"),
            Font("Inter-Medium.otf"),
            Font("Inter-SemiBold.otf"),
            Font("Inter-Bold.otf"),
        ]);
        using var fonts = new FontCollection();
        var semiBold = fonts.Add(Listed(index.Find("Inter", 600, false)));

        await Assert.That(index.Families).IsEquivalentTo(["Inter"]);
        await Assert.That(fonts.Find("Inter", 600)).IsSameReferenceAs(semiBold);
    }

    [Test]
    public async Task Find_picks_the_upright_regular_face_whatever_order_the_files_are_listed_in()
    {
        var index = SystemFonts.Index([
            Font("Inter-Bold.otf"),
            Font("Inter-SemiBold.otf"),
            Font("Inter-Medium.otf"),
            Font("Inter-Regular.otf"),
        ]);

        await Assert
            .That(Path.GetFileName(Listed(index.Find("Inter", 400, false)).Path))
            .IsEqualTo("Inter-Regular.otf");
    }

    [Test]
    public async Task A_face_in_a_collection_keeps_its_index()
    {
        var directory = Directory.CreateTempSubdirectory("system-fonts-");
        try
        {
            var collection = Path.Combine(directory.FullName, "Both.ttc");
            File.WriteAllBytes(
                collection,
                Collection(
                    File.ReadAllBytes(Font("Inter-Regular.otf")),
                    File.ReadAllBytes(Font("NotoSansSC-Subset.otf"))
                )
            );
            var noto = Listed(SystemFonts.Index([collection]).Find("Noto Sans SC", 400, false));
            using var fonts = new FontCollection();

            await Assert.That(noto.FaceIndex).IsEqualTo(1);
            await Assert.That(fonts.Add(noto).FamilyName).IsEqualTo("Noto Sans SC");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_font_installed_as_a_symbolic_link_is_listed()
    {
        var directory = Directory.CreateTempSubdirectory("system-fonts-");
        try
        {
            var link = Path.Combine(directory.FullName, "Inter.otf");
            File.CreateSymbolicLink(link, Font("Inter-Regular.otf"));

            var index = SystemFonts.Index([link]);

            await Assert.That(index.Families).IsEquivalentTo(["Inter"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_file_that_is_no_font_is_skipped()
    {
        var directory = Directory.CreateTempSubdirectory("system-fonts-");
        try
        {
            var junk = Path.Combine(directory.FullName, "Junk.ttf");
            File.WriteAllBytes(
                junk,
                [.. Enumerable.Range(0, 4096).Select(static i => (byte)(i * 31))]
            );

            var index = SystemFonts.Index([junk, Font("Inter-Regular.otf")]);

            await Assert.That(index.Families).IsEquivalentTo(["Inter"]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    public async Task A_variable_font_is_listed_as_its_named_instances_each_opening_at_its_own_weight()
    {
        var index = SystemFonts.Index([Font("Cantarell-VF.otf")]);
        using var fonts = new FontCollection();
        var bold = fonts.Add(Listed(index.Find("Cantarell", 700, false)));

        await Assert
            .That(index.Faces("Cantarell").Select(static face => face.Weight))
            .IsEquivalentTo([100, 300, 400, 700, 800]);
        await Assert.That(bold.Weight).IsEqualTo(700);
    }

    [Test]
    public async Task Every_family_this_machine_lists_opens_under_that_name()
    {
        var misnamed = new List<string>();
        foreach (var family in SystemFonts.Families)
        {
            using var fonts = new FontCollection();
            var opened = fonts.Add(Listed(SystemFonts.Find(family)));
            if (!string.Equals(opened.FamilyName, family, StringComparison.OrdinalIgnoreCase))
                misnamed.Add($"{family}: {opened.FamilyName}");
        }

        await Assert.That(misnamed).IsEmpty();
    }

    // A collection's table offsets count from the file's start, so each font's records move by where it lands.
    static byte[] Collection(params byte[][] fonts)
    {
        var offsets = new int[fonts.Length];
        var at = Align(12 + 4 * fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            offsets[i] = at;
            at = Align(at + fonts[i].Length);
        }
        var file = new byte[at];
        BinaryPrimitives.WriteUInt32BigEndian(file, 0x74746366);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(8), (uint)fonts.Length);
        for (var i = 0; i < fonts.Length; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(12 + 4 * i), (uint)offsets[i]);
            var font = file.AsSpan(offsets[i], fonts[i].Length);
            fonts[i].CopyTo(font);
            var tables = BinaryPrimitives.ReadUInt16BigEndian(font[4..]);
            for (var t = 0; t < tables; t++)
            {
                var record = font[(12 + 16 * t + 8)..];
                BinaryPrimitives.WriteUInt32BigEndian(
                    record,
                    BinaryPrimitives.ReadUInt32BigEndian(record) + (uint)offsets[i]
                );
            }
        }
        return file;
    }

    static int Align(int value) => (value + 3) & ~3;
}
