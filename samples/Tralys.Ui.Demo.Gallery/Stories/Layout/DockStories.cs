using Tralys.Ui.Components;
using Tralys.Ui.Docking;
using Tralys.Ui.Fonts;
using Tralys.Ui.Mvvm;
using Tralys.Ui.Theming;

namespace Tralys.Ui.Gallery.Stories;

[Stories<Dock>("Layout")]
static class DockStories
{
    enum Layout : byte
    {
        Docked,
        Split,
        FloatingWindow,
    }

    static readonly Slot<DockElement> Panel = Slot<DockElement>.Of(
        static (ui, element, _) => Contents(ui, element)
    );

    [FramePath]
    public static void Default(Ui ui) => Show(ui, Layout.Docked);

    [FramePath]
    public static void Split(Ui ui) => Show(ui, Layout.Split);

    [FramePath]
    public static void FloatingWindow(Ui ui) => Show(ui, Layout.FloatingWindow);

    [FramePath]
    static void Show(
        Ui ui,
        Layout layout,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        using var fragment = ui.Fragment(file: file, line: line);
        var t = ui.Theme;
        var opened = ui.State(0);
        var desk = ui.Remember(
            (opened, layout),
            static a => Observation.Untracked(a, static a => new Desk(a.opened, a.layout))
        );
        using (ui.Box(direction: Direction.Column, width: 1000f))
        {
            using (ui.Box(align: Align.Center, padding: new Thickness(6f, 4f, 10f, 4f)))
            {
                ui.Button(
                    text: "Add document",
                    iconLeft: IconGlyph.Of(IconRole.Plus),
                    size: ComponentSize.Sm,
                    scheme: ColorScheme.Secondary,
                    variant: ComponentVariant.Ghost,
                    disabled: !desk.CanOpen,
                    onClick: desk.Open
                );
                ui.Text(
                    "Drag a tab to an edge to split it, or off the dock to float it",
                    color: t.Color(ColorToken.FgMuted),
                    textAlign: TextAlign.Right,
                    variant: TextVariant.Caption,
                    grow: 1f
                );
            }
            using (ui.Box(direction: Direction.Column, background: t.Color(ColorToken.BgSunken)))
                ui.Dock(
                    manager: desk.Manager,
                    content: Panel,
                    windowHost: ui.Use(StoryWindows.Key).Host,
                    height: 640f
                );
        }
    }

    [FramePath]
    static void Contents(Ui ui, DockElement element)
    {
        switch (element.Content)
        {
            case Forest forest:
                Explorer(ui, forest);
                break;
            case Source source:
                Code(ui, source);
                break;
            case Property[] rows:
                Properties(ui, rows);
                break;
            case Log log:
                Logged(ui, log);
                break;
            case Hit[] hits:
                Found(ui, hits);
                break;
        }
    }

    [FramePath]
    static void Explorer(
        Ui ui,
        Forest forest,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        using var fragment = ui.Fragment(file: file, line: line);
        var value = ui.State(forest.Selected);
        ui.Tree(
            items: forest.Rows,
            itemKey: Branch.Key,
            itemText: Branch.Named,
            value: value.Value,
            onValueChange: value.Setter,
            onExpandedChange: Branch.Expand,
            grow: 1f
        );
    }

    [FramePath]
    static void Code(
        Ui ui,
        Source source,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        var code = t.FontFamily(FontToken.Code);
        var lines = source.Lines;
        using (
            ui.ScrollArea(
                horizontal: ScrollbarVisibility.Auto,
                vertical: ScrollbarVisibility.Auto,
                padding: new Thickness(0f, 6f, 8f, 6f),
                grow: 1f,
                file: file,
                line: line
            )
        )
        {
            for (var i = 0; i < lines.Length; i++)
                using (ui.Box(gap: 12f, key: i))
                {
                    ui.Text(
                        ui.Format($"{i + 1}"),
                        color: t.Color(ColorToken.FgPlaceholder),
                        fontFamily: code,
                        textAlign: TextAlign.Right,
                        variant: TextVariant.Caption,
                        tabularDigits: true,
                        width: 32f
                    );
                    ui.Text(lines[i], fontFamily: code, variant: TextVariant.Caption);
                }
        }
    }

    [FramePath]
    static void Properties(
        Ui ui,
        Property[] rows,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        using (
            ui.Box(
                direction: Direction.Column,
                padding: new Thickness(10f, 4f, 10f, 4f),
                file: file,
                line: line
            )
        )
        {
            for (var i = 0; i < rows.Length; i++)
                using (ui.Box(align: Align.Center, gap: 8f, height: 28f, key: i))
                {
                    ui.Text(
                        rows[i].Name,
                        color: t.Color(ColorToken.FgMuted),
                        fontWeight: t.Weight(WeightToken.Interface),
                        variant: TextVariant.Caption,
                        width: 96f
                    );
                    ui.Text(
                        rows[i].Value,
                        trimming: TextTrimming.CharacterEllipsis,
                        grow: 1f,
                        minWidth: 0f
                    );
                }
        }
    }

