using System.Runtime.CompilerServices;
using Tralys.Ui.Docking;

namespace Tralys.Ui.Gallery;

/// <summary>How a gallery hosts a story: at the view's top left at its own size, the root of a column that starts
/// there, so a story whose root grows or stretches itself fills the view.</summary>
public static class StoryFrame
{
    static readonly Action<Ui, Action<Ui>> Frame = static (ui, render) =>
    {
        using (ui.Box(direction: Direction.Column, align: Align.Start))
            render(ui);
    };

    static readonly Action<Ui, Windowed> FrameWithWindows = static (ui, story) =>
    {
        ui.Provide(StoryWindows.Key, new StoryWindows(story.Windows));
        Frame(ui, story.Render);
    };

    static readonly Action<Ui, HeldStory> FrameHeld = static (ui, held) =>
    {
        using (ui.Held(story: held.Story, state: held.State))
            held.Story.Render(ui);
    };

    /// <summary>The content a view mounts to show <paramref name="story"/> with its components held in
    /// <paramref name="state"/>.</summary>
    public static Slot Of(Story story, StoryState state) =>
        Slot.Of(new HeldStory(story, state), FrameHeld);

    /// <summary>The content a view mounts to show <paramref name="story"/>, whose docks tear panels out into
    /// <paramref name="windows"/>' windows, or into floats of their own without them.</summary>
    public static Slot Of(Story story, IDockWindowHost? windows = null) =>
        windows is null
            ? Slot.Of(story.Render, Frame)
            : Slot.Of(new Windowed(story.Render, windows), FrameWithWindows);

    /// <summary>A column at the start of its parent in which <paramref name="story"/>'s components show
    /// <paramref name="state"/> over their real states, for the story written inside it.</summary>
    [FramePath]
    public static Scope Held(
        this Ui ui,
        Story story,
        StoryState state,
        float gap = 0,
        Thickness margin = default,
        UiKey key = default,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Box(
            direction: Direction.Column,
            align: Align.Start,
            gap: gap,
            margin: margin,
            forceStates: state.Forced(),
            forceStatesOn: story.Component,
            key: key,
            file: file,
            line: line
        );

    sealed record Windowed(Action<Ui> Render, IDockWindowHost Windows);

    sealed record HeldStory(Story Story, StoryState State);
}

/// <summary>The windows a story's docks tear panels out into, which the app showing the stories provides.</summary>
public readonly record struct StoryWindows(IDockWindowHost? Host)
{
    public static readonly ContextKey<StoryWindows> Key = new("StoryWindows", default);
}
