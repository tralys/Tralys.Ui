namespace Tralys.Ui.Fonts;

/// <summary>One face of a font file installed on the machine: the file, the face's index in it, and the family, weight
/// and slant FreeType reads from it, which <see cref="FontCollection.Find"/> matches once the face is added.</summary>
public readonly record struct InstalledFace(
    string Path,
    int FaceIndex,
    string FamilyName,
    int Weight,
    bool IsItalic
);
