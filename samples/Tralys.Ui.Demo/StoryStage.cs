using Tralys.Ui.Gallery;
using Tralys.Ui.Gallery.Textures;
using Tralys.Ui.Rendering;
using Tralys.Ui.Testing;

namespace Tralys.Ui.Demo;

/// <summary>A context and a view showing one story at a time, 1272×808 at scale 1, in the gallery's fonts, icons and
/// images, in the dark theme at pointer density until its context says otherwise, recorded each frame into a draw list
/// no renderer submits, or drawn by one: what the story capture, the goldens and the sweep run. Its frames step a
/// sixtieth of a second, so it scrolls without gliding.</summary>
sealed class StoryStage : IDisposable
{
    public const int Width = 1272;
    public const int Height = 808;

    const int MostFrames = 600;

    readonly GalleryFonts _fonts;
    readonly Action<UiView> _draw;
    readonly Slot[] _held = new Slot[StoryStates.All.Length];
    TimeSpan _now;
    bool _showing;
    StoryState _shown;

    /// <summary>A stage that lays out and records without a GPU, its images known only by their size.</summary>
    public StoryStage()
        : this(new MemoryTextures()) { }

    StoryStage(MemoryTextures textures)
        : this(textures, textures, null) { }

    /// <summary>A stage whose glyph pages <paramref name="glyphs"/> makes, whose image keys
    /// <paramref name="images"/> resolves, and whose every frame, its view updated, ends in <paramref name="draw"/>,
    /// which draws it; null records it into a list no renderer submits.</summary>
    public StoryStage(ITextureFactory glyphs, ITextureProvider images, Action<UiView>? draw)
    {
        _fonts = new GalleryFonts(glyphs);
        Context = new UiContext(_fonts.Services, images);
        Configure(Context);
        UiChecks.Enable(Context);
        View = new UiView(Context, new TestHost()) { Size = new Size(Width, Height) };
        _draw = draw ?? Recorded(new HeadlessRecorder());
        Context.Advance(_now);
    }

    /// <summary>Sets <paramref name="context"/> up as a stage's: no smooth scrolling, and the gallery's icons.</summary>
    public static void Configure(UiContext context)
    {
        context.SmoothScrolling = false;
        context.Icons = Icons.Set;
    }

    public UiContext Context { get; }

    public UiView View { get; }

    /// <summary>The state the shown story's components are held in, from the next frame on.</summary>
    public StoryState State { get; set; }

    /// <summary>Mounts <paramref name="story"/> as the view's root, in place of the one shown.</summary>
    public void Show(Story story)
    {
        for (var i = 0; i < _held.Length; i++)
            _held[i] = StoryFrame.Of(story, StoryStates.All[i]);
        _showing = true;
        _shown = State;
        View.Mount(_held[(int)_shown]);
    }

    /// <summary>Moves the clock on by <paramref name="seconds"/>, holds the story's components in
    /// <see cref="State"/>, updates the view and records or draws it.</summary>
    [FramePath]
    public void Frame(double seconds = 1.0 / 60.0)
    {
        _now += TimeSpan.FromSeconds(seconds);
        Context.Advance(_now);
        if (_showing && State != _shown)
        {
            _shown = State;
            View.Mount(_held[(int)_shown]);
        }
        View.Update();
        _draw(View);
    }

    /// <summary>Shows <paramref name="story"/> and runs frames until it is <see cref="Settled"/>.</summary>
    /// <exception cref="InvalidOperationException">The story was still busy after 600 frames.</exception>
    public void Settle(Story story)
    {
        Show(story);
        if (!Settled())
            throw new InvalidOperationException(
                $"{story.Key} was still busy after {MostFrames} frames."
            );
    }

    /// <summary>Runs frames until two in a row leave the view without work (<see cref="UiView.HasWork"/>).</summary>
    /// <returns>Whether that took no more than <paramref name="maxFrames"/>.</returns>
    public bool Settled(int maxFrames = MostFrames)
    {
        var idle = 0;
        for (var i = 0; i < maxFrames; i++)
        {
            Frame();
            idle = View.HasWork ? 0 : idle + 1;
            if (idle == 2)
                return true;
        }
        return false;
    }

    /// <summary>The shown story's layout.</summary>
    public LayoutDump Layout() => LayoutDump.Of(View);

    /// <summary>What the view draws as it stands.</summary>
    public DrawCommandStream Draw() => DrawCommandStream.Of(View);

    public void Dispose()
    {
        View.Dispose();
        Context.Dispose();
        _fonts.Dispose();
    }

    static Action<UiView> Recorded(HeadlessRecorder recorder) => view => recorder.Record(view);
}