    [FramePath]
    static void Logged(
        Ui ui,
        Log log,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        var code = t.FontFamily(FontToken.Code);
        using (
            ui.ScrollArea(
                horizontal: ScrollbarVisibility.Auto,
                vertical: ScrollbarVisibility.Auto,
                padding: new Thickness(10f, 6f, 10f, 6f),
                grow: 1f,
                file: file,
                line: line
            )
        )
        {
            for (var i = 0; i < log.Lines.Length; i++)
                ui.Text(log.Lines[i], fontFamily: code, variant: TextVariant.Caption, key: i);
            ui.Text(
                log.Summary,
                color: t.Color(log.Succeeded ? ColorToken.FgSuccess : ColorToken.FgMuted),
                fontFamily: code,
                variant: TextVariant.Caption,
                margin: new Thickness(0f, log.Lines.Length > 0 ? 18f : 0f, 0f, 0f)
            );
        }
    }

    [FramePath]
    static void Found(
        Ui ui,
        Hit[] hits,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "",
        [System.Runtime.CompilerServices.CallerLineNumber] int line = 0
    )
    {
        var t = ui.Theme;
        var code = t.FontFamily(FontToken.Code);
        using (
            ui.Box(
                direction: Direction.Column,
                padding: new Thickness(0f, 4f, 0f, 4f),
                file: file,
                line: line
            )
        )
        {
            for (var i = 0; i < hits.Length; i++)
                using (
                    ui.Box(
                        align: Align.Center,
                        gap: 8f,
                        height: 22f,
                        padding: new Thickness(10f, 0f, 10f, 0f),
                        key: i
                    )
                )
                {
                    ui.Text(
                        hits[i].Where,
                        color: t.Color(ColorToken.FgMuted),
                        fontFamily: code,
                        trimming: TextTrimming.CharacterEllipsis,
                        variant: TextVariant.Caption,
                        width: 196f
                    );
                    ui.Text(
                        hits[i].Line,
                        fontFamily: code,
                        trimming: TextTrimming.CharacterEllipsis,
                        variant: TextVariant.Caption,
                        grow: 1f,
                        minWidth: 0f
                    );
                }
        }
    }

    sealed class Source(string text)
    {
        public string[] Lines { get; } = text.Split('\n');
    }

    sealed record Property(string Name, string Value);

    sealed record Log(string[] Lines, string Summary, bool Succeeded);

    sealed record Hit(string Where, string Line);

    /// <summary>A story's dock and the documents its toolbar opens, each once: a closed document only hides, so opening
    /// it again on every press would never settle.</summary>
    sealed class Desk
    {
        readonly State<int> _opened;
        readonly DockElement[] _unopened;

        public Desk(State<int> opened, Layout layout)
        {
            _opened = opened;
            var m = Manager = new DockManager();
            var explorer = Tool("Solution Explorer", Forest.Solution());
            explorer.CanClose = false;
            Place(m, explorer, DockPosition.Left);
            Place(m, Tool("Properties", Selected), DockPosition.Right);
            if (layout == Layout.Docked)
            {
                var output = Place(m, Tool("Output", Build), DockPosition.Bottom);
                Place(m, Tool("Problems", Problems), DockPosition.Bottom);
                m.Activate(output);
            }
            var first = Place(m, Document("DockSplitView.cs", SplitView), DockPosition.Center);
            var second = Document("DockTabGroup.cs", TabGroup);
            second.IsDirty = true;
            Place(m, second, DockPosition.Center);
            if (layout == Layout.Split)
                m.DockRelativeTo(second, first, DockDirection.Right);
            if (layout == Layout.FloatingWindow)
                m.Float(
                    Registered(m, Tool("Find Results", Hits)),
                    x: 200f,
                    y: 80f,
                    width: 460f,
                    height: 220f
                );
            _unopened =
            [
                Registered(m, Document("DockModel.cs", Model)),
                Registered(m, Document("DockFloat.cs", Float)),
                Registered(
                    m,
                    Document("NotifyPropertyChangedForAttribute.cs", NotifyPropertyChangedFor)
                ),
            ];
            m.Activate(first);
        }

        public DockManager Manager { get; }

        public bool CanOpen => _opened.Value < _unopened.Length;

        public Callback Open => Callback.Of(this, static d => d.OpenNext());

        void OpenNext()
        {
            var next = _opened.Peek;
            if (next >= _unopened.Length)
                return;
            _opened.Value = next + 1;
            Manager.Show(_unopened[next]);
            Manager.Activate(_unopened[next]);
        }

        static DockElement Tool(string title, object content) => new(title) { Content = content };

        static DockElement Document(string title, Source source) =>
            new(title, DockType.Document) { Content = source };

        static DockElement Registered(DockManager manager, DockElement element)
        {
            manager.Register(element);
            return element;
        }

        static DockElement Place(DockManager manager, DockElement element, DockPosition position)
        {
            manager.Register(element);
            manager.Dock(element, position);
            return element;
        }
    }

    static readonly Property[] Selected =
    [
        new("Name", "DockSplitView.cs"),
        new("Folder", "src/Tralys.Ui.Docking/Components"),
        new("Build action", "Compile"),
        new("Size", "3,979 bytes"),
        new("Lines", "118"),
        new("Encoding", "UTF-8"),
    ];

