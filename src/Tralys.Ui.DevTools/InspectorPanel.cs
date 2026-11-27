using System.Runtime.CompilerServices;
using Tralys.Ui.Components;
using Tralys.Ui.Rendering;
using Tralys.Ui.Theming;

namespace Tralys.Ui.DevTools;

internal readonly record struct InspectorProps
{
    public required InspectorModel Model { get; init; }
}

internal sealed class InspectorRoot : Component<InspectorProps>
{
    protected override void Render(Ui ui, in InspectorProps p)
    {
        using (ui.Box(width: Length.Full, height: Length.Full))
        {
            using (ui.Box(grow: 1, overflow: Overflow.Clip, pointerEvents: PointerEvents.None))
                ui.InspectorOverlay(model: p.Model);
            ui.InspectorPanel(model: p.Model);
        }
    }
}

internal sealed class InspectorPanel : Component<InspectorProps>
{
    protected override void Render(Ui ui, in InspectorProps p)
    {
        var model = p.Model;
        var t = ui.Theme;
        using (
            ui.Box(
                direction: Direction.Column,
                width: Inspector.PanelWidth,
                height: Length.Full,
                overflow: Overflow.Clip,
                background: t.Color(ColorToken.BgSunken),
                border: new Border(new Thickness(1f, 0f, 0f, 0f), t.Color(ColorToken.Border)),
                fontSize: t.FontSize(TextVariant.Caption),
                fontWeight: t.Weight(WeightToken.Interface)
            )
        )
        {
            ui.InspectorToolbar(model: model);
            Caption(ui, "Elements");
            using (ui.Box(direction: Direction.Column, height: model.TreeHeight, shrink: 0f))
                ui.ElementTreePane(model: model, grow: 1);
            ui.ResizeHandle(
                edge: ResizeEdge.Bottom,
                value: model.TreeHeight,
                min: 48f,
                height: 4f,
                onValueChange: Callback<float>.Of(
                    model,
                    static (m, height) => m.TreeHeight = height
                )
            );
            using (ui.ScrollArea(horizontal: ScrollbarVisibility.Disabled, grow: 1, basis: 0f))
                ui.SelectionDetails(model: model);
        }
    }

    [FramePath]
    internal static void Caption(
        Ui ui,
        TextValue text,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Text(
            text,
            variant: TextVariant.Caption,
            color: ui.Theme.Color(ColorToken.FgMuted),
            margin: new Thickness(8f, 6f, 8f, 2f),
            file: file,
            line: line
        );

    [FramePath]
    internal static void Title(
        Ui ui,
        Node node,
        Paint component,
        Paint kind,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    ) =>
        ui.Text(
            node.Host is { } host
                ? ui.Format($"{ValueText.ShortName(host.ComponentType)}")
                : ui.Format($"{node.Kind}"),
            color: node.Host is null ? kind : component,
            file: file,
            line: line
        );
}

internal sealed class InspectorToolbar : Component<InspectorProps>
{
    protected override void Render(Ui ui, in InspectorProps p)
    {
        var model = p.Model;
        using (ui.Box(align: Align.Center, gap: 4, padding: 6))
        {
            using (ui.Tooltip(text: "Pick an element · Ctrl+Shift+C"))
                ui.Toggle(
                    text: "Pick",
                    value: model.Picking,
                    onValueChange: Callback<bool>.Of(model, static (m, on) => m.ChangePicking(on)),
                    size: ComponentSize.Xs
                );
            using (ui.Tooltip(text: "Flash what repaints"))
                ui.Toggle(
                    text: "Repaints",
                    value: model.ShowsRepaints,
                    onValueChange: Callback<bool>.Of(model, static (m, on) => m.ShowsRepaints = on),
                    size: ComponentSize.Xs
                );
            using (ui.Tooltip(text: "What the app's frames allocate"))
                ui.Toggle(
                    text: "Bytes",
                    value: model.ShowsFrameBytes,
                    onValueChange: Callback<bool>.Of(
                        model,
                        static (m, on) => m.ShowsFrameBytes = on
                    ),
                    size: ComponentSize.Xs
                );
            using (ui.Box(grow: 1)) { }
            ui.Button(
                text: InspectorModel.SpeedNames[model.SpeedStep],
                variant: ComponentVariant.Ghost,
                size: ComponentSize.Xs,
                onClick: Callback.Of(model, static m => m.CycleSpeed())
            );
        }
    }
}

internal sealed class ElementTreePane : Component<InspectorProps>
{
    static readonly KeyOf<InspectorRow> Key = static row => row.Key;

    static readonly Callback<TreeExpandedChange<InspectorRow>> Expand = Callback<
        TreeExpandedChange<InspectorRow>
    >.Of(static change => change.Row.IsExpanded = change.Expanded);

