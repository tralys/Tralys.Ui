namespace Tralys.Ui;

/// <summary>What an <c>onHoverChange</c> is made on when its hover shows something only once the pointer has rested
/// for <see cref="HoverDelay"/>.</summary>
internal interface IHoverDelayed
{
    TimeSpan HoverDelay { get; }
}