    static readonly Log Build = new(
        [
            "Tralys.Ui.Mvvm -> src/Tralys.Ui.Mvvm/bin/Release/net11.0/Tralys.Ui.Mvvm.dll",
            "Tralys.Ui.Engine -> src/Tralys.Ui.Engine/bin/Release/net11.0/Tralys.Ui.Engine.dll",
            "Tralys.Ui -> src/Tralys.Ui/bin/Release/net11.0/Tralys.Ui.dll",
            "Tralys.Ui.Docking -> src/Tralys.Ui.Docking/bin/Release/net11.0/Tralys.Ui.Docking.dll",
        ],
        "Build succeeded.  0 Warning(s)  0 Error(s)  Time Elapsed 00:00:01.36",
        true
    );

    static readonly Log Problems = new([], "No errors or warnings.", false);

    static readonly Hit[] Hits =
    [
        new("Model/DockManager.cs:172", "public float ShareOf(DockSplit split)"),
        new("Model/DockManager.cs:179", "internal float ShareOfCurrent(DockSplit split) =>"),
        new("Model/LayoutSerializer.cs:214", "var share = manager.ShareOfCurrent(split);"),
        new(
            "Components/DockSplitView.cs:33",
            "var first = split.Dock?.Manager?.ShareOf(node) ?? 0.5f;"
        ),
        new("DockAllocationTests.cs:120", "await Assert.That(dock.Manager.ShareOf(split))"),
        new("DockViewTests.cs:315", "var mid = dock.Manager.ShareOf(split);"),
        new(
            "DockViewTests.cs:321",
            "await Assert.That(dock.Manager.ShareOf(split)).IsGreaterThan(mid);"
        ),
    ];

    static readonly Source SplitView = new(
        """
        using Tralys.Ui.Components;

        namespace Tralys.Ui.Docking;

        internal readonly record struct DockSplitViewProps
        {
            public DockNode? Node { get; init; }
        }

        /// <summary>A part of a dock's layout: a group's tab strip, or a split's two sides beside or above each other with
        /// a handle between them that trades their shares.</summary>
        internal sealed class DockSplitView : Component<DockSplitViewProps>
        {
            protected override void Render(Ui ui, in DockSplitViewProps p)
            {
                var boxRef = ui.Ref();
                var liveState = ui.State(float.NaN);
                var split = ui.Remember(
                    (boxRef, liveState),
                    static h => new SplitEntry(h.boxRef, h.liveState)
                );
                split.Host = ui.Self(p);
                split.Dock = ui.Use(Dock.Context).Dock;
                if (p.Node is DockTabs tabs)
                {
                    ui.DockTabGroup(tabs: tabs);
                    return;
                }
                if (p.Node is not DockSplit node)
                    return;

                var vertical = node.Orientation == SplitOrientation.Vertical;
                var first = split.Dock?.Manager?.ShareOf(node) ?? 0.5f;
                if (split.Live.Value is var live && !float.IsNaN(live))
                    first = live;
                var pair = split.Pair(vertical);
        """
    );

    static readonly Source TabGroup = new(
        """
        using Tralys.Ui.Components;
        using Tralys.Ui.Theming;

        namespace Tralys.Ui.Docking;

        internal readonly record struct DockTabGroupProps
        {
            public DockTabs? Tabs { get; init; }

            // A drag over a floating group can only join its tabs.
            public bool Floating { get; init; }
        }

        internal readonly record struct DockTabGroupContext(TabGroupEntry? Entry);
        """
    );

    static readonly Source Model = new(
        """
        using System.Numerics;
        using Tralys.Ui.Components;

        namespace Tralys.Ui.Docking;

        internal interface IDockDragSink
        {
            void DragStarted(bool byTitle, DockElement element, Vector2 point, Vector2 grab);

            void DragMoved(bool byTitle, Vector2 point, bool overStrip);

            void Dropped(bool byTitle, DockElement element, Vector2 point);

            void DragEnded();
        }
        """
    );

    static readonly Source Float = new(
        """
        using System.Numerics;
        using Tralys.Ui.Components;
        using Tralys.Ui.Theming;

        namespace Tralys.Ui.Docking;

        internal readonly record struct DockFloatProps
        {
            public FloatingWindow? Window { get; init; }

            /// <summary>Fills a window of its own: its title drags the window, and the window's frame resizes it.</summary>
            public bool HostedAlone { get; init; }
        }
        """
    );

    static readonly Source NotifyPropertyChangedFor = new(
        """
        namespace Tralys.Ui.Mvvm;

        /// <summary>Raises <see cref="ObservableObject.PropertyChanged"/> for <paramref name="propertyName"/> too whenever the
        /// <see cref="ObservablePropertyAttribute"/> property it is written on changes, as a property computed from it
        /// needs.</summary>
        [AttributeUsage(AttributeTargets.Property, AllowMultiple = true, Inherited = false)]
        public sealed class NotifyPropertyChangedForAttribute(string propertyName) : Attribute
        {
            public string PropertyName { get; } = propertyName;
        }
        """
    );
}
