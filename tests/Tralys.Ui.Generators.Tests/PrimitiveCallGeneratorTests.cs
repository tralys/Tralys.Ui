using Microsoft.CodeAnalysis;
using Tralys.Ui.Internal.Generators;

namespace Tralys.Ui.Generators.Tests;

public sealed class PrimitiveCallGeneratorTests
{
    [Test]
    public async Task A_primitives_call_carries_its_cores_documentation()
    {
        const string source = """
            using System;
            using Tralys.Ui;

            namespace Tralys.Ui
            {
                [AttributeUsage(AttributeTargets.Method)]
                sealed class PrimitiveAttribute : Attribute;
            }

            namespace Sample
            {
                public static partial class Dots
                {
                    /// <summary>A dot <paramref name="size"/> across.</summary>
                    [Primitive]
                    static void Dot(
                        Ui ui,
                        scoped in Placement place,
                        float size = 0,
                        UiKey key = default,
                        string file = "",
                        int line = 0
                    ) { }
                }
            }
            """;

        var output = Harness.Run([new PrimitiveCallGenerator()], Harness.Compile(source), out _);
        var call = output
            .GetTypeByMetadataName("Sample.Dots")
            ?.GetMembers("Dot")
            .OfType<IMethodSymbol>()
            .Single(m => m.IsExtensionMethod);

        await Assert
            .That(call?.GetDocumentationCommentXml())
            .Contains("<summary>A dot <paramref name=\"size\"/> across.</summary>");
    }
}
