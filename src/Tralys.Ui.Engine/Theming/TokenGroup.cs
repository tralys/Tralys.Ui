namespace Tralys.Ui.Theming;

/// <summary>The key to a group of an app's own design tokens in a <see cref="Theme"/>: the token compiler emits one
/// per group the app's resolver declares, and a typed read over it. Matched by instance, not by path.</summary>
/// <typeparam name="TValue">What each token of the group holds: a <see cref="Tralys.Ui.Color"/> or a
/// <see cref="Rendering.Paint"/>.</typeparam>
public sealed class TokenGroup<TValue>(string path)
{
    /// <summary>The group's path in the tokens, such as <c>hud</c>.</summary>
    public string Path { get; } = path;

    public override string ToString() => Path;
}
