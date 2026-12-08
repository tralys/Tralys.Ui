namespace Tralys.Ui.Compare.Tests;

public sealed class CapturesTests
{
    [Test]
    public async Task A_route_found_by_its_name_pairs_only_with_a_capture_nothing_else_took()
    {
        var root = Directory.CreateTempSubdirectory("ui-compare-");
        try
        {
            var (a, b) = (Path.Combine(root.FullName, "a"), Path.Combine(root.FullName, "b"));
            foreach (
                var (dir, folder, name) in (ReadOnlySpan<(string, string, string)>)
                    [
                        (a, "Dialogs", "Settings"),
                        (a, "Main", "Settings"),
                        (a, "", "Profile"),
                        (a, "Old", "Help"),
                        (a, "Older", "Help"),
                        (b, "Main", "Settings"),
                        (b, "Account", "Profile"),
                        (b, "New", "Help"),
                    ]
            )
            {
                Directory.CreateDirectory(Path.Combine(dir, folder));
                File.WriteAllText(Path.Combine(dir, folder, name + Captures.LayoutExtension), "");
            }

            var pairs = Captures.Pair("desktop", a, b, null);
            string? After(string route) =>
                pairs.Single(pair => pair.Route == route).LayoutB is { } path
                    ? Path.GetRelativePath(b, path)
                    : null;

            await Assert.That(After("Dialogs/Settings")).IsNull();
            await Assert.That(After("Old/Help")).IsNull();
            await Assert
                .That(After("Profile"))
                .IsEqualTo(Path.Combine("Account", "Profile" + Captures.LayoutExtension));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
