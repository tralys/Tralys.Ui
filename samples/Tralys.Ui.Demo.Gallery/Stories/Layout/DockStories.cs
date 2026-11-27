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
            onExpandedChange: Tree<Branch>.ApplyExpanded,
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
            var first = Place(m, Document("SplitView.cs", SplitView), DockPosition.Center);
            var second = Document("TabGroup.cs", TabGroup);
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
                Registered(m, Document("DropTarget.cs", DropTarget)),
                Registered(m, Document("FloatingPanel.cs", FloatingPanel)),
                Registered(
                    m,
                    Document("InvalidatesPanelLayoutAttribute.cs", InvalidatesPanelLayout)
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
        new("Name", "SplitView.cs"),
        new("Folder", "src/Sample.Panels/Layout"),
        new("Build action", "Compile"),
        new("Size", "456 bytes"),
        new("Lines", "17"),
        new("Encoding", "UTF-8"),
    ];

    static readonly Log Build = new(
        [
            "Sample.Panels.Themes -> src/Sample.Panels.Themes/bin/Release/net11.0/Sample.Panels.Themes.dll",
            "Sample.Panels -> src/Sample.Panels/bin/Release/net11.0/Sample.Panels.dll",
            "Sample.Panels.Host -> src/Sample.Panels.Host/bin/Release/net11.0/Sample.Panels.Host.dll",
            "Sample.Panels.Tests -> tests/Sample.Panels.Tests/bin/Release/net11.0/Sample.Panels.Tests.dll",
        ],
        "Build succeeded.  0 Warning(s)  0 Error(s)  Time Elapsed 00:00:01.36",
        true
    );

    static readonly Log Problems = new([], "No errors or warnings.", false);

    static readonly Hit[] Hits =
    [
        new("SplitView.cs:8", "public float Share { get; private set; } = 0.5f;"),
        new(
            "SplitView.cs:14",
            "var first = Math.Clamp(Share * width + by, MinPane, width - MinPane);"
        ),
        new("SplitView.cs:15", "Share = first / width;"),
    ];

    static readonly Source SplitView = new(
        """
        namespace Sample.Panels;

        /// <summary>Two panes side by side; dragging the bar between them trades their widths.</summary>
        sealed class SplitView
        {
            const float MinPane = 48f;

            public float Share { get; private set; } = 0.5f;

            public void Drag(float by, float width)
            {
                if (width <= 2f * MinPane)
                    return;
                var first = Math.Clamp(Share * width + by, MinPane, width - MinPane);
                Share = first / width;
            }
        }
        """
    );

    static readonly Source TabGroup = new(
        """
        namespace Sample.Panels;

        sealed class TabGroup(params string[] titles)
        {
            readonly List<string> _tabs = [.. titles];

            public int Selected { get; private set; }

            public IReadOnlyList<string> Tabs => _tabs;

            public void Close(int index)
            {
                _tabs.RemoveAt(index);
                Selected = Math.Min(Selected, _tabs.Count - 1);
            }
        }
        """
    );

    static readonly Source DropTarget = new(
        """
        namespace Sample.Panels;

        enum Edge
        {
            Left,
            Right,
            Top,
            Bottom,
        }

        /// <summary>Where a dragged tab would land: along an edge, or into a group.</summary>
        readonly record struct DropTarget(Edge? Edge, int Group);
        """
    );

    static readonly Source FloatingPanel = new(
        """
        namespace Sample.Panels;

        sealed class FloatingPanel(string title, float x, float y)
        {
            public string Title { get; } = title;

            public float X { get; private set; } = x;

            public float Y { get; private set; } = y;

            public void MoveBy(float dx, float dy) => (X, Y) = (X + dx, Y + dy);
        }
        """
    );

    static readonly Source InvalidatesPanelLayout = new(
        """
        namespace Sample.Panels;

        /// <summary>Names another panel whose layout a change to this property invalidates too.</summary>
        [AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
        sealed class InvalidatesPanelLayoutAttribute(string panel) : Attribute
        {
            public string Panel { get; } = panel;
        }
        """
    );
}
