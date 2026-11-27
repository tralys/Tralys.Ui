using System.Reflection;
using Tralys.Ui.CodeGen;

namespace Tralys.Ui.Generators.Tests;

public sealed class MetadataNamesTests
{
    [Test]
    public async Task Every_name_the_analyzers_and_generators_look_up_names_a_type_the_packages_ship()
    {
        var compilation = Harness.Compile("");
        var names = typeof(MetadataNames)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .Select(f => f.GetRawConstantValue())
            .OfType<string>()
            .ToList();

        await Assert.That(names).Contains(MetadataNames.Ui);
        await Assert
            .That(names.Where(name => compilation.GetTypeByMetadataName(name) is null))
            .IsEmpty();
    }
}
