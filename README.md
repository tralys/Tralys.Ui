# Tralys.Ui

A UI library for .NET game clients, rendered through bgfx. You write views as C# components. A component renders
its nodes from its props and the observable models it reads, and renders again only when something it read
changes. **Once warm, a frame allocates nothing**, and analyzers keep it that way.

[![The gallery, showing every button variant held normal and hovered](https://raw.githubusercontent.com/tralys/Tralys.Ui/master/.github/gallery.png)](https://tralys.github.io/Tralys.Ui/)

Every component's stories run [in the browser](https://tralys.github.io/Tralys.Ui/), wherever WebGPU is available.

| Package | Role |
|---|---|
| `Tralys.Ui` | The core: components, flex and grid layout, input, focus, text editing, virtual lists and their item sources, overlays, animation, theming and the built-in components. Carries the generators and analyzers. |
| `Tralys.Ui.Engine` | What the core and renderers build on: draw lists, tessellation, fonts on FreeType and the installed ones, SVG paths, text layout, input contracts, popup placement, themes and their token compiler, and `AllocationGate`. |
| `Tralys.Ui.Core` | What every other package builds on: the pools and fault handling the runtime shares. Comes with any of them. |
| `Tralys.Ui.Bgfx` | The bgfx renderer, with SPIR-V, D3D11, Metal and WGSL shaders embedded. |
| `Tralys.Ui.Mvvm` | `ObservableObject`, `[ObservableProperty]`, `[NotifyPropertyChangedFor]` and `[DelegateCommand]` with their generators, plus `Command`, `ObservableText`, `ObservableList` and `ObservableListView`. |
| `Tralys.Ui.Docking` | Tab groups that split, float and tear out into windows, with layouts that save and load. |
| `Tralys.Ui.DevTools` | An in-app inspector for nodes, components, props, render counts and what each render read, plus layout, picking and repaint flashing. |
| `Tralys.Ui.Testing` | `UiDriver`, which mounts UI headless and clicks, types, drags and presses through real hit testing. |
| `Tralys.Ui.Mcp` | An MCP server in your app that lets an agent read its views and click and type through real hit testing. Needs the ASP.NET Core shared framework, so desktop and server hosts only. |
| `Tralys.Ui.Mcp.Client` | What a test or script driving that server calls: `UiMcpClient`, the tool names, and a parser for the snapshot it reads. |
| `Tralys.Ui.Compare` | `tralys-ui-compare`, a dotnet tool that compares two captures of the same views, pixels and layout, and reports what moved, resized, changed text or went missing. |

- Targets `net11.0`. The runtime packages are trim- and NativeAOT-compatible.
- Keep every Tralys.Ui package on one version: `Tralys.Ui.DevTools` and `Tralys.Ui.Testing` pin the core, the core
  pins `Tralys.Ui.Engine`, `Tralys.Ui.Mcp` pins the core and `Tralys.Ui.Mcp.Client`, and `Tralys.Ui.Engine` and
  `Tralys.Ui.Mvvm` pin `Tralys.Ui.Core`, each to the exact version of its own release.
- Preview: a release before 1.0 can break the API, and the
  [changelog](https://github.com/tralys/Tralys.Ui/blob/master/CHANGELOG.md) lists every break.

## Install

```sh
dotnet add package Tralys.Ui
dotnet add package Tralys.Ui.Bgfx
```

To hold your frame code to allocating nothing, add Tralys.Analyzers too (`dotnet add package Tralys.Analyzers`); its
other rules come with it. It generates the `[FramePath]` and `[ColdPath]` marks, which the generated code then carries.
Without it, the generated code carries no mark, and TRL3002 and TRL3005, which read the mark, stay silent.

## Use

```csharp
sealed partial class CounterModel : ObservableObject
{
    [ObservableProperty]
    public partial int Count { get; set; }

    public ObservableText Name { get; } = new();

    [DelegateCommand]
    void Increment() => Count++;
}

readonly record struct CounterProps
{
    public CounterModel? Model { get; init; }
}

sealed class Counter : Component<CounterProps>
{
    protected override void Render(Ui ui, in CounterProps p)
    {
        var model = p.Model!;
        using (ui.Box(direction: Direction.Column, gap: 8))
        {
            ui.Input(text: model.Name, placeholder: "Your name");
            ui.Text(ui.Format($"{model.Name.Span} clicked {model.Count} times"));
            ui.Button(text: "Add", onClick: model.IncrementCommand);
        }
    }
}
```

```csharp
var fonts = new FontCollection();
var text = new TextServices(fonts, fonts.Add(fontBytes), new BgfxTextureFactory());
var device = new BgfxRenderDevice();
var renderer = new BgfxViewRenderer(device);
var context = new UiContext(text);
var view = new UiView(context, host) { Size = new Size(1280, 720) };
view.Mount<Counter, CounterProps>(new CounterProps { Model = model });

// Each frame:
context.Advance(now);
view.Update();
device.BeginFrame();
renderer.Render(
    view,
    viewId: BgfxViewRenderer.DefaultLayerViews,
    firstLayerView: 0,
    layerViews: BgfxViewRenderer.DefaultLayerViews
);
```

- Your game owns bgfx: it starts bgfx through Bgfx.Net before making the device, and calls `Frame` after every view
  has rendered.
- Blurred shadows, masks, fades and clips that aren't axis-aligned rectangles render as layers, on the `layerViews` ids
  from `firstLayerView`, which run before `viewId`.
  - A layer past them draws without its effect and counts in `renderer.DroppedLayers`.

[`tests/Tralys.Ui.PackageSmoke`](https://github.com/tralys/Tralys.Ui/tree/master/tests/Tralys.Ui.PackageSmoke) is a
complete headless consumer: bgfx start-up, fonts, renderer, a model-bound component, a command, the inspector and a
test driver.

### Components

- A component is a sealed class over a `readonly record struct` of props. The generators give it its own call,
  `ui.Counter(model: model)`, which takes its props and the placement every node takes (`grow`, `margin`, `id`, ...).
- The analyzers require named arguments, `static` callbacks and slots, and keyed loops.
- A model property read during render is observed, so a change re-renders only the components that read it.
- An input edits its `ObservableText` in place: a keystroke makes no string, and re-renders what read the text.
- `ui.State` holds a component's own state. `ui.Remember` keeps a value, `ui.Effect` runs an effect and `ui.Loop`
  animates.
- `ui.Model<T>()` rents a `UiModel` kept from mount to unmount, which subscribes in `Mounted`.
- A scrollbar of your own draws over room its scroller keeps with `gutter:`, so showing it can't change what
  overflows.

### Hosting

- The host implements `IViewHost` (cursor, clipboard, text input).
- It feeds input through `PointerMove`, `PointerDown`, `PointerUp`, `PointerLeave`, `PointerCancel`, `Wheel`,
  `KeyDown`, `KeyUp`, `TextInput`, `Gamepad` and `Stick`.
- `WindowFocus` tells the view whether its window has the keyboard.
- `SystemFonts.Families` lists the fonts installed on the machine by the names `FontCollection.Find` matches, and
  `FontCollection.AddInstalled("Noto Sans")` opens one.

### Themes and icons

- `Themes.Dark` and `Themes.Light` ship with the engine.
- For your own themes, add W3C design tokens as `AdditionalFiles`: `*.tokens.json` files and one `*.resolver.json`.
  The build emits a `Themes` class. Your tokens lay over the built-in ones, so they set only what they change.
- Tokens are read as DTCG 2025.10 defines them once every file is merged: a token may take its `$type` from a group
  in another file or from the token it aliases, and a group may `$extends` another.
- Each context of the resolver's `theme` modifier compiles to a theme, and each of its `density` modifier to that
  theme's metrics at a `Density`; a density sets dimensions alone. Every other modifier compiles in its default
  context unless `<TralysTokenContexts>platform=web</TralysTokenContexts>` picks one; name several as `modifier=context`
  pairs separated by commas or semicolons. Naming `theme`, `density`, or a modifier or context the resolver lacks is
  error TRL4001.
- A colour is its `colorSpace` and `components`. Its optional `hex` must be `#RRGGBB`; it is the colour only for a
  space other than `srgb`, and one that disagrees with `srgb` components is warning TRL4005.
- A `rem` dimension needs the resolver to give the px of a rem, as `$extensions["io.github.tralys"].rem`.
- Colours and gradients the built-in vocabulary has no slot for go in groups your resolver declares under
  `$extensions["io.github.tralys"].groups`, each `{ "type": "HudColor" }` naming the enum the build emits for it. A
  render reads one as `ui.Theme.Color(HudColor.Health)` or `.Gradient(...)`; an `invariant` group's values must
  match in every theme and read as `Themes.Color(...)` or `Themes.Gradient(...)`. A colour or gradient nothing claims
  is warning TRL4003, and any other token no slot reads is info TRL4004.
- A `gradient` token's stops may be aliases, and `$extensions["io.github.tralys"].angle` sets its direction in CSS
  degrees, drawn as CSS draws it (`Paint.Linear(stops, angle)`).
- Icons come from your icon font. Add its `IconCodepoints.json` (or a `*.icons.json`) as `AdditionalFiles`, and set
  `<TralysIconFonts>lucide=lucide</TralysIconFonts>`.
- The build then emits an `Icons` class. Give `Icons.Set` to `UiContext.Icons`; a built-in icon role it leaves out is
  a build error.

### Tooling

- `new Inspector(view, host)` inspects a `UiView` from a view of its own.
- `UiDriver.Render(ui => ui.Counter(model: model))` mounts a component headless for a test.
  - Drive it with `Click`, `Type`, `Press`, `Drag` and `Settle`.
  - Each frame checks that what it kept matches a fresh pass, and `Dispose` mounts the root again with faults
    injected into your code, failing the test if the framework broke or didn't come back.
- `new McpServerHost(new(Port: 0, Name: "my-game")).AddUiTools(host)` serves your views to an agent over MCP on 127.0.0.1.
  - `host` lists the views and the input each goes through; drain `server.Thread` once per frame, where the tools run.
  - `ui_snapshot` lists what is on screen by ref, and `ui_click`, `ui_type`, `ui_key` and the rest drive it.
- `dotnet tool exec Tralys.Ui.Compare -- compare --out <dir> --set <name> <before> <after>` compares two directories
  of captures, each a `.png` beside its `LayoutDump`, and writes a report page; `--noise <file>` sets what counts as
  GPU noise.
- `[FramePath]` (Tralys.Analyzers) makes the analyzers reject allocation in your per-frame code and in everything of
  yours it calls. A component's `Render` and every method taking a `Ui` carry it.
  - `[ColdPath]` marks a callee that runs once for what it makes, such as a cache filled on first use.
  - A callback, handler, slot or draw lambda a frame path builds is `static` (TRL3002), so two of them compare equal.

### Shipping builds

- Nodes are told apart by their caller's source path, which the compiler writes into your assembly.
- A build step may replace each distinct path with a distinct token, and nodes stay apart.
  - The inspector can then no longer open the source.

### Custom renderers

- A renderer of your own reads a `DrawList`'s vertices, batches and layers.
- They are `[Experimental]` as TRL5001 while the vertex format may change: opt in with
  `<NoWarn>$(NoWarn);TRL5001</NoWarn>`.

## Render to a texture

A `BgfxRenderTarget` works both ways:

- To show your game's pixels in the UI (a minimap, or a 3D preview with `depth: true`), draw into its `FrameBuffer`
  and show it with `ui.Image(target)`.
- To put a view on a surface in your world, draw the view into a target and sample `target.Color`:

```csharp
const ushort layerViews = BgfxViewRenderer.DefaultLayerViews;
var target = new BgfxRenderTarget(512, 512, mips: true);
var renderer = new BgfxViewRenderer(device);
var view = new UiView(context, host) { Size = new Size(target.Width, target.Height) };
view.Mount<Panel, PanelProps>(props);

// Each frame, after device.BeginFrame(), on view ids that sort before the one sampling the target:
view.Update();
if (renderer.RenderTo(view, target, (ushort)(nextView + layerViews), nextView, layerViews))
    nextView += layerViews + 1;
```

- **Shared device:**
  - Make one `BgfxRenderDevice` after bgfx starts; every view's renderer shares it.
  - Call its `BeginFrame` once a frame, before any view renders.
- **View ids:**
  - The view's layers take the `layerViews` ids from `nextView`, and the view takes the id after them.
- **Redraws:**
  - `RenderTo` draws only when the view changed, so an idle panel costs no draw calls and no view ids.
  - Pass `force: true` when a texture the view draws has new pixels.
- **Texels:**
  - Coordinate (0, 0) is the view's top left.
  - Texels are premultiplied and gamma-encoded: blend with one and inverse source alpha.
  - In a lit or tone-mapped pipeline, convert them in your shader.
- **Input:**
  - Turn your ray hit into view pixels and call `PointerMove`, `PointerDown` and `PointerUp`.
  - While a press is held, keep sending moves after the ray leaves; otherwise call `PointerLeave`.
  - `PointerCancel` ends a press that never released. `WindowFocus` tells the view whether it has the keyboard.

## Platforms

| Platform | bgfx renderer | Status |
|---|---|---|
| Windows x64 | Direct3D 11, Vulkan | Tested in CI |
| Linux x64 | Vulkan | Tested in CI |
| macOS arm64, x64 | Metal | Tested in CI |
| Windows arm64 | Direct3D 11, Vulkan | Experimental: untested |
| Linux arm64 | Vulkan | Experimental: untested |
| iOS arm64 | Metal | Experimental: untested |
| Android arm64, x64 | Vulkan | Experimental: untested |
| Browser (WebAssembly) | WebGPU | The gallery only |

- bgfx's other renderers, OpenGL and OpenGL ES included, throw `NotSupportedException`.
- The browser gallery's [project](https://github.com/tralys/Tralys.Ui/tree/master/samples/Tralys.Ui.Gallery.Web)
  builds on a .NET 12 daily SDK.

## Limitations

- Text maps each character to its font's glyph and kerns the pairs, left to right.
- There are no OpenType substitutions, bidirectional text or colour glyphs. Ligatures, joining or reordering
  scripts, right-to-left text and emoji sequences don't render correctly.
- Editing still moves the caret and selects by whole user-perceived characters.

## Demo

From a clone of the repository:

```sh
dotnet run --project samples/Tralys.Ui.Demo -c Release
```

This opens a gallery of every component's stories; `--help` lists the options and F12 toggles the inspector.
`--mcp <port>` serves it to an agent over MCP. In the
[browser gallery](https://tralys.github.io/Tralys.Ui/), `?story=Switch.States` opens a single story.

## Contributing

Building, testing and releasing: [CLAUDE.md](https://github.com/tralys/Tralys.Ui/blob/master/CLAUDE.md).

## License

MIT.