    protected override void Render(Ui ui, in InspectorProps p)
    {
        var model = p.Model;
        model.TreeScroll = ui.ScrollHandle();
        ui.Tree(
            items: model.Tree.Rows,
            itemKey: Key,
            item: Slot<InspectorRow>.Of(
                model,
                static (ui, m, row, _) => ui.ElementRow(item: row, model: m)
            ),
            value: model.TreeValue,
            onValueChange: Callback<UiKey>.Of(model, static (m, key) => m.SelectRow(key)),
            onExpandedChange: Expand,
            scroll: model.TreeScroll,
            size: ComponentSize.Xs,
            height: Length.Full
        );
    }
}

internal readonly record struct ElementRowProps
{
    public required InspectorRow Item { get; init; }

    public required InspectorModel Model { get; init; }
}

internal sealed class ElementRow : Component<ElementRowProps>
{
    protected override void Render(Ui ui, in ElementRowProps p)
    {
        var row = p.Item;
        var entry = ui.Model<ShownRow>();
        entry.Bind(p.Model, row);
        ui.TreeItem(content: Slot.Of(row, static (ui, r) => RowLabel(ui, r)));
    }

    [FramePath]
    static void RowLabel(
        Ui ui,
        InspectorRow row,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0
    )
    {
        var node = row.Node;
        var t = ui.Theme;
        var muted = t.Color(ColorToken.FgMuted);
        using (
            ui.Box(align: Align.Center, gap: 6, onHoverChange: row.Hover, file: file, line: line)
        )
        {
            InspectorPanel.Title(ui, node, component: default, kind: muted);
            if (Names.IdOf(node) is { } id)
                ui.Text(ui.Format($"#{id}"), color: muted);
            if (node.Kind == NodeKind.Text)
            {
                var text = node.Text;
                row.Shown.Set(text);
                ui.Text(
                    ui.Format($"\"{text[..Math.Min(text.Length, 40)]}\""),
                    color: t.Color(ColorToken.FgAccent)
                );
            }
            if (node.Kind == NodeKind.Layer)
                using (
                    ui.Box(
                        id: "layer-badge",
                        padding: new Thickness(4f, 0f, 4f, 0f),
                        radius: t.Radius(RadiusToken.Sm),
                        background: t.Color(ColorToken.BgAccentMuted)
                    )
                )
                    ui.Text(Names.Layer(node), color: t.Color(ColorToken.FgAccent));
        }
    }
}

internal sealed class ShownRow : UiModel<ShownRow.Values>
{
    public void Bind(InspectorModel model, InspectorRow row)
    {
        ref var d = ref Data;
        if (ReferenceEquals(d.Row, row) && ReferenceEquals(d.Model, model))
            return;
        Leave();
        d.Model = model;
        d.Row = row;
        model.ShownRows.Add(row);
    }

    protected override void Reset() => Leave();

    void Leave()
    {
        ref var d = ref Data;
        if (d.Row is { } row && d.Model is { } model)
        {
            model.ShownRows.Remove(row);
            if (row.Hovered)
                row.HoverChanged(false);
        }
        d = default;
    }

    internal struct Values
    {
        public InspectorModel? Model;
        public InspectorRow? Row;
    }
}

internal sealed class SelectionDetails : Component<InspectorProps>
{
    static readonly Hold[] Holds =
    [
        new("Hover", InputStates.Hovered),
        new("Pressed", InputStates.Pressed),
        new("Focused", InputStates.Focused),
        new("Disabled", InputStates.Disabled),
    ];

