using System.Collections.Concurrent;
using System.Numerics;
using Tralys.Ui.Fonts;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Testing;

/// <summary>Mounts UI on a view of its own and drives it as a host would: frames, input through real hit testing, and
/// queries over the node tree. It belongs to the thread that made it. Every frame runs <see cref="UiChecks"/>, and
/// <see cref="Dispose"/> mounts the root afresh with faults injected in place of calls of user code, and throws if the
/// framework broke under them.</summary>
public sealed partial class UiDriver : IDisposable
{
    internal const int MostFrames = 600;
    static readonly TimeSpan FrameTime = TimeSpan.FromSeconds(1f / 60f);

    readonly Setup _setup;
    readonly bool _sweeps;
    readonly UiContext _context;
    readonly TestHost _host = new();
    readonly HeadlessRecorder _recorder = new();
    readonly Thrown? _thrown;
    readonly Exception? _thrownBefore;
    TimeSpan _time;
    bool _disposed;

    UiDriver(Setup setup, Action<Exception>? onFault, TimeProvider? frozen)
    {
        _setup = setup;
        _sweeps = frozen is null;
        if (_sweeps)
        {
            _thrown = Thrown.InThisFlow();
            _thrownBefore = _thrown.Last;
        }
        _context = new UiContext(
            setup.Text ?? TestFonts.ForThisThread(),
            setup.Textures,
            setup.Theme,
            setup.Density
        );
        if (setup.Context is { } configure)
        {
            // Not counted: the sweep faults the UI under test, never its setup.
            try
            {
                configure(_context);
            }
            catch (Exception fault)
            {
                if (!UserCode.Claim(fault))
                    throw;
            }
        }
        if (frozen is not null)
        {
            _context.OnFault = onFault;
            _context.ReducedMotion = true;
            _context.Time = frozen;
        }
        else if (onFault is not null)
            _context.OnFault = onFault;
        UiChecks.Enable(_context);
        View = new UiView(_context, _host, setup.Scale)
        {
            Size = setup.Size == default ? new Size(800f, 600f) : setup.Size,
        };
        _context.Advance(_time);
        View.Mount(Slot.Of(setup.Root));
    }

    internal static UiDriver Twin(Setup setup, Action<Exception> onFault, TimeProvider frozen) =>
        new(setup, onFault, frozen);

    /// <summary>Mounts <paramref name="root"/>, lays it out and settles before returning.</summary>
    /// <param name="root">The root's content; it may capture, since it runs only on mount and on <see cref="Rerender"/>.</param>
    /// <param name="size">The view's size; 800 × 600 by default.</param>
    /// <param name="theme">The context's theme; dark by default.</param>
    /// <param name="density">The context's density.</param>
    /// <param name="scale">Device pixels per layout unit.</param>
    /// <param name="textures">What the context resolves image keys through; none by default.</param>
    /// <param name="text">The app's fonts, so text lays out to its metrics; by default the test face, Inter. The driver
    /// uses it on its own thread and leaves it undisposed.</param>
    /// <param name="context">Sets the context up before the root mounts, for the driver's view and for each one the
    /// sweep in <see cref="Dispose"/> mounts afresh, so they run the tree the test runs.</param>
    /// <param name="onFault">The context's <see cref="UiContext.OnFault"/> from the first frame on; the views the sweep
    /// mounts report to sinks of their own.</param>
    public static UiDriver Render(
        Action<Ui> root,
        Size size = default,
        Theme? theme = null,
        Density density = default,
        float scale = 1f,
        ITextureProvider? textures = null,
        TextServices? text = null,
        Action<UiContext>? context = null,
        Action<Exception>? onFault = null
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        var driver = new UiDriver(
            new Setup(root, size, theme, density, scale, textures, text, context),
            onFault,
            frozen: null
        );
        driver.Settle();
        return driver;
    }

