using System.Text.Json;

namespace Tralys.Ui.Compare.Tests;

sealed class Scratch : IDisposable
{
    readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("ui-compare-");

    public string Root => _directory.FullName;

    public string Path(params string[] parts) => System.IO.Path.Combine([Root, .. parts]);

    public void Dispose() => _directory.Delete(recursive: true);
}

static class Known
{
    public static void Write(string path, params KnownEntry[] entries) =>
        File.WriteAllText(
            path,
            JsonSerializer.Serialize(new KnownFile([.. entries]), KnownJson.Default.KnownFile)
        );
}

static class Layouts
{
    public const string OneBox = """
        {"view":{"width":400,"height":300,"scale":1},"nodes":[{"path":"Box[0]","x":0,"y":0,"width":400,"height":300}],"consume":[]}
        """;
}