    protected override void Render(Ui ui, in InspectorProps p)
    {
        var model = p.Model;
        _ = model.Revision;
        var t = ui.Theme;
        var muted = t.Color(ColorToken.FgMuted);
        using (ui.Box(direction: Direction.Column, gap: 4, padding: new Thickness(8f, 4f, 8f, 8f)))
        {
            if (model.Selected is not { } node)
            {
                ui.Text("Nothing selected", color: muted);
                return;
            }

            using (ui.Box(align: Align.Center, gap: 6))
            {
                var strong = t.Color(ColorToken.FgStrong);
                InspectorPanel.Title(ui, node, component: strong, kind: strong);
                if (Names.IdOf(node) is { } id)
                    ui.Text(ui.Format($"#{id}"), color: muted);
            }
            if (node.Site.File is { } file)
                using (ui.Box(align: Align.Center, gap: 6))
                {
                    ui.Text(
                        ui.Format($"{Path.GetFileName(file.AsSpan())}:{node.Site.Line}"),
                        color: muted,
                        grow: 1,
                        maxLines: 1
                    );
                    if (model.OpenSource is not null)
                        ui.Button(
                            text: "Open",
                            variant: ComponentVariant.Ghost,
                            size: ComponentSize.Xs,
                            onClick: Callback.Of(model, static m => m.Open())
                        );
                }
            var boxed = node.Boxed ?? node;
            ui.Text(ui.Format($"at {new BoxText(boxed.ViewBounds, spaced: true)}"));
            ui.Text(
                ui.Format(
                    $"margin {new FourText(boxed.Place.Margin)} · border {new FourText(boxed.Layout.Border)} · padding {new FourText(boxed.Layout.Padding)}"
                ),
                color: muted
            );
            if (node.Place.Collapsed || node.Place.Hidden)
                ui.Text(node.Place.Collapsed ? "collapsed" : "hidden", color: muted);
            if (node.States != InputStates.None)
                ui.Text(ui.Format($"states {node.States}"), color: muted);

            using (ui.Box(gap: 10, padding: new Thickness(0f, 4f, 0f, 4f)))
            {
                var held = model.Held;
                for (var i = 0; i < Holds.Length; i++)
                {
                    var hold = Holds[i];
                    ui.Checkbox(
                        label: hold.Label,
                        value: (held & hold.State) != 0,
                        onValueChange: Callback<bool>.Of(
                            model,
                            hold,
                            static (m, h, _) => m.Toggle(h.State)
                        ),
                        size: ComponentSize.Xs,
                        key: i
                    );
                }
            }

            if (InspectorModel.ComponentOf(node) is not { Host: { } host })
                return;
            using (ui.Box(align: Align.Center, gap: 6, padding: new Thickness(0f, 6f, 0f, 2f)))
            {
                ui.Text(
                    ui.Format(
                        $"{ValueText.ShortName(host.ComponentType)} · renders {host.RenderCount}"
                    ),
                    color: t.Color(ColorToken.FgStrong),
                    grow: 1
                );
                ui.Checkbox(
                    label: "Defaults",
                    value: model.ShowsDefaults,
                    onValueChange: Callback<bool>.Of(model, static (m, on) => m.ShowsDefaults = on),
                    size: ComponentSize.Xs
                );
            }
            ui.PropertyList(model: model);
            ui.Checkbox(
                label: model.WatchCount > 0
                    ? ui.Format($"Break on change · {model.WatchCount}")
                    : "Break on change",
                value: model.Watching,
                onValueChange: Callback<bool>.Of(model, static (m, on) => m.Watching = on),
                disabled: model.WatchedProp is null,
                size: ComponentSize.Xs
            );

            ref var dependencies = ref host.Dependencies;
            ui.Text(ui.Format($"Reads {dependencies.Count} sources"), color: muted);
            if (host.EnvReads != EnvReads.None)
                ui.Text(ui.Format($"  environment {host.EnvReads}"), color: muted);
            if (host.StateReads != InputStates.None)
                ui.Text(ui.Format($"  states {host.StateReads}"), color: muted);
            using (ui.Box(direction: Direction.Column))
            {
                for (var i = 0; i < dependencies.Count; i++)
                    ui.Text(
                        ui.Format(
                            $"  {ValueText.ShortName(dependencies.SourceAt(i).GetType())} {model.Bits(dependencies.MaskAt(i))}"
                        ),
                        color: muted,
                        key: i
                    );
            }
            using (ui.Box(direction: Direction.Column))
            {
                var keys = host.UsedKeys.AsSpan();
                for (var i = 0; i < keys.Length; i++)
                    ui.Text(ui.Format($"  context {keys[i].ToString()}"), color: muted, key: i);
            }
        }
    }

    sealed record Hold(string Label, InputStates State);
}

internal sealed class PropertyList : Component<InspectorProps>
{
    protected override void Render(Ui ui, in InspectorProps p)
    {
        var model = p.Model;
        _ = model.Revision;
        var t = ui.Theme;
        var defaults = model.ShowsDefaults;
        var watched = model.WatchedProp;
        var props = model.Props;
        using (ui.Box(direction: Direction.Column))
        {
            for (var i = 0; i < props.Count; i++)
            {
                var row = props[i];
                if (row.IsDefault && !defaults)
                    continue;
                var selected = ReferenceEquals(row.Name, watched);
                using (
                    ui.Box(
                        gap: 8,
                        padding: new Thickness(4f, 1f, 4f, 1f),
                        radius: t.Radius(RadiusToken.Sm),
                        background: selected ? t.Color(ColorToken.BgAccentMuted) : default(Paint),
                        onClick: Callback.Of(model, row.Name, static (m, name) => m.Watch(name)),
                        key: i
                    )
                )
                {
                    ui.Text(
                        row.Name,
                        color: t.Color(ColorToken.FgMuted),
                        width: 120f,
                        maxLines: 1,
                        key: 0
                    );
                    ui.Text(row.Value.Text, grow: 1, maxLines: 1, key: 1);
                }
            }
        }
    }
}

internal static class Names
{
    public static string? IdOf(Node node) => node.Host is { Root: { } root } ? root.Id : node.Id;

    public static string Layer(Node layer) =>
        layer.Payload switch
        {
            LayerPayload { Props.Tier: LayerTier.Toast } => "layer · toast",
            LayerPayload { Props.Tier: LayerTier.Tooltip } => "layer · tooltip",
            _ => "layer",
        };
}
