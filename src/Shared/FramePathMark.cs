using Microsoft.CodeAnalysis;

namespace Tralys.Ui.CodeGen;

static class FramePathMark
{
    public const string Attribute = "[global::" + MetadataNames.FramePathAttribute + "]";

    public static bool Declared(Compilation compilation) =>
        compilation.Assembly.GetTypeByMetadataName(MetadataNames.FramePathAttribute) is not null;
}