    /// <summary>Runs <paramref name="test"/> with a driver on a thread of its own, which pumps a synchronization
    /// context so every await in the test resumes there. A test that fails fails as it threw, with no sweep after it
    /// (see <see cref="Dispose"/>). The rest is as <see cref="Render"/> takes it.</summary>
    public static Task Run(
        Action<Ui> root,
        Func<UiDriver, Task> test,
        Size size = default,
        Theme? theme = null,
        Density density = default,
        float scale = 1f,
        ITextureProvider? textures = null,
        TextServices? text = null,
        Action<UiContext>? context = null,
        Action<Exception>? onFault = null
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(test);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var pump = new Pump();
            SynchronizationContext.SetSynchronizationContext(pump);
            try
            {
                var driver = Render(
                    root,
                    size,
                    theme,
                    density,
                    scale,
                    textures,
                    text,
                    context,
                    onFault
                );
                try
                {
                    var running = test(driver);
                    running.ContinueWith(
                        static (_, state) =>
                        {
                            if (state is Pump waiting)
                                waiting.Complete();
                        },
                        pump,
                        TaskScheduler.Default
                    );
                    pump.Run();
                    running.GetAwaiter().GetResult();
                }
                catch
                {
                    driver.Close(sweep: false);
                    throw;
                }
                driver.Dispose();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
            finally
            {
                TestFonts.ReleaseThread();
            }
        })
        {
            IsBackground = true,
            Name = "UiDriver",
        };
        thread.Start();
        return done.Task;
    }

    public UiView View { get; }

    public Node Root => View.Root;

    public Node? Focused => View.Focused;

    /// <summary>The cursor the view last asked its host for.</summary>
    public Cursor? Cursor => _host.Cursor;

    /// <summary>The host's clipboard text.</summary>
    public string? Clipboard
    {
        get => _host.Clipboard;
        set => _host.Clipboard = value;
    }

    /// <summary>The text input the view asked its host to run, or null while none runs.</summary>
    public TextInputState? TextInput => _host.TextInput;

    /// <summary>The view-pixel rects the view last asked its host to keep system edge gestures off.</summary>
    public ReadOnlySpan<Rect> SystemGestureExclusions => _host.Exclusions;

    /// <summary>How many times the view has sent its host <see cref="SystemGestureExclusions"/>.</summary>
    public int SystemGestureExclusionsSent => _host.ExclusionsSent;

    /// <summary>What the last frame did.</summary>
    public FrameStats Stats { get; private set; }

    /// <summary>Renders the root again, as when what its delegate captured changed, then settles.</summary>
    public void Rerender()
    {
        View.VerifyAccess();
        View.RerenderRoot();
        Settle();
    }

    /// <summary>One host frame: moves the clock on by <paramref name="seconds"/>, updates the view and renders it.</summary>
    public void Frame(float seconds = 1f / 60f) => Step(TimeSpan.FromSeconds(seconds));

    void Step(TimeSpan by)
    {
        View.VerifyAccess();
        _time += by;
        _context.Advance(_time);
        View.Stats.Clear();
        View.Update();
        _recorder.Record(View);
        var stats = View.Stats;
        Stats = new FrameStats(
            stats.Renders,
            stats.NodeWrites,
            stats.Mounts,
            stats.Unmounts,
            stats.Layouts,
            stats.Paints,
            stats.Rebuilt
        )
        {
            View = View,
            Stamp = View.UpdateStamp,
        };
    }

    /// <summary>Runs frames until two in a row leave the view without work (<see cref="UiView.HasWork"/>); a forever
    /// loop doesn't hold it up, while a post timed to run within the frames left (<see cref="Dispatcher.PostAt"/>)
    /// does: the clock moves on to it in one frame, which counts as the frames it passes over. Once the clock has moved
    /// on to one, a timed post still waiting as the frames run out, as a hold-repeating control's next repeat does,
    /// leaves the view busy.</summary>
    /// <exception cref="InvalidOperationException">The view was still busy after <paramref name="maxFrames"/>.</exception>
    public void Settle(int maxFrames = MostFrames)
    {
        if (!Settled(maxFrames))
            throw new InvalidOperationException(
                $"The view was still busy after {maxFrames} frames."
            );
    }

    internal bool Settled(int maxFrames)
    {
        var idle = 0;
        var moved = false;
        for (var frame = 0; frame < maxFrames; frame++)
        {
            var step = FrameTime;
            if (idle == 2)
            {
                var wait = _context.Dispatcher.NextDue - _context.Now;
                if (wait / FrameTime > maxFrames - frame - 2)
                    return Idle(moved);
                step = wait;
                frame += (int)Math.Ceiling(wait / FrameTime) - 1;
                idle = 0;
                moved = true;
            }
            Step(step);
            idle = View.HasWork ? 0 : idle + 1;
        }
        return idle == 2 && Idle(moved);
    }

    bool Idle(bool moved) => !moved || _context.Dispatcher.NextDue == TimeSpan.MaxValue;

    /// <summary>The one node whose id is <paramref name="id"/>.</summary>
    public Node Get(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return NodeQueries.Single(Root, static (node, id) => node.Id == id, id, $"with id '{id}'");
    }

    /// <summary>The one text node whose text is exactly <paramref name="text"/>.</summary>
    public Node GetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return NodeQueries.Single(Root, IsText, text, $"with text '{text}'");
    }

    /// <summary>The one component node of <typeparamref name="TComponent"/> whose root has <paramref name="id"/>, or
    /// the one there is.</summary>
    public Node Get<TComponent>(string? id = null) =>
        NodeQueries.Single(
            Root,
            static (node, id) => IsComponent<TComponent>(node, id),
            id,
            $"with {typeof(TComponent).Name} '{id}'"
        );

    public IReadOnlyList<Node> All<TComponent>()
    {
        var found = new List<Node>();
        NodeQueries.Collect(
            Root,
            static (node, id) => IsComponent<TComponent>(node, id),
            (string?)null,
            found
        );
        return found;
    }

    /// <summary>Whether any node's id is <paramref name="id"/>, where <see cref="Get(string)"/> would throw for
    /// none.</summary>
    public bool Has(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return NodeQueries.Any(Root, static (node, id) => node.Id == id, id);
    }

    /// <summary>Whether a text node that nothing hides (<see cref="Node.IsShown"/>) reads exactly
    /// <paramref name="text"/>.</summary>
    public bool Shows(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return NodeQueries.Any(
            Root,
            static (node, text) => IsText(node, text) && node.IsShown,
            text
        );
    }

    /// <summary>The node <paramref name="node"/> lays out as: for a component, the first node its render made, past
    /// any component it renders in turn; any other node itself.</summary>
    /// <exception cref="InvalidOperationException">The component rendered no node.</exception>
    public static Node RootOf(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.LaidOut
            ?? throw new InvalidOperationException($"{Describe(node)} rendered no node.");
    }

    /// <summary>An id for a mounted component that stays while it stays mounted; a remount gets a new one.</summary>
    public long MountId(Node componentNode)
    {
        ArgumentNullException.ThrowIfNull(componentNode);
        return componentNode.Host?.MountId
            ?? throw new ArgumentException("The node hosts no component.", nameof(componentNode));
    }

    /// <summary>The worst bytes one call of <paramref name="frame"/> allocates on this thread once warm, as
    /// <see cref="AllocationGate"/> measures; <paramref name="frame"/> calls <see cref="Frame"/> itself.</summary>
    public long WorstFrameBytes(Action<UiDriver> frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return AllocationGate.WorstFrameBytes(() => frame(this));
    }

    public long WorstFrameBytes<TState>(TState state, Action<UiDriver, TState> frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        return AllocationGate.WorstFrameBytes(() => frame(this, state));
    }

    /// <summary>Presses and releases <paramref name="button"/> at <paramref name="target"/>'s
    /// <see cref="CentreOf(Node)"/>, through real hit testing.</summary>
    /// <exception cref="InvalidOperationException">The press would land on a node unrelated to the target.</exception>
    public void Click(
        Node target,
        MouseButton button = MouseButton.Left,
        ModifierKeys modifiers = default,
        bool settle = true
    ) => ClickAt(Aim(target), button, modifiers, settle);

    /// <summary>Clicks <paramref name="offset"/> from the top left of <paramref name="target"/>'s view bounds, carried
    /// through the transforms it draws with, so it lands on the same spot of a scaled or turned box.</summary>
    /// <exception cref="InvalidOperationException">The press would land on a node unrelated to the target.</exception>
    public void Click(Node target, Vector2 offset, bool settle = true)
    {
        var node = Acted(target);
        var bounds = node.ViewBounds;
        var point = Vector2.Transform(
            new Vector2(bounds.X, bounds.Y) + offset,
            UiView.DrawnTransform(node, out _)
        );
        ClickAt(Clear(View.AimAt(node, point)), MouseButton.Left, default, settle);
    }

    /// <summary>Clicks at <paramref name="viewPoint"/>, in layout units, whatever is there.</summary>
    public void Click(Vector2 viewPoint, bool settle = true) =>
        ClickAt(viewPoint, MouseButton.Left, default, settle);

    /// <summary>Moves the mouse to <paramref name="target"/>'s <see cref="CentreOf(Node)"/>, whatever is there.</summary>
    public void Hover(Node target, bool settle = true)
    {
        View.PointerMove(
            Pointer.Mouse,
            Pixels(CentreOf(target)),
            MouseButtons.None,
            false,
            default,
            _time
        );
        if (settle)
            Settle();
    }

    /// <summary>Moves the mouse to <paramref name="viewPoint"/>, in layout units, whatever is there.</summary>
    public void Hover(Vector2 viewPoint, bool settle = true)
    {
        View.PointerMove(
            Pointer.Mouse,
            Pixels(viewPoint),
            MouseButtons.None,
            false,
            default,
            _time
        );
        if (settle)
            Settle();
    }

    /// <summary>Moves the mouse out of the view.</summary>
    public void Unhover(bool settle = true)
    {
        View.PointerLeave(Pointer.Mouse);
        if (settle)
            Settle();
    }

    /// <summary>Sends <paramref name="key"/> down then up.</summary>
    public void Press(Key key, ModifierKeys modifiers = default, bool settle = true)
    {
        View.KeyDown(key, modifiers, false);
        View.KeyUp(key, modifiers);
        if (settle)
            Settle();
    }

    /// <summary>Sends <paramref name="text"/> as one text input, with no key events.</summary>
    public void Type(string text, bool settle = true)
    {
        ArgumentNullException.ThrowIfNull(text);
        View.TextInput(text);
        if (settle)
            Settle();
    }

    /// <summary>Focuses <paramref name="target"/> from code.</summary>
    /// <returns>Whether it took focus.</returns>
    public bool Focus(Node target, bool settle = true)
    {
        var focused = View.Focus(Acted(target));
        if (settle)
            Settle();
        return focused;
    }

    /// <summary>Where input meant for <paramref name="target"/> aims, in layout units: the centroid of what paint shows
    /// of it, where it draws, inside the shape the clips above it leave, never on that shape's edge, where the centre of
    /// its <see cref="Node.VisibleBounds"/> can fall; for a component, its root's.</summary>
    /// <exception cref="InvalidOperationException">The target shows nothing.</exception>
    public Vector2 CentreOf(Node target)
    {
        var node = Acted(target);
        return UiView.VisibleCentre(node, out var centre)
            ? centre
            : throw new InvalidOperationException($"{Describe(node)} shows nothing to click.");
    }

    /// <summary>The scroll of the nearest box at or above <paramref name="target"/> that scrolls, whether it was given a
    /// handle or keeps its scroll to itself, as a component that makes its own handle does.</summary>
    /// <exception cref="InvalidOperationException">Nothing at or above the target scrolls.</exception>
    public ScrollHandle ScrollOf(Node target)
    {
        var node = Acted(target);
        for (Node? n = node; n is not null; n = n.Parent)
        {
            if (n.Scroller is { } scroller)
                return scroller.Handle;
        }
        throw new InvalidOperationException($"Nothing at or above {Describe(node)} scrolls.");
    }

    /// <summary>Where the anchor and caret of the editable text at <paramref name="target"/> stand, in characters.</summary>
    /// <exception cref="InvalidOperationException">The target is no editable text.</exception>
    public TextSelection SelectionOf(Node target)
    {
        var node = Acted(target);
        return node.Payload is EditorPayload editor
            ? editor.Selection
            : throw new InvalidOperationException($"{Describe(node)} is no editable text.");
    }

    /// <summary>What the view draws as it stands, for goldens and comparisons.</summary>
    public DrawCommandStream Draw()
    {
        View.VerifyAccess();
        return DrawCommandStream.Of(View);
    }

    /// <summary>Holds <paramref name="states"/> on the components at and inside <paramref name="node"/>.</summary>
    public void ForceStates(Node node, InputStates states, bool settle = true)
    {
        View.ForceStates(Acted(node), states);
        if (settle)
            Settle();
    }

    void ClickAt(Vector2 point, MouseButton button, ModifierKeys modifiers, bool settle)
    {
        View.VerifyAccess();
        var pixels = Pixels(point);
        View.PointerMove(Pointer.Mouse, pixels, MouseButtons.None, false, modifiers, _time);
        View.PointerDown(Pointer.Mouse, pixels, button, modifiers, _time);
        View.PointerUp(Pointer.Mouse, pixels, button, modifiers, _time);
        if (settle)
            Settle();
    }

    Vector2 Pixels(Vector2 point) => point * View.Scale;

    Vector2 Aim(Node target)
    {
        View.VerifyAccess();
        if (!View.TryAim(target, out var aim))
            throw new InvalidOperationException(
                $"{Describe(Acted(target))} shows nothing to click."
            );
        return Clear(aim);
    }

    static Vector2 Clear(PressAim aim) =>
        aim.Covering is { } hit
            ? throw new InvalidOperationException(
                $"Input at {aim.Point} on {Describe(aim.Target)} would land on {Describe(hit)}, which is neither it nor its ancestor or descendant."
            )
            : aim.Point;

    static Node Acted(Node target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target.LaidOut ?? target;
    }

    static string Describe(Node node) =>
        node.Id is { } id ? $"'{id}'"
        : node.Kind == NodeKind.Text ? $"text '{node.Text}'"
        : $"{node.Kind} at {node.ViewBounds}";

    static bool IsComponent<TComponent>(Node node, string? id) =>
        node.Kind == NodeKind.Component
        && node.Component == typeof(TComponent)
        && (id is null || node.Host?.Root?.Id == id);

    static bool IsText(Node node, string text) =>
        node.Kind == NodeKind.Text && node.Text.SequenceEqual(text);

    /// <summary>Unmounts the root, then mounts it afresh on views of its own, once as it is and then with faults
    /// injected in place of calls of user code, and throws if the framework broke under them, or if once the faults
    /// stop and everything renders again, the view differs from the one mounted without them. A root whose own code
    /// faults or throws mounted afresh is left unswept. A sweep that fails once the test's code has thrown since the
    /// driver was made carries the last such exception beside its own, so a test failing inside a <c>using</c> keeps
    /// its failure.</summary>
    /// <exception cref="InvalidOperationException">Under an injected fault, a check failed or the framework threw, or
    /// the view didn't come back.</exception>
    public void Dispose() => Close(_sweeps);

    void Close(bool sweep)
    {
        if (_disposed)
            return;
        _disposed = true;
        var thrown = _thrown?.Last is { } last && last != _thrownBefore ? last : null;
        View.Dispose();
        _context.Dispose();
        if (!sweep)
            return;
        try
        {
            FaultSweep.Run(_setup, _context.Time);
        }
        catch (Exception failure) when (thrown is not null)
        {
            throw new InvalidOperationException(
                $"Before the fault sweep, the test's code last threw {thrown.GetType().Name}: {thrown.Message} (the test's own failure, if it failed). The sweep then failed: {failure.Message}",
                new AggregateException(failure, thrown)
            );
        }
    }

    sealed class Thrown
    {
        static readonly AsyncLocal<Thrown> Flow = new();

        static Thrown() =>
            AppDomain.CurrentDomain.FirstChanceException += static (_, e) =>
            {
                if (Flow.Value is { } flow)
                    flow.Last = e.Exception;
            };

        public Exception? Last { get; private set; }

        public static Thrown InThisFlow() => Flow.Value ??= new Thrown();
    }

    internal sealed record Setup(
        Action<Ui> Root,
        Size Size,
        Theme? Theme,
        Density Density,
        float Scale,
        ITextureProvider? Textures,
        TextServices? Text,
        Action<UiContext>? Context
    );

    sealed class Pump : SynchronizationContext
    {
        readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _work = [];

        public override void Post(SendOrPostCallback d, object? state) => _work.Add((d, state));

        public override void Send(SendOrPostCallback d, object? state) =>
            throw new NotSupportedException("The driver's thread runs posted work only.");

        public void Complete() => _work.CompleteAdding();

        public void Run()
        {
            foreach (var work in _work.GetConsumingEnumerable())
                UserCode.Run(work, static w => w.Callback(w.State));
        }
    }
}

/// <summary>The text input a view asked its host to run: the keyboard's kind, the caret's area in view pixels, whether a
/// touch or pen asked, and how many times it was started since none ran.</summary>
public readonly record struct TextInputState(
    TextInputKind Kind,
    Rect Area,
    bool ByContact,
    int Starts
);

/// <summary>What one frame did: host renders, nodes whose props changed, mounts and unmounts, nodes laid out without a
/// cache hit, nodes recorded again, and whether the draw list was rebuilt rather than patched or reused.</summary>
public readonly record struct FrameStats(
    int Renders,
    int NodeWrites,
    int Mounts,
    int Unmounts,
    int Layouts,
    int Paints,
    bool DrawListRebuilt
)
{
    internal UiView? View { get; init; }

    internal int Stamp { get; init; }

    /// <summary>How many times hosts of <typeparamref name="TComponent"/> rendered.</summary>
    /// <exception cref="InvalidOperationException">The view has updated since the frame these stats are of.</exception>
    public int RendersOf<TComponent>() =>
        View is null ? 0
        : View.UpdateStamp == Stamp ? View.Stats.RendersOf(ComponentType<TComponent>.Id)
        : throw new InvalidOperationException(
            "The view has updated since the frame these stats are of; read the driver's Stats again."
        );

    public bool Equals(FrameStats other) =>
        Renders == other.Renders
        && NodeWrites == other.NodeWrites
        && Mounts == other.Mounts
        && Unmounts == other.Unmounts
        && Layouts == other.Layouts
        && Paints == other.Paints
        && DrawListRebuilt == other.DrawListRebuilt;

    public override int GetHashCode() =>
        HashCode.Combine(Renders, NodeWrites, Mounts, Unmounts, Layouts, Paints, DrawListRebuilt);
}
