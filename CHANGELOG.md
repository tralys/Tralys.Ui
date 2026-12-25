# Changelog

All notable changes to this project are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.10.1] - 2026-12-25

### Fixed

- `tralys-ui-compare calibrate` paints its faint tint on an element the tint changes. On one that is nearly black it
  changed nothing, and the comparer was reported to have missed it.

## [0.10.0] - 2026-12-22

### Added

- `Tree` takes `itemDisabled`: its rows grey out, and the keys and typing pass over them, built or not. A row disabled
  only through its `ui.TreeItem` was still selected by a key that reached it before it was built.

### Changed

- **Breaking:** `CollectionPicker` takes `items`, `itemKey` and `itemText` as required parameters, as `Combobox` does, in
  place of throwing at render without them.
- `Select`, `MultiSelect`, `Combobox` and `CollectionPicker` share one dropdown. When the lit row's item goes or is
  disabled, the nearest enabled row is lit in its place, where the keys went dead or took a row none could see; a new
  search shows its matches from the first; and a dropdown opens where its value is, not where it was last scrolled to.
- A press on an open `PickerField` or `CollectionPicker` closes its popup as it is released, as a `Select` does.
- A range, or every row, selected in a list leaves out the items it holds disabled, as `SelectionSet.Apply` applies it.
- A reordered `ListBox` row can be dropped beside a disabled one.
- A `Table` keeps each column's fitted or dragged width by the column, not by its place, as columns come and go, and a
  gripper stops at 16 units wide, where a column dragged to nothing couldn't be opened again.
- A `ScrollHandle` request made as a list is handed other items is kept for them, where it was dropped.
- A `CollectionPicker` whose search matches nothing stands at its least height, where it stood at its tallest.
- `SuggestionInput.OnDismiss` runs on a submit too, which drops an answer still on its way.
- A `GroupedList`'s `item` and `header` slots get their index in the group and among the groups, where they got 0.

### Fixed

- A `Table` given another column left its fitted ones out of line with their headers and with each other.
- Turning on a `Table`'s `resizable` or `onSortChange` while it showed left its headers as they were, `sort` with no
  `onSortChange` showed no direction, and a header wider than its fill column pushed those after it off their cells.
- Up and Down in a `Table` or `Tree` scrolled sideways went back to its left edge.
- A row held at a list's edge while the list scrolled under a still pointer dropped on the row it was over before, or
  nowhere.
- Replacing an item took the focus from the control inside its row, as from a check box that a press replaces the item
  of.
- End, Home and the arrows selected a disabled `Table` row not yet built.
- Tab into a `Tree` whose selected row is out of view selected the first row; it goes to the selected one.
- An item under a shut and an open row showed under neither in a filtered `TreeRows`.
- A `TreeItem`'s `depth`, `hasChildren` and `expanded` overrode those of the `Tree` row it stands for, drawing an arrow
  that did nothing or a shut row as open.
- `MultiSelect` could not be entered from the keyboard or a gamepad in touch density, or where its first enabled row was
  far down.
- A `Combobox` opened by its owner lit the row last lit, one whose owner refused to open kept the typed text, one whose
  items arrived after the typing lit none, and Tab left the popup open where nothing else took the focus.
- A `Select` opened before its items arrived never went to its value.
- A press on the padding of a `CollectionPicker` row picked it and left the popup open.
- A `VirtualList` whose rows overflow only beside its bar never settled, as its bar came and went.
- A row built again for another item kept how far a box inside it was scrolled, and where the keys were in a list
  inside it.
- Items inserted above the view of a `VirtualList` with a `gap` moved the rows in view by it.
- `ScrollTo` before a list's first layout stopped short among rows taller than its first estimate, an animated
  `ScrollToIndex` landed on another item as items came above it, and one over `ItemsSource.Matching` did as items came
  before the layout.
- A list whose selection handler moves the item focused another row.
- A `SuggestionInput`'s lit row stayed out of view past its `maxPopupHeight`, an answer opened its rows after a submit
  that cleared the text, and taking a row of rows its owner fills opened them again.
- A `GroupedList` refilled in one go lost its rows' focus and state, a value whose item came later wasn't scrolled to
  until the pointer moved, one set while the list was collapsed wasn't either, and a pick its owner refused moved the
  selected look to another group.
- Shift with an arrow moved the focus out of a list at its ends, a space typed while finding an item by its text ended
  the search, a grid `ListBox` with only `itemText` showed blank cards, and `onVisibleRangeChange` reported a range that
  never showed as items went.
- A `DataTable` its app pages went to its first page while it loaded, one asked for a page past its last didn't report
  the last, and one sorted by text ordered rows that differ only in case.
- A listener that threw as a `RowList` or a filtered source changed left the rest of the change undone, and one that
  threw as any items source changed kept the renders reading it from rendering again.

## [0.9.0] - 2026-12-20

### Added

- `ui.VirtualList` takes `fillWidth`, which widens a grid's columns to whole-unit shares of its width, and
  `rowGrowth`, which grows a fixed-height row by that much for each unit its column widens past `columnWidth`.

### Changed

- **Breaking:** `ui.VirtualList` given a `columnWidth` and no `columns` counts as many columns as its width holds as
  it is laid out, where it laid out one.
- **Breaking:** a horizontal virtual list, such as a `ListBox` strip, asks at its least for its padding and border
  across, not for its tallest item, as a list of rows does for its width; a strip that must keep its items' height
  in a column that shrinks gives itself one.

### Fixed

- A `ListBox` grid, and any virtual list, narrows with its container as it widens with it. A grid asked for the columns
  it last fit, and a list of rows for the widest row it had shown, as their least width, so a parent that sized to
  them, such as a grid's auto or `Fr` column, could grow but never shrink back.
- A virtual list's width no longer depends on whether its last layout kept room for its bar: it counts the room when
  its rows overflow the length it is offered, or when it is offered none and doesn't build every row.
- A `Table` fill column with no `Width` fits its header, not the cells it last grew to fit, so a table that was once
  wider narrows with its container as a fresh one does. Cells wider than the column's share clip.
- An empty virtual list's `ScrollHandle.Extent` is its padding, not its viewport, so `Select`, `MultiSelect` and
  `CollectionPicker` dropdowns whose items all go stand as tall as one opened with none.
- An `Overlay` decides which view edges it keeps clear of from its container, and its offsets when placed
  absolutely, not from its own last bounds, which take in the room it decides.
- A `ListBox` grid lays out its columns for the width it is given in the frame it is given it, where it laid them out
  for its last width first, and keeps its bar's room as a list of rows does, clipping its cards short of the bar.

## [0.8.1] - 2026-12-19

### Changed

- `Select`, `MultiSelect` and `Combobox` open and close their popup at once, as every other popup does, instead of
  fading it.

## [0.8.0] - 2026-12-18

### Added

- `BgfxReadback` reads a `BgfxRenderTarget`'s colour, or one of its mips, back to the CPU: `Read(view)` copies the
  target on a view that runs after those drawing into it and asks bgfx for the copy, and `TryLand` puts it in `Pixels`,
  RGBA rows from the top, once it arrives some frames later. A read bgfx refuses throws Bgfx.Net's
  `BgfxRefusedException`, and one the renderer can't perform `InvalidOperationException`.
- `BgfxViewRenderer.DefaultLayerViews`, the layer views to give each view's renderer unless its views need more.
- Windows arm64, Linux arm64 and iOS, for which Bgfx.Net 0.14 ships bgfx, as experimental platforms nothing tests yet.

### Changed

- **Breaking:** `[FramePath]`, `[ColdPath]` and the frame-path rules TRL2001–TRL2006 move to Tralys.Analyzers 0.3, as
  TRA0008–TRA0013 and `Tralys.Analyzers.FramePathAttribute` and `ColdPathAttribute`, which it generates into each
  assembly that references it. There the reach also follows a virtual call on `this` to its overrides, a member
  carrying an attribute whose class is marked is a frame path, and `[ColdPath]` takes a frame-path member off it.
  TRL3002 stays here, and holds what a frame path builds, no longer what it reaches. A project that references
  Tralys.Analyzers imports `Tralys.Analyzers` where it writes either mark, and the generated code carries
  `[FramePath]`; one that doesn't builds with its generated code unmarked, and TRL3002 and TRL3005, which read the mark,
  stay silent there.
- **Breaking:** Tralys.Ui.Bgfx is built on Bgfx.Net 0.14, whose API is new, so an app moves to Bgfx.Net 0.14 with it:
  `IBgfxTexture.Handle`, `BgfxImage.CreateTexture`, `BgfxRenderTarget.Color` and `BgfxRenderTarget.FrameBuffer` are its
  handles, in its `BgfxNet` namespace, which replaced `Bgfx.Net`. Code compiled against an earlier Tralys.Ui.Bgfx has
  to be rebuilt.
- **Breaking:** When bgfx refuses a texture or frame buffer they create, `BgfxRenderTarget`'s, `BgfxTextureArray`'s and
  `BgfxWritableTexture`'s constructors and `BgfxImage.CreateTexture` throw Bgfx.Net's `BgfxRefusedException`, whose
  `Reason` and message say why, instead of `InvalidOperationException`. `BgfxRenderDevice`'s constructor throws it too,
  where it went on with what bgfx never made.
- **Breaking:** `BgfxRenderTarget` implements `IBgfxTexture.Handle` explicitly, so it has no public `Handle`: read
  `Color`, the same texture.
- A `BgfxRenderTarget`'s frame buffer owns its colour and depth textures, which bgfx releases with it, so destroying
  `Color` throws `InvalidOperationException`, as Bgfx.Net does for any texture a frame buffer owns.

### Fixed

- Once bgfx refused to grow a `BgfxViewRenderer`'s vertex or index buffer, every later submit and `Dispose` used the
  buffer bgfx never made, which Bgfx.Net 0.14 throws on; the renderer skips that frame's draw and tries again on the
  next submit, which `RenderTo` makes even when nothing changed.
- A `BgfxTextureArray` 16384 texels wide, which bgfx makes, threw `OverflowException` instead of being created or
  written.

## [0.7.0] - 2026-12-10

### Added

- `AsyncCallback` and `AsyncCallback<TArg>`: an asynchronous delegate and its state, as a `Callback` is one that
  returns nothing. `Start` runs it and returns its task, which a throw faults whether it comes before the first await
  or after one.
- `Callback.TryInvoke` and `Callback<TArg>.TryInvoke` run the callback and hand back what it threw, rather than sending
  it to `OnFault` or the caller, for code with a place of its own for the fault, such as a task.
- `Query<TResult>` and `Query<TArg, TResult>`: a delegate an app answers a question with and its state, compared as a
  `Callback` is. `Ask` takes the answer to fall back on when the query is empty, its state has moved on, or it throws;
  a throw goes to `OnFault`.
- `Order<TItem>`: how a table column orders its rows, as a struct made with `Order<TItem>.Of`. An order, like a key,
  has no answer to fall back on, so a throw in it reaches the code that sorted. `Order<TItem>.Compare` and
  `KeyOf<TItem>.Read` answer for an app's own code, so one definition serves a list and the app's lookups.
- `SuggestionReply<TReply>`: a `RemoteSuggestions` reply and the rows to write it into.
- TRL3028 keeps a delegate an app hands over out of everything but a `[Seam]` type such as `Callback` or `Query`: a
  delegate parameter is only called, compared or handed on to a delegate parameter of Tralys code, and no member an
  app can set or override, nor a record's parameter, carries a raw delegate or a collection of them. TRL3029 rejects
  turning a value back into a delegate, by a cast, `as`, a pattern, `Unsafe.As` or `DynamicInvoke`, outside a
  `[Seam]` type. TRL3030 holds a field-like event's handlers to being handed to `UserCode.Raise`. TRL3031 reports a
  packable library that references Tralys.Ui.Core but can't reach its seam, rather than skipping it. Each rule judges
  one declaration or expression on its own. A `[Trusted]` member, or an assembly marked `[Trusted]` as a test library
  is, keeps its delegates raw by design.

### Changed

- **Breaking:** what an app hands Tralys.Ui to run later arrives as a callback, so a throw in it goes to `OnFault`
  rather than unwinding the framework partway through a change. `Dispatcher.Post` and `IUiDispatcher.Post` take a
  `Callback`, and `Dispatcher.Post(Action)` and `Post<TState>(TState, Action<TState>)` are gone. `Command` takes a
  `Callback` or an `AsyncCallback` to run, and `Command<T>` a `Callback<T>` or an `AsyncCallback<T>`.
  `Observation.Watch` reacts through a `Callback<T>`, and `Observation.Defers` writes through one.
  `ObservableList<T>.Subscribe` and `IReadOnlyObservableList<T>.Subscribe` take a `Handler<ListChange<T>>`, and
  `ListChangedHandler<T>` is gone. `LocalSuggestions` fills its names through a `Callback<List<string>>`,
  `Inspector.OpenSource` is a `Callback<string>`, and `McpThread.OnEveryDrain` takes a `Callback`.
  Make one from a method group, as `new Command(Callback.Of(Save))`, or from a lambda, as
  `new Command(Callback.Of(() => Save(draft)))`.
- **Breaking:** what Tralys.Ui asks an app outside a render arrives as a query, so a throw in it can't leave the
  framework halfway through a change. `Command` takes its `canRun` as a `Query<bool>`, and `Command<T>` as a
  `Query<T, bool>`; a command whose check throws can't run. `ListBox`, `Select` and `MultiSelect` take `ItemDisabled`,
  and `ui.VirtualList` its `itemDisabled`, as a `Query<TItem, bool>`, and an item it throws for is disabled.
  `ListBox.CanReorder` is a `Query<ListReorder, bool>`, and a move it throws for is refused. `RemoteSuggestions` takes
  the rows the client holds as a `Handler<SuggestionQuery>`, and `SuggestionWriter` is gone.
- TRL2001 to TRL2006 leave alone what a `throw` builds, as its message, since only a failure runs it: a frame path
  may throw `new InvalidOperationException($"...")` without moving the message into a helper.
- TRL3002 asks a callback, handler, slot or draw lambda to be static only where a frame path builds it, as a
  component's `Render` does. One built once, as a command is in its view model's constructor, may capture.
- **Breaking:** `Callback`, `Callback<TArg>`, `Handler<TEvent>`, the `RefAction` delegates and `Pooled` moved to
  Tralys.Ui.Core, in the same namespace, so Tralys.Ui.Mvvm takes them too; Tralys.Ui forwards them. A `Command`'s and
  a `Command<T>`'s conversion to a callback is declared on the command.
- A write `Observation.Defers` posts for an owner that is a pooled object does nothing once the object has been
  reused, as a callback over it does.
- TRL3023 holds a call to a `[UserCode]` member to the seam, however the code calls it: a method, a property or
  indexer accessor, an event accessor or an operator. It no longer traces delegates an app handed in from where they
  are held to where they are called; TRL3028, TRL3029 and TRL3030 keep such a delegate out of anything but a seam type.
- **Breaking:** what Tralys.Ui keeps of an app's to ask later arrives as a seam type, so no list, table or view holds
  an app's raw delegate. `KeyOf<TItem>` is a struct made with `KeyOf<TItem>.Of`, and `TextOf<TItem>` is gone: an
  item's text is a `Query<TItem, TextValue>`, on every list's `ItemText`, `GroupedList.GroupText`,
  `CheckList.ItemGroup`, a table column's `Text` and `ui.VirtualList`'s `typeahead`, and an item it throws for has none.
  A table column's `Compare` is an `Order<TItem>`. `Table.IsFullRow`, `IsRowDisabled` and `RowLook`, and
  `DataTable.Filter`, are queries: a row they throw for shows its cells, is disabled, draws as the rest, or is hidden.
  `GroupedList.GroupItems` is a `Query<TGroup, IItemsSource<TItem>?>`, and a group it throws for shows no items.
  `RowFilter<TRow>` takes a `Query<TRow, bool>`. `ObservableList<T>.ToView` makes its rows with a `Query<TItem, TRow>`,
  and a transform that makes no row faults the view as one that throws does; `ObservableListView.Filter` takes a
  `Query<TItem, bool>`. `Observation.Watch` selects through a `Query<T>`, and one whose state has moved on reacts to
  nothing. `RemoteSuggestions` fetches through a `Query<string, ValueTask<TReply>>` and writes through a
  `Query<SuggestionReply<TReply>, bool>`. A `Story`'s `Render` is a `Slot`. Declare one once, as
  `static readonly KeyOf<Row> ById = KeyOf<Row>.Of(static row => row.Id);`, and hand it over as before.
- TRL3024 asks `[UserCode]`, or `[Trusted]` for one Tralys calls raw by design, of every member an app can implement
  or override, a query as well as a method returning nothing, as TRL3023 honours the mark on every one: a method, a
  property or indexer accessor, an event's `add` and `remove`, and an instance compound-assignment or increment
  operator. A property or a field-like event takes the mark on itself for its accessors. A `sealed` interface member,
  a member of a type no app can derive from, and an override of `object`'s own members need none.

### Removed

- TRL3021. A dispatcher takes only a `Callback`, which checks a pooled state's generation, so nothing can post a
  pooled object as a tick's bare state.

### Fixed

- A throw from an app's code that Tralys.Ui asks outside a render no longer unwinds it partway through a change; it
  goes to `OnFault`, and Tralys.Ui carries on with a safe answer. A custom `IEasingFunction` that throws eases
  linearly. A custom layout's `Measure` that throws, or measures a size that isn't finite, measures zero, and the
  layout's children stay whole. An `ISelection` whose `Contains` throws shows the key unselected, and as a grouped
  list's collapsed groups, the group open. A `RowFilter` that throws hides the row in a `TreeRows`, as it does in a
  table. An `IDockSource` whose `DefaultPosition` throws docks where its type does by default. A `RemoteSuggestions`
  whose `write` throws refuses the reply rather than leaving its rows half written, and one whose `fetch` throws before
  it returns asks nothing.
- A key or text that throws partway through a change no longer leaves what Tralys.Ui was changing half done. A
  `SelectionSet` selecting all or a range reads every key before it changes, so it keeps its keys and its version. A
  grouped list reads every group's key, items and folding and every item's key before it rebuilds its rows, so it
  keeps the rows it had, and builds them again at its next render. A searched list's matches keep those found before
  the throw.
- A command bound to a pooled object or a ui handle with `With` neither runs nor can run once the object has been
  reused or the handle has gone, as a callback over it does.
- With `UiContext.SmoothScrolling` off, an animated `ScrollHandle.ScrollToIndex` showed the item at once but left a
  glide already running, which carried the list away from it; it stops the glide, as any scroll that moves at once
  does.
- Under a turned clip, the inspector's hover and repaint boxes filled the box around what the clip left of a node,
  past what shows; they fill what shows.

## [0.6.0] - 2026-12-09

### Added

- `Tralys.Ui.Testing`: `UiDriver.Hover(Vector2)` moves the mouse to a point, `UiDriver.GamepadDown` and `GamepadUp`
  hold a pad button as `KeyDown` and `KeyUp` hold a key, and `HeldPointer.Taken` tells whether the UI took the press.
- `itemDisabled:` on `VirtualList`: its arrows, Page Up and Down, Home, End and typing pass over an item it holds
  disabled, whether or not that item's row is built. `ListBox`, `Select` and `MultiSelect` hand it their disabled
  items.
- `disabled:` on `ActionPrompt`, which dims it and runs nothing, and `fillRule:` on `PathIcon`, the `FillRule` its
  figures fill by.
- Docking: `IDockWindow.Density`, a torn-out window's view pixels per desktop unit where its screen's density differs
  from `IDockWindowHost.MainWindowDensity`, and `IDockWindow.Resized`, raised as the user resizes the window. Both have
  default implementations; a host that gives them keeps a torn-out window's title under the pointer on a screen of
  another density, and the dock's record of the window's size.
- Design tokens: a group's `$root` token reads as its `default` member, and a colour's `alpha` may be a `$ref` to
  another colour's alpha.
- Correctness rules TRL3107 and TRL3207: the owner of a `[DelegateCommand]` or `[ObservableProperty]` is file-local, so
  the members generated for it, in a file of their own, can't reach it.
- TRL4004, a note for a token of a kind no token group holds, such as a dimension or a duration, that no slot reads.
- Design tokens: `rem` dimensions, at the px the resolver gives a rem as `$extensions["io.github.tralys"].rem`;
  weight 1000 and DTCG's named font weights, such as `"semi-bold"`; and `$extends`, by which a group takes the tokens
  and type of another that it leaves out.
- TRL4005, a warning for a design token whose `hex` disagrees with its `srgb` components.
- Design tokens: `<TralysTokenContexts>platform=web</TralysTokenContexts>` picks the context a resolver modifier other
  than `theme` and `density` compiles in, where each took its default; name several as `modifier=context` pairs
  separated by commas or semicolons. Naming `theme`, `density`, or a modifier or context the resolver lacks is
  TRL4001.
- `NumberPad` has a ± key, `NumberPadKeyKind.Negate`, shown above its tick with `NumberPadProps.HasSign`: a
  `MoneyInput` or whole-number `NumberInput` whose range holds values either side of zero shows it, so touch can enter
  a negative value. It flips the value's sign within the field's range, and digits typed after it lengthen the
  negative value; on an empty field it shows a minus, as typing one does, that the next digit types negative and a
  second ± or the back key drops.
- `LayoutEntry.Transform` and `LayoutEntry.Visible`: a `LayoutDump` holds where each node draws, under the transforms
  it and the nodes above it draw with, and the part of that the boxes clipping above it and its layer's area leave,
  written as `transform` and `visible` where they differ from its box. `LayoutDump.Parse` reads a dump written
  without them as one whose nodes draw whole where layout placed them.

### Changed

- Forcing `InputStates.Focused`, through `forceStates` or `UiView.ForceStates`, holds the focus a press gives, with no
  focus ring; forcing `InputStates.FocusVisible` holds the focus a key gives, ring and all. Forcing `Focused` used to
  show the ring too. The inspector's Focused hold forces `FocusVisible`.
- **Breaking:** `ui.VirtualList`, `ui.ActionPrompt` and `ui.PathIcon` take the new `itemDisabled:`, `disabled:` and
  `fillRule:`, which changes their signatures, so code compiled against an earlier Tralys.Ui has to be rebuilt.
- **Breaking:** scroll positions are doubles. `ScrollHandle.Offset`, `ScrollChange.Offset` and `ScrollChange.OffsetDelta`
  are a `ScrollOffset`, a new record struct of two doubles, `ScrollHandle.ScrollBy` takes one and
  `ScrollHandle.ScrollTo` takes doubles. `ScrollHandle.Extent` and `ScrollHandle.Viewport`, and `ScrollChange.Extent`,
  `ExtentDelta`, `Viewport` and `ViewportDelta`, are a `ScrollSize`, a new record struct of a double width and height.
  A `Vector2` converts to a `ScrollOffset`, and a `Size` to a `ScrollSize`, as it is, and back by a cast. A
  `Scrollbar`'s `Value`, `Min`, `Max`, `ViewportSize`, `LineStep` and `PageStep`, and the `ScrollbarChange.Value` it
  reports, are doubles. Past 16,777,216 pixels, as a million rows down a `VirtualList`, a float offset moved by two
  pixels at a time, the extent read rounded, and a `Scrollbar` over the list stepped and dragged from a rounded value;
  a scroll by one pixel there moves the list by one, and the offset at the end is the extent less the viewport.
- A pointer inside a modal layer, such as a `Dialog`, `Sheet` or `Overlay`, reaches nothing outside it: no click,
  double click, press, focus, hover, cursor, pan, drag, drop, wheel, edge scroll, context menu or pointer handler of
  the box it is written in or of those around that, and a press on a part of it that can't take the focus no longer
  focuses something behind it. While a modal stacks above a layer it doesn't hold, no press dismisses that layer. Such
  input used to bubble on past the modal, so a click on a dialog's body also ran a click of the card it was written
  in, and an `Overlay` over one card of a scrolling feed passed the wheel to the feed.
- `PathIcon` fills its figures by the nonzero rule, as SVG does, unless `fillRule:` says otherwise. It filled them
  even-odd, so a figure inside another drawn the same way round showed as a hole.
- `DrawingContext.DrawLine` lays a `GradientSpace.RelativeToBounds` or `GradientSpace.Angle` gradient over the line's
  box, as a path's stroke does. It laid it along the line's own turned frame, so a vertical line's top-to-bottom
  gradient ran across it.
- Past 65,536 pixels down a `VirtualList`, a row's `Node.Bounds` is measured from the last multiple of 65,536 the
  list's scroll offset has passed, where it was measured from the top of the content, which a float that far down
  can't hold to the pixel. A million rows down, each row now sits its whole height from the next, the list's extent
  and end offset are exact, and a row revealed there lands where it was asked to; `ViewBounds` reads as before.
- An arrow key or the D-pad moving the focus into a group Tab stops in once (`Navigation.Once`), such as a
  `RadioGroup`, lands on its selected stop, else the one last focused there, as Tab does; it landed on the nearest
  stop. A radio the focus reaches from outside its group isn't picked: only an arrow within the group picks. At the
  edges of a `Navigation.Cycle` arrow group that Tab stops in once, the D-pad passes on to the control beyond, where the
  arrow keys still wrap.
- A `VirtualList` given two items with one key reports it through `UiContext.OnFault`, once per list, and keeps one row
  for them. It used to leave a row behind as it scrolled among them.
- A transforming `ObservableListView` keeps the rows of the items a reset leaves in its list, making rows only for items
  new to it and disposing only those of items gone. It disposed every row and made them all again.
- `Node.VisibleBounds` is the box around what paint shows of a node, where it draws: its box under its own transforms
  and those above it, a custom layout's included, cut by every clip it draws under, each in its own space, so a clip
  cuts a turned node exactly: a clipping box's padding box, short of its scrollbar gutters, and a bounded layer's
  area. It was the node's layout box cut by the boxes above it, gutters included, so `UiDriver.Click`, `Hover` and
  `Drag`, `UiView.TryAim` and an MCP click aimed by node pressed where a scaled, turned or `ScaleToFit` node would lie
  untransformed, and could press a scroller's gutter in place of a node partly under it. `UiDriver.Click(node,
  offset)` carries its offset through the node's transforms too. `UiView.TryAim` and `UiDriver.CentreOf`, which the
  driver's input aimed by node goes through, aim at the centroid of what shows, inside it, where the centre of
  `VisibleBounds` can fall on the edge a clip leaves of a turned node and press what lies under it; a sliver thinner
  than float error, as a clip's edge leaves of a turned node, shows nothing.
- `UiContext.ReducedMotion` must be set on the context's thread, and setting it renders again what reads it, so a loop
  held at rest runs again as it turns off. Any thread could set it, and the change reached a loop only once it
  rendered again for another reason.
- On macOS a host reports Command as `ModifierKeys.Control`, the modifier shortcuts take, and `ModifierKeys.Gui` is the
  Windows or Super key. `Gui` was documented as Command too, and a host that reported Command so left Cmd shortcuts
  dead.
- `FrameStats.RendersOf` throws once the view has updated since the frame the stats are of, where it read the newest
  frame's count, and two `FrameStats` are equal when their counts are.
- TRL4001 also rejects a resolver set or modifier that `resolutionOrder` leaves out, which compiled with the tokens it
  held never read.
- TRL4001 also rejects an `$extensions["io.github.tralys"]` that is not an object, in a token file or the resolver,
  and an `$extensions` in a token file that is not one, each of which compiled as though it were absent. It names the
  file and the token or group.
- A density that sets a token other than a dimension, such as `size.x` typed as a colour, is a TRL4001 naming that
  density and the token's kind, where it could be reported as a dimension Tralys.Ui has no slot for.
- The token compiler reads a colour from its `colorSpace` and `components`, as DTCG defines it, rather than from its
  `hex`, which is an optional `#RRGGBB` fallback and the colour only for a space other than `srgb`. A colour may leave
  its `hex` out, or compose its `components` alone by `$ref`. An 8-digit `hex` is an error, its alpha belonging in
  `alpha`, and an `alpha` outside 0 to 1 or neither a number nor a `$ref` is an error rather than clamped or opaque.
- The token compiler types tokens once a theme's files have merged: a token's type is its own `$type`, else its
  nearest group's in any file, else that of the token it aliases. An app's file may leave `$type` out where the
  group it overrides has one. An alias to no token or to a token of another kind, an untyped alias to a type the
  compiler does not read, and an alias cycle are errors even when nothing reads the token; an alias chain is no
  longer cut off at 16 links, and the error for an alias to a group points to the group's `$root`.
- Under touch density a whole-number `NumberInput` whose `Min` is below zero opens its `NumberPad` in place of the
  signed soft keyboard it used to raise; where its range holds nothing above zero, the pad's digits type a negative
  value.
- TRL3017 also reports a pooled type that keeps a callback over itself through `??=` or another compound assignment,
  or in an auto-property.
- A member of an `extension(Ui ui)` block takes a `Ui` as a method with a `Ui` parameter does: TRL3005 has it marked
  `[FramePath]`, and TRL3003, TRL3023 and TRL3027 read its body as render code. The frame-path rules follow a call to
  an extension block member into its body whether it reads `ui.Member()` or `Extensions.Member(ui)`; the static form
  went unfollowed.
- The frame-path rules catch allocations they passed: TRL2003 a `params` collection that isn't a span, unless it is
  empty and of a type that shares its empty instance; TRL2005 a delegate to an extension method over its receiver; and
  TRL2006 a pattern that holds or deconstructs a value as a type that boxes it, and a `foreach` whose variable boxes
  each element. What a frame path reaches through an index or a range, a deconstruction, a positional pattern, a
  `with` or a collection expression is held to them too, as is a lambda handed to a frame-path parameter through `??`,
  `?:` or a `switch` expression. TRL3023 also reports a call to a delegate an app handed in that an array, an inline
  array or a captured primary-constructor parameter holds, that `Unsafe.As` casts, or that any operand of `??`, `?:` or
  a `switch` expression yields, and the call that hands such a delegate, or one read through `?.`, as an argument or
  the receiver of an extension block member, to a method of the same assembly that calls it outside the seam, directly
  or through the methods it passes it on to, naming those methods.
- `UiView.PointerUp` reports a release as taken exactly when `UiView.PointerDown` took its press, wherever it lifts
  and whatever it runs, so a host that sends what the UI leaves to its scene gets each press and its release together.
  It reported a release taken only when a handler stopped it, something ran, or it lifted over a disabled control: a
  held touch lifting with no long press or context menu, or a press dragged off a button and released over the
  background, reached the scene without its press, and a press on the background released over a disabled control
  came back taken.
- A press on the root component's own root is taken when that root can scroll, as `UiView.TakesPress` now reports
  too, and a press the UI doesn't take starts no pan. A touch on the background of a root that scrolls, such as the
  gaps of a full-view list, went to the host while its drag still panned the list.

### Fixed

- A `NumberInput` or `MoneyInput` showing a value whose text ran past 32 characters, such as `1e120` grouped,
  allocated as it showed it again once a full garbage collection under memory pressure had emptied the shared array
  pool .NET's `N` format grows its text through. The fields write the text themselves, exactly as the `N` format does
  in the current culture, and allocate nothing; a `NumberInputProps.Format` still formats through .NET.
- `Tralys.Ui.Mcp`: a tool taking a `long[]`, or answering a `List<long>` through `McpArgs.Json`, stopped
  `McpServerHost.Start` with no JSON metadata for the type; both are registered.
- A layer anchored to a turned or skewed box, or held by one through `containsLayers`, was placed against a box larger
  than where that box draws once a clip or another turn lay above it, each taken over the box around the last: it is
  placed against where the box draws and what the clips above it leave. A positioner with `Dismiss.AnchorHidden`
  dismisses once nothing of its anchor shows, its anchor's bounded layer and the clips above the box holding that
  layer included.
- The inspector's selection, gap, hover and repaint boxes outlined a node's layout box: they outline where it draws,
  under its transforms and those above it, and the hover and repaint boxes fill what the clips above it leave, with
  the rest of the node outlined faintly.
- A press ended without a click when the node it landed on was replaced under it, such as a label a pressed look
  swaps; it stays pressed and clicks as it lifts.
- A tap that stopped a coasting list clicked the row under it as it lifted, and a tap in a popover opened from a
  coasting list stopped the list instead of clicking there.
- A canvas took presses and hover where a clip had cut away what it drew.
- With `UiContext.PressKeepsFocus` off, lifting a press took the focus off whatever pressable held it by then, such as
  a button in a dialog the press opened; it lets go only of the focus the pressed node took.
- A layer at `Anchor.Pointer` opened where another finger was dragging, not where the pressing one lifted; it follows
  the pointer that last pressed, lifted or moved without pressing.
- A component holding two captures, as two fingers on its parts do, read `ui.IsCapturing` false once either let go.
- A drag held at a scroll edge after frames with nothing to do jumped by all the time since the last one; it scrolls
  steadily from the frame it reaches the edge.
- `NodeRef.ScrollIntoView` with `animate:` through nested scrollers moved the outer ones to where the node sat before
  the inner ones glided, leaving it out of view.
- A right click inside an open menu opened the context menu of what lay around it.
- A `ContextMenu` a held touch or pen opened sat at a hovering mouse or pen that moved in the frame it lifted; it opens
  where the right-click released or the held press lifted, and at `Anchor.Pointer` only when `Open` opens it with no
  such request.
- A touch or pen held on a menu's row and lifted played `HapticFeedback.LongPress`, though nothing ran.
- Escape on the trigger of a popover open in an `Overlay` closed the overlay; it closes the popover. A press on a
  `Select` option hanging past an `Overlay`'s panel counted as a press on its scrim, closing an overlay that closes on
  one. The panel could sit under a display cutout; where its scrim meets the view's edge, it keeps clear of
  `UiView.SafeInsets`.
- Actions a modal layer hid stayed out of `ui.ScopeActions` and the `ActionBar` after it closed, until something else
  changed them, and an action registered twice in a scope showed twice, the `ActionBar` faulting on the repeated key.
  `ui.ScopeActions` lists each action once, with the label of its first registration whose command can run, and
  enabled while `UiView.RunAction` would run something: a registration of it whose command can run, hidden or not,
  else an enabled, shown box carrying it, such as a `Button` given `action:`. An `ActionBar` showed the prompt of an
  action that couldn't run as live; it dims a prompt exactly while its key and its click would run nothing, following
  such a box from the next frame.
- A press on a `Tooltip`'s trigger released off it kept the tip from showing as the pointer came back; and as the
  pointer left a tipped trigger inside another, the outer tip showed at once, where it waits its delay now.
- A `RepeatButton` held by Space didn't look pressed, and lifting a second pointer, or releasing a mouse button other
  than the left, stopped its repeat while the first press held.
- A `TouchStick` or an aiming `TouchButton` unmounted while held never reported the end: the stick reports
  `StickStep.None` and the button its aim's release, as a cancel does.
- A `VirtualList` or `ListBox` whose `columns` changed while scrolled jumped to another item; it keeps the item its
  first line starts with. Page Down onto a disabled row stopped there; it goes on to the next enabled one. An item
  inserted among rows of mixed heights and scrolled to in the same update showed elsewhere as the list jumped.
- A `VirtualList` among rows unlike those it had shown placed the rows of a far offset, such as one its scrollbar's
  thumb was dragged to, by its estimate counted from the top, while its extent counted on from the rows it had shown,
  so the thumb jumped away from the pointer. An animated `ScrollHandle.ScrollToIndex` to an item far off started its
  glide from rows other than those shown, and a focused row scrolled far out of the list and revealed showed elsewhere
  than where it was revealed. Each now places the rows it hasn't built on from those it has.
- An animated `ScrollHandle.ScrollToIndex` to an item far off, past rows unlike those it had shown, ended away from the
  item, or with it out of view. The glide heads for the item as the rows it passes place it, and lands on it, aligned
  as asked.
- An open `Select` lit its disabled last item, never built, on End, and Enter then picked nothing; it passes over to
  the last enabled item. Over an `ItemsSource.Matching` source it opened away from a value far down its items.
- A `Combobox` with no items, opened by its chevron, lit a row that wasn't there instead of showing no results.
- A `LocalSuggestions` whose `fillNames` threw kept showing the rows of the text before; it shows the rows of the
  names filled before the throw.
- A double click on an open `MultiSelect`'s row left it ticked; it ticks and unticks it, as two clicks do.
- A `GroupedList` whose value went out of its rows, as its group folded, and came back didn't scroll to it again.
- Left on a `Tree` row under a disabled row selected that row; it goes on to the nearest ancestor that isn't disabled.
- A tab released over a box lying over another strip's tab row joined that strip; it tears off. `TabDragGroup.HitTest`
  with `exclude` passes over it in hit testing too, not only among the strips.
- A corner `ResizeHandle` with a `band` in a variant other than `Edge` took drags over its whole box; it takes them on
  its two bands, drawn as its edges.
- An owner's rewrite of an edit, from `ObservableText.Changed` or `onEdit`, such as a `NumberInput` or `MoneyInput`
  regrouping digits, made an undo step of its own; it joins the edit's. A keystroke the owner refuses left an empty
  step; it leaves none, and ends the typing run it broke into. Redo, once texts the app set had outgrown the history,
  gave back a step the history had dropped, and typing or pasting a C1 control character kept it in the text.
- An editable text given another `text` kept the old one's undo history, so an undo wrote the old text into the new,
  and never committed the old one's edit; it commits it, starts a history of the new text's own, and reports the
  selection at the caret that text asks for.
- A `NumberInput` stepped by a fractional `step` showed float noise such as `0.30000000000000004`; a step lands on as
  many places as the step or the value it starts from has. One whose `format` scales by thousands with commas before
  its point, such as `#,##0,K`, read what was typed a thousand times too small.
- A `MoneyInput` whose `min` is below zero dropped a typed minus sign; a lone one stays as typed, and the amount reads
  and settles negative.
- A `MoneyInput` whose `max` is zero or below took no digit from its `NumberPad`; its digits type a negative amount.
- A `NumberPad`'s − and + could step a `NumberInput` past a `min` above zero or a `max` below it, and committed
  nothing; they step, settle and commit as Up and Down do. After an edit from a keyboard, the pad's digits built on what
  the pad had typed before it; they build on the field's text, a lone minus typing a negative value.
- A `ColorPicker`'s hex box kept a code being typed after the square, a bar, a swatch or the previous colour picked
  another colour, showing a stale hex.
- A `Cooldown` in its last second rounded its tenths to the nearest, showing 0.0 with time left; it rounds them up, as
  it does whole seconds.
- An `Orb` `CircularProgress` in a box that isn't square stretched to fill it; it draws a circle centred in it.
- A focused `Tile` or `Card` radio showed its focus only by recolouring its frame, which a picked one already wore, so
  a picked option showed no focus; it draws a focus ring clear of its frame.
- Layout: a `Grid`'s auto track grew into room an `fr` track's content needed; a box whose content is wider than its
  `maxWidth`, measured at its max content, was as tall as its text unwrapped; in an `Align.Baseline` row, a box that
  centres its text, or otherwise places it below its own top, aligned as if the text sat at its top; and a span
  dropped from sized rich text in such a row kept drawing.
- A component whose size follows `ui.IsShown`, under a custom layout that shows or hides it by its size, threw as it
  flipped.
- A box holding a layer and faded through its `opacity` could draw the layer unfaded, or stale after it changed.
- A component that places its caller's children at its top level, in no node of its own, kept its caller's placement,
  such as `margin:`, on a child that had gone; it passes to whichever child comes first.
- `ui.Remember` called for two types from one line, as a generic helper does, handed one type's value back as the
  other.
- A faulted component, and one whose root it holds, didn't learn through `ui.IsShown` that the fault hid it, or that
  it showed again once it rendered clean. Content under `ui.Presence` whose first render faulted showed at once when
  it rendered clean; it fades in from nothing. An enter that faulted before it was ever drawn no longer renders, and
  reports its fault, again every frame.
- `UiView.PixelWidth` and `PixelHeight` came out a pixel more than the canvas at some fractional scales.
- `SystemFonts` listed a variable font once, at its default instance's weight; it lists each named instance at the
  weight its weight axis gives, and `IFontBackend.LoadFace` opens one from a face index's upper 16 bits, as FreeType
  does.
- A font whose kerning names a `latn` script beside `DFLT` was kerned by `DFLT`'s pairs alone; text takes `latn`'s,
  and `DFLT`'s for a pair `latn` leaves alone.
- A line couldn't break before an opening bracket anywhere after its text's first letter or digit; only a bracket
  right after a letter or digit, or their marks, stays joined to it, as Unicode's rule LB30 has it.
- An underline sat half its thickness low: `FaceMetrics.UnderlinePosition` is the middle of its stroke.
- `SvgPath` read a number after an exponent, as in `1e2.5`, as one number, drew nothing for an arc whose ends nearly
  meet or that sweeps no angle, and measured `Bounds` from the wrong point after a close.
- A path contour thinner than its anti-aliased fringe that fills nothing, such as a hairline hole, drew as a faint
  line.
- A retained `DrawList` kept drawing a gradient flat once it had found no free row in its ramp atlas; `RetainRamps`
  returns false then, so the list is built again.
- A `Theme` from `ThemeBuilder.Build` changed with its builder when the builder was changed after.
- The theme compiler: an `invariant` gradient group, or a theme context whose member would share a name with an
  `invariant` group's values, generated code that didn't compile, where the second is TRL4001 now; a token description
  with a line break broke its doc comment; a gradient that aliases another lost that one's angle; and TRL4003 reported
  a colour or gradient a slot reads through an alias.
- Generated calls and stories: a component whose base list is written on a later part of a partial class got no
  `ui.<Name>` call; a component whose props take a nullable type argument got one that warned; a file-local component
  got one that didn't compile, which TRL3006 reports now; and a story over a component no generated code can reach
  didn't compile, where it is left out now.
- The `[FramePath]` code fix, applied to a document or more at once, marked both parts of a partial method, which
  doesn't compile, and wrote a name another `FramePath` in scope could take. TRL3022 named a captured
  primary-constructor parameter by the compiler's field for it, and reported a partial property at its
  implementation.
- An `ObservableListView` whose filter reads other items didn't check a row again as an item its filter read changed.
- An `Observation.Watch` whose first select threw ran no reaction when a later one gave the type's default, such as 0
  or null.
- Docking: a floating window dragged by its title onto a tab strip didn't join it while the window lay under the
  pointer, and a drag over a group's compass could lose the group to a float beneath; a float a loaded layout placed
  past the dock's edge stayed there; and a split drag cancelled by Escape held its share over a later `Resize`.
- Docking: a side of a split resized to no share came back splitting evenly from a save and load; `Resize` clamps a
  share to just inside 0 to 1, so each side keeps a sliver. A split loaded with a side whose element registers later
  gave the sides after it the wrong share; `DockManager.Close` given an element twice closed it twice; `Unregister` of
  a hidden element a saved layout records raised no `LayoutChanged`; and an element's `Manager` change was raised
  mid-operation, not after it.
- The inspector allocated each frame for an optional text prop that changed, faulted on a value whose `ToString`
  throws, which it shows as such now, and could cut a node's text preview inside a surrogate pair.
- `McpServerHost` took Ctrl+C and SIGTERM from the app, and stopping it left a call that waits on frames waiting
  forever; it leaves the process's signals to the app, and fails such a call as it stops. `UiMcpClient` never
  disposed its HTTP transport.
- `ui_snapshot` wrote a label's line breaks as they were, breaking its line per node, and `UiSnapshotTree` read neither
  them nor a view name holding a space; it escapes them as `\n` and `\r` and reads them back.
- `tralys-ui-compare`: a capture whose image or layout can't be decoded is reported as unreadable, and an option given
  no value is refused, where each ended the run; a capture is paired with one of its file name in another folder only
  when that name is unique on both sides; an element past the narrower frame's edge is reported missing, and a
  difference in a frame's last rows or columns is found, where both were dropped; text on a gradient reads its ink and
  background the right way round; and a `--noise` file that measured one scope takes the other from the built-in
  measures.
- `tralys-ui-compare`'s report: with no `--known`, compare reads the file the page tells you to save to, so
  acceptances saved there apply; accepting an element only the second capture has no longer accepts a first-capture
  element at the same path; a save the page could only offer as a download no longer clears its record of unsaved
  acceptances; a reload no longer restores the search and filters; and a screen only one capture has, or one with no
  image, draws.
- `tralys-ui-compare` places an element where it draws, its transforms applied, so a scaled, rotated or moved
  element's box is compared where it lands and its text masked where it shows; and it looks for an element's pixels
  only where its clips leave it showing, so a row a list clipped out of sight is no longer compared, nor is a change
  painted over its box laid to it. The report's Boxes view outlines the part of each element that shows, its whole
  drawn box faint around it where a clip cuts it, and names the element on hover. `calibrate` tints an element by
  twice the driver noise bound in OKLab, where a fixed step of red could stay inside the bound, and moves only an
  element that draws something over what is behind it.
- A `UiModel` whose `Reset` threw went back to its pool, or on to the next item its row showed, still holding what it
  held for the last one: it is let go, its `Unmounted` run if it had mounted, and the next mount or item gets a fresh
  model.

## [0.5.1] - 2026-12-04

### Fixed

- A layer that draws nothing, its own box unpainted and all it holds hidden or collapsed, no longer takes keys,
  presses or Escape, or dismisses: a `Positioner` written every frame around content collapsed while closed, as
  `SuggestionInput` writes its list, took every key while nothing was focused and handed it to its owner.
- A `Tooltip` no longer covers a popover or menu opened from its trigger: a mouse or pen press on the trigger hides
  its tip until the pointer leaves the trigger, and no tip shows while a layer that takes input shows from inside the
  trigger, though the pointer over that layer or the focus in it counts as inside the trigger too.
- The `Tralys.Ui` package ships `Tralys.Ui.Analyzers.CodeFixes`, so an IDE offers the `[FramePath]` fix for TRL3005.

## [0.5.0] - 2026-12-03

### Added

- `Tralys.Ui.Mcp`: `McpServerHost` serves an app's views to an agent over MCP's HTTP transport on the loopback
  address. `AddUiTools(IMcpUiHost)` adds `ui_snapshot`, `ui_debug_snapshot`, `ui_click`, `ui_rclick`, `ui_hover`,
  `ui_mousedown`, `ui_mouseup`, `ui_wheel`, `ui_key` and `ui_type`, which press only where a press would land and
  name what covers the target when something does; `AddTools` adds the app's own. Tools run on the host's thread
  when it drains `McpThread`, once per frame, which allocates nothing while no call waits. `IMcpInput` routes a
  tool's input through the app's own, so its shortcuts see it; `DirectInput` feeds the view.
- `Tralys.Ui.Mcp.Client`: `UiMcpClient`, `UiToolNames` and `UiSnapshotTree`, which reads what `ui_snapshot` writes.
- `Tralys.Ui.Compare`, the `tralys-ui-compare` dotnet tool: compares two captures of the same views, pixels and
  `LayoutDump`s, classes each difference as noise, layout, text or missing, and writes a report page. `noise`
  measures what a repeat run or another GPU driver changes, for `--noise`.
- `LayoutDump.Load`, `LayoutDump.Parse`, `LayoutDump.FileExtension`, and `Crop` with `CroppedTo`, the part of the
  frame a capture's image was cut from.
- `Node.LaidOut`, `Node.VisibleBounds`, `Node.IsTransparent` and `Node.IsAncestorOrSelfOf`, and `UiView.TryAim` and
  `UiView.AimAt`, which give a `PressAim`: where a press on a node lands and what, if anything, is over it there.
- `SvgPath`, which parses SVG path data and adds it to a `PathBuilder`, and `PathIcon`, which draws one fitted to its
  box.
- `SystemFonts`: the installed faces by family, read through FreeType from the files the platform lists, and
  `FontCollection.Add(InstalledFace)` and `FontCollection.AddInstalled` to open one.
- Token groups: a resolver declares groups under `$extensions["io.github.tralys"].groups`, and the build emits an
  enum per group, `TokenGroup` keys, and `Theme.Color` and `Theme.Gradient` reads; an `invariant` group's colours
  must match in every theme and read as `Themes.Color`. `ThemeBuilder.Group` and `Theme.Group` hold the values.
- `gradient` tokens, whose stops may be aliases, and `Paint.Linear(stops, angle)`, a gradient at a CSS angle that
  `GradientSpace.Angle` pins to the painted bounds as CSS does.
- Correctness rules:
  - TRL3027: a render reads a property that never re-renders it.
  - TRL3301 and TRL3302: a subscription's `IDisposable` is dropped, or an event is subscribed and never
    unsubscribed.
- TRL4003, a warning for a design token no reader claims.

## [0.4.0] - 2026-12-02

### Added

- `Node.Inputs`, a `NodeInputs` set of the kinds of input a node's own handlers take, and `Node.Scroll`, the handle
  of the container a node scrolls as: what a test or a tool driving a view needs to find every control by what it
  handles rather than by its component's name.
- `Node.HoverDelay`, how long a pointer resting on a node waits before its hover opens a tooltip or a submenu: what a
  tool driving a view needs to rest only where resting shows something.
- `Node.Source`, the file and line of the call that wrote a node, which a node written again after it unmounted has
  again: what a tool driving a view needs to tell a control it has already driven from a new one.
- `Sheet` and `SheetEdge`: a modal panel the full height of the view, sliding in from its left or right edge over a
  scrim. Focus moves into it and stays there while it is open, and Escape or a press on the scrim reports
  `onOpenChange(false)`.
- `onItemInvoke:` on `Tree`, which reports a row's key when it is clicked or tapped, or when Enter is pressed on the
  focused row, even if that row is already selected. Arrow keys and typeahead only move the selection, so they don't
  report it.
- `TextInputKind.SignedNumber`, a number that may be negative and so needs a keyboard with a minus sign.

### Changed

- A `NumberInput` or `MoneyInput` whose `min` is below zero asks for `TextInputKind.SignedNumber`, so a soft keyboard
  offers a minus sign.

## [0.3.0] - 2026-12-01

### Added

- `ui.Model<T>()` and `ui.Model<TDep, T>(dep)` rent a `UiModel` from the framework's pool. A model's `Mounted` runs
  once the render that made it completes, `Unmounted` before it goes back, and `Reset` before it serves another mount
  or row. A `UiModel<TData>` keeps its per-mount values in `Data`, which is set to default each time. This replaces
  hand-written `Rent`/`Dispose` pools.
- `Dispatcher.Post(Callback)`: a posted tick checks its state's generation, so one posted for an earlier mount does
  nothing.
- `Dispatcher.PostAt(due, callback)` runs a callback at the first update once `UiContext.Now` reaches `due`. Until
  then it asks for no frame, and the view's `NeedsFrame` turns true as it comes due.
- `Tralys.Ui.Core`, the package `Tralys.Ui.Mvvm` and `Tralys.Ui.Engine` build on: `[FramePath]`, `[ColdPath]` and the
  runtime they share. Either brings it.
- `ScrollGutter` and `GutterMode`, with a `gutter:` parameter on `Box` and `VirtualList`: room a scroller keeps for
  its bars, inside its border. An auto gutter is kept exactly when the content laid out without it overflows. A bar
  drawn over it covers no content and can't make the content fit and hide itself.
- `gutter:` on `Grid`, which keeps room for its bars as `Box` does.
- `Tralys.Ui.Testing.UiChecks.Enable(context)` turns on the checks every `UiDriver` runs, for a test that drives a
  context of its own.
- `IsNone` and equality on `State<T>`, `NodeRef`, `ScrollHandle` and `NodeHandle`; `Node.Handle`.
- `ui.Effect` takes any state: a class, a ui handle or a value.
- `animate:` on `NodeRef.ScrollIntoView`.
- `KeyEvent.Take()`: the key bubbles no further and skips its default action.
- `FontCollection.Add(Stream)` reads a face from a stream, such as an embedded font's resource stream.
- `Tree<TRow>.ApplyExpanded`: an `onExpandedChange` that sets the row's `IsExpanded` as the tree asks.
- `ScrollAreaBar.Gutter(vertical, horizontal)` and `ScrollAreaBar.Edge(vertical, start, end)`: the room a scroller
  keeps for bars laid over its edges, and where such a bar lies, as a `ScrollArea` lays its own.
- `invalid:` on `Combobox`, which draws its border in the danger colour as an `Input`'s.
- `TabsVariant.Enclosed` and `variant:` on `Tabs`: a strip on a subtle surface over a rule, its tabs between dividers,
  the selected one open onto its panel with its accent along its top. `trailing:` on `TabsList` shows what follows the
  tabs, outside their scroll.
- Docking: `DockManager.Layout`, an immutable `DockLayout` of `DockNode`s (`DockTabs`, `DockSplit`, `DockFloatPart`)
  read through `Region`, `ElementsAt`, `TabsOf`, `WindowOf`, `ActiveTabOf` and `ShareOf`, and changed through `Show`,
  `Hide`, `Activate`, `Close`, `CloseWindow`, `MoveTab`, `DockInto` and `Resize`. `IDockSource.OnClosed` takes a
  `DockClosed`.
- Docking: `DockLayout.TabsOf(element)` and `DockLayout.WindowOf(element)` find an element in a layout, and
  `DockPositionExtensions.RootRegions` lists the five root regions in the order a layout keeps them.
- `HeldPointer.MoveTo(Vector2)` moves a held pointer to a point.
- `UiDriver.Render` and `UiDriver.Run` take `context:`, which sets the context up for the driver's view and for each
  view its sweep mounts afresh, and `onFault:`, the context's `OnFault` from the first frame on.
- Testing queries: `UiDriver.Has(id)` and `UiDriver.Shows(text)`, which don't throw; `UiDriver.RootOf(node)`, the node
  a component lays out as; `UiDriver.CentreOf(node)`; and `All`, `Single`, `Any` and `Above` on a `Node`, over it and
  the nodes under it, or the nodes above it. `UiDriver.Drag(from, by)` drags from a point and allocates nothing.
- `UiDriver.ScrollOf(node)`: the scroll of the nearest box at or above a node that scrolls, including one a component
  keeps to itself; `UiDriver.SelectionOf(node)`: an editable text's anchor and caret.
- `HeadlessRecorder` and `TestHost` in Tralys.Ui.Testing: a draw list no renderer submits and a window nothing shows,
  for a test or tool that runs a view of its own. `Inspector` is an `IRenderedView`, so either records it.
- `UiView.HasWork`, whether an update would change anything, which a host settles a view by.
- `Node.IsSpareRow`: a row a virtual list keeps to reuse. Testing's queries, `LayoutDump` and the inspector leave
  spare rows out.
- `DrawCommandStream.Commands`: each command's node path, name and operands as a `DrawCommand`.
- `[ObservedByHand(count)]` on an `ObservableObject` that reports properties of its own by hand: the generated
  `[ObservableProperty]` properties of it and of every type deriving from it are numbered after them. `TreeRow` and
  `DockElement` carry it.
- `ObservableObject.OnPropertyChanged(property, args, dependents)` tells a property's observers, then raises its
  `PropertyChanged` and its dependents', each told though one before it throws, as a generated set does.
- Correctness rules, which can't be suppressed:
  - TRL0002: a suppression names a correctness rule.
  - TRL3014 and TRL3015: a ui handle made with `new`, or a nullable ui handle.
  - TRL3016: a callback's state is a shape it can't keep.
  - TRL3017–TRL3022: a pooled type keeps a callback over itself, pools itself by hand, is made outside `ui.Model`,
    subscribes in its constructor, is posted as a tick's state, or is kept past its frame.
  - TRL3023 and TRL3024: user code called outside the user-code seam, or an app-implemented member not marked as
    user code.
  - TRL3025: a custom layout keeps instance state.
  - TRL3026: a hook keeps text it can't copy.
  - TRL3106: a `[DelegateCommand]` method no command can call: a generic one, or one taking its parameter by
    reference, as a ref struct or as a pointer.

### Changed

- **Breaking:** `State<T>`, `NodeRef` and `ScrollHandle` are readonly structs over cells the framework owns. `default`
  is none: reads give `default` and writes do nothing. `new` doesn't compile (TRL3014) and `NodeRef?` is rejected
  (TRL3015), so props that took `NodeRef?` or `ScrollHandle?` take the struct and test `IsNone` instead of `null`.
- **Breaking:** `NodeHandle` has no public constructor; a node's handle is `Node.Handle`.
- **Breaking:** a `Callback`, `Handler<T>` or `Slot` over a handle or a pooled object carries its generation, and one
  made for an earlier mount or a recycled row does nothing when invoked.
- **Breaking:** `IResettable` is gone, and TRL3011 with it. A recycled row resets only the models it took from
  `ui.Model`, through `UiModel.Reset`; a value it remembered is disposed and made again.
- **Breaking:** the `Host<TProps>` overloads of `Callback.Of`, `Callback<TArg>.Of` and `Handler<TEvent>.Of` fold into
  their one-state `Of`, and `NodeRef.ScrollIntoView` takes `animate`, so code compiled against an earlier Tralys.Ui
  that calls them has to be rebuilt.
- **Breaking:** docking. `DockGroup` is gone. The layout is an immutable value the manager changes, one whole
  operation at a time. `DockManager.DockToGroup` is `DockInto(element, DockTabs | FloatingWindow, index)`,
  `DockBySplit` folds into `DockRelativeTo`, and `DockElement.Show`, `Hide`, `Activate` and `Close` are on the
  manager. `IDockSource.DockElement` is gone. Dock events fire once, after each operation, and a tab docked into the
  group showing the active element becomes the active element. The saved layout keeps format "2", and a split saves
  its share pair.
- `DockElement` is an `ObservableObject`: `Title`, `IsDirty` and `CanClose` are observable properties with
  `SetTitle`, `SetIsDirty` and `SetCanClose` callbacks, and a write to one from another thread lands on the thread its
  readers render on.
- **Breaking:** `FramePathAttribute` and `ColdPathAttribute` moved to Tralys.Ui.Core, and Tralys.Ui.Engine forwards
  them. Tralys.Ui.Engine no longer brings Tralys.Ui.Mvvm with it.
- **Breaking:** the item sources (`IItemsSource`, `ItemsSource`, `ItemsSourceListeners`, `RowList<T>`, `TreeRows<T>`,
  `TreeRow`, `RowFilter`) moved from Tralys.Ui.Engine to Tralys.Ui, in the same namespaces, so code compiled against
  an earlier Tralys.Ui.Engine has to be rebuilt.
- **Breaking:** `ScrollArea` draws its bars over room its scroller keeps. `Padding` sits inside the viewport and
  scrolls with the children. The area clips, so like any scroll container it shrinks to nothing in a flex line or a
  grid's auto track.
- **Breaking:** `DrawCommandStream` moved from Tralys.Ui.Testing to Tralys.Ui, in namespace `Tralys.Ui` beside
  `LayoutDump`, and `UiDriver.Render` and `UiDriver.Run` take two more optional parameters, so code compiled against
  an earlier Tralys.Ui.Testing has to be rebuilt.
- `UiDriver.Settle` also waits for a post timed to run within its frames (`Dispatcher.PostAt`), moving the clock on
  to it in one frame. `AllocationGate` runs the frame once more after it measures, with the checks on.
- **Breaking:** `ScrollAreaBar.Shows` with `ScrollbarVisibility.Auto` follows the scroller's gutter where it keeps
  one, and its overflow where it doesn't. A bar that takes room beside its scroller must be backed by a `gutter:`
  and drawn over it, as `ListBox`, `Table`, `Tree` and the menus now do; a bar decided from overflow and placed in
  flow can show and hide each frame.
- **Breaking:** `Select`, `Combobox` and `MultiSelect` take `items` and `itemKey` as required parameters, and
  `Combobox` its `itemText`, in place of throwing at render without them; they lead the generated call.
- Every framework component's model comes from the framework's pools, as `ui.Model` rents them, so mounting one makes
  no model of its own.
- `Combobox` draws an `Input`: its border animates between states, its text sits a pixel nearer its edges, and it closes
  while disabled.
- A tooltip's delay, a menu row's hover delay, a toast's lifetime and a hold-repeating button, bar or slider track wake
  at their due time instead of updating every frame.
- The arrows of a menu and a tab strip pass over rows that are faulted or left out of the layout, as well as hidden and
  collapsed ones.
- Typing in a list, as `ListBox`, `Tree`, `MultiSelect` and a `VirtualList` with `typeahead:` take it, passes over the
  rows its arrows pass over, and a letter typed again steps through the rows starting with it, as in `Select`.
- A table's header draws its drop line as a list's reorder line, 1.5 wide.
- **Breaking:** a primitive's placement parameters, `grow` through `id`, come last in its signature, before `key`, as
  a component's do, so code compiled against an earlier Tralys.Ui has to be rebuilt. `VirtualList` takes its row slot
  as `item:`, and its grid row as `row:` where it took `gridRow:`.
- Correctness rules are not configurable and can't be suppressed by `#pragma`, `[SuppressMessage]` or a globalconfig.
  Performance hints such as TRL2101 stay configurable.
- A throw in a render, handler, effect, posted tick or model hook goes to `UiContext.OnFault`, and the framework
  carries on. With no `OnFault`, the first fault is thrown when the outermost call into the framework ends. When one
  observer or event handler throws, the others are still told.
- While a call into a `UiContext` runs, such as an update, input or posted work, the thread's `SynchronizationContext`
  posts to the context's `Dispatcher`, so code after an `await` in a handler, effect or render resumes on the context's
  thread at a later update. A handler that blocks that thread on a task whose continuation needs it waits forever.
- `Remember` disposes the old value once `create` has returned, not before.
- `UiModel.Mounted` runs after the first render completes. A faulted effect run or `Mounted` runs again after the
  host's next render.
- `UiDriver` checks every frame: a frame kept or patched must draw what a rebuild draws, a kept layout value must equal
  one worked out again, and the tree must be whole after each call into the framework. `Dispose` mounts the root again
  on views of its own with faults injected in place of user code, and throws if the framework broke or the view
  didn't come back once the faults stopped. Tests that passed may now fail, and each such failure is a defect.
  `AllocationGate` holds the checks off while it measures.
- A list whose width follows its rows grows as wider rows show and shrinks when a shown row comes back narrower. While
  it measures that width, a percentage of the row's cell counts as auto, as in CSS.
- A layer opened with `autoFocus`, and a modal as it opens, take the focus once their content has something to focus,
  not only at the moment they show.
- The dock draws its groups as framed panes, with enclosed tabs whose accent shows only in the group holding the
  active element; between them, and under an empty centre, it paints nothing, so the app's own ground shows. A tool
  alone in a docked group shows its title as a header with its close button, and a floating window holding one panel
  shows no tab, since its title bar names and moves it. A floating window is raised on a shadow, with a 28-pixel title
  bar. A tab shows its close button while selected or hovered, and a dirty one shows its unsaved dot until hovered.
  While a tab drags, the preview fills with the accent, and the dragged title moves below the compass rather than
  cover its targets.
- `Tabs`, its body and each `TabsPanel` shrink below their content, so a panel larger than the room scrolls or clips
  inside it instead of widening the tabs.
- A multi-column `VirtualList` takes the whole of a bounded cross size. Under an unbounded one it is
  `columns × (columnWidth or its widest cell)`.
- Gamepad East cancels a running drag-and-drop before any handler, shortcut, action or layer hears it, as Escape
  does.
- Tralys.Ui.Docking depends on exactly its own version of Tralys.Ui, and Tralys.Ui on exactly its own version of
  Tralys.Ui.Mvvm, since each calls into the internals of the one it depends on.
- `DockManager.Activate`, and an operation that changes only which tab a group shows or which element is active,
  raise `LayoutChanged`, since a saved layout records both.
- TRL2102 is gone: `ItemsSource.From` follows an `ObservableList` handed to it through a wider element type, such as
  an `ObservableList<Dog>` as an `IReadOnlyList<IAnimal>`, as it follows any other.
- `ItemsSource.FromValues` gives the source `ItemsSource.From` gives for the list, so it refuses one that raises
  `INotifyCollectionChanged` as `From` does.
- TRL3016 rejects a callback state whose size it can't tell: a struct of explicit or automatic layout, or one a
  reference assembly hides behind a placeholder field, apart from `DateTime`, `TimeSpan`, `DateOnly`, `TimeOnly`,
  `Index`, `Range`, `Half` and `Rune`. Pass a class instead.
- Layers in one tier stack in tree order, not the order they opened: a layer written later, or inside another, draws
  and hits above it, and `UiView.Layers` lists them so. A layer whose row's render faulted, and so opened late,
  stacked above the layers of the rows after it. The modal that holds the focus and takes keys is the topmost one the
  same way, so a modal that opens beneath another takes the focus only once the one above it closes.
- Docking: an element a loaded layout named that registers later, with nothing left of the group it was saved in,
  splits that group off where the layout saved it, with its saved orientation and share, instead of joining the tabs of
  the group showing the active element. Elements that all register late build their region's saved splits back
  whatever order they register in.

### Fixed

- A stale callback, posted tick or kept handler acted on whoever reused its object: a scrollbar's hold-repeat stepped
  the next bar.
- A slot over a `Host<TProps>`, anything made over a `NodeHandle`, and a callback or handler with either as one of
  two states threw. Both are ui handles now: what is made over one does nothing once its component or node has
  unmounted.
- A node collapsed on an update kept being drawn.
- A `ScrollArea` allocated the state its wheel handler kept each time it mounted.
- A patch that shrank what drew a layer's edge kept the layer's old bounds.
- The caret, selection, typing and commit of a field followed its focus only through its own focus callback, so a
  fault there left them stale. The view now tells the field directly.
- An auto scrollbar flipped on and off each frame under content whose height follows its width.
- A content-sized grid in a `ListBox` changed by a pixel each frame.
- Text stroke didn't restyle, and changing an editor's kind (password masking) didn't lay it out again.
- A text's content widths could stay from before a change to how it flows.
- A box scrolling across a flex line lost its content size, and a percentage basis didn't turn with a quarter-turned
  node.
- An overlay layer was posted as a tick's state and served whoever rented it next.
- A select's dropdown closed on a press on its own box, which then opened it again.
- A tree's rows kept their content after its `item` or `itemText` changed.
- A table and a tree took any change their rows' selection asked for as a pick; like a list box, they now report only
  a pick that replaces the selection.
- Docking: the active element drifted off its group's shown tab, and an element a saved layout named twice took its
  last place (it now keeps its first).
- TRL3001 and TRL3204 passed a prop or observable property of a nullable struct that isn't `IEquatable<T>`, which
  boxes when compared, and TRL3006 passed a component's field-like event.
- An anchor scrolled under a scroller's bars counted as shown, and a layer a scroller bounds reached under its bars.
- A gamepad button's release went to the row its press went to even once that row was recycled for another item.
- Losing the window's focus lifted held keys but not held gamepad buttons.
- A focused node that left with nothing to take the focus back left the edit commands able to run, and a layer that
  closes as the focus leaves its owner open.
- An arrow in a list during a glide or coast scrolled to the row it moved to, then on with the glide; and a list's
  arrows and typing stopped on a row whose root was hidden or whose render faulted.
- `UiView.IsIdle`, and so `HasWork` and `NeedsFrame`, missed layout left to do inside a layer alone.
- An auto scrollbar over a scroller with no gutter showed for content a rounding error taller than its viewport.
- A `SizeClassChanged` handler that threw kept the handlers after it from hearing of the change.
- `UiDriver`'s fault sweep injected faults into the framework's own views of a list and a filter's trees, where no
  fault in an app's code could land.
- TRL3012 passed a `ui.Model` dep that isn't `IEquatable<T>`, which boxes when compared.
- A canvas `HitTest` that called the view's `HitTest` threw off where the rest of that hit test looked for the layers
  a box holds.
- The inspector listed the rows a virtual list keeps spare, and wrote a selected node's position as `-0`.
- A generated observable property's set skipped `PropertyChanged`, and its dependents', when an observer threw with
  no `OnFault` to take it.
- A generated observable property of a type deriving from `TreeRow` told the readers of `Depth`, and theirs it.
- Docking: a close handler that changed the dock as `Handles` answered had its change undone by the close.
- Docking: with no `OnFault`, a handler or observer that threw stopped the rest of an operation. The events after it
  waited for the next operation, and an observer's throw left the dock half changed.
- Docking: saving or loading a layout, or changing the dock, inside a render made the render follow the dock's element
  list and its floating windows' bounds.
- TRL3023 and TRL3024 held a packable library that can't reach the user-code seam to rules it couldn't meet.
- A callback or slot whose function two threads first ran at once could read as changed on its next render, which
  rendered again what took it: a `MultiSelect` opened on one of two UI threads could leave its first row unfocused.
- `UiDriver.Focus` ran focus handlers with no fault sink, so a throwing one escaped the driver instead of reaching
  `OnFault`.
- A `MultiSelect` whose first row rendered again as its dropdown opened left that row unfocused.
- A `TreeRows` laid out inside a render made the render follow every row's `IsExpanded`.
- A virtual list, a component's host, a focus or action scope, a dock's tab strips, a grouped list's folds and the
  text a picker or field edits kept the storage they grew while they waited in their pools.
- An `Observation.Watch` whose first select or reaction threw with no `onFault` threw, but stayed linked to what it
  read and ran again on every later change.
- `ObservableObject.SetProperty` with dependents raised none of them when a `PropertyChanged` handler threw with no
  `OnFault` to take it.
- An `ObservableListView` with no `OnFault`: a handler or observer that threw as its items changed kept a filter that
  reads the list, or one due a full pass, from checking every row again; and a filter that threw partway through the
  rows left those it had checked shown or hidden with no one told.
- An `ObservableListView` with no `OnFault`: a filter that threw for an added item left a transforming view without
  that item's row and miscounted the rows shown; setting a filter that threw kept it, though the rows still showed what
  the last one chose; and a handler or observer of a transforming view's rows, a handler of the view's own as it was
  disposed, or a row's `Dispose` that threw left the change half done: rows that had left undisposed, the view's
  handlers not told, or a reset with no rows.
- `ListChange.Count` was the new item count for a reset that carried items, where its doc says 0.
- A theme context whose name would be a member the generated `Themes` class already has, such as `default`, `all` or
  `to-string`, generated code that didn't compile, or hid `object`'s member with a warning, instead of reporting
  TRL4001.
- `[DelegateCommand]` on a generic method, or on one taking its parameter by reference, generated code that didn't
  compile instead of reporting an error; it is TRL3106.
- Components in one namespace whose call classes would share a name, such as `Chip<T>` beside `Chip` or `Outer.Chip`
  beside `OuterChip`, generated classes of that name, which didn't compile. Such a class carries its component's arity,
  as `Chip_1Calls`, and where that still shares a name, its nesting too, as `Outer_ChipCalls`; every other keeps its
  name.
- A list asked to scroll to an item that was then replaced before it laid out never scrolled.
- A render that walked a `RowList` or `TreeRows` with `foreach` didn't render again as its rows changed.
- A `TreeRows` whose children, filter or a row's handler threw while it laid them out dropped or doubled rows on every
  later `Refresh`.
- `ItemsSource.From` read an `ObservableList` handed to it through a wider element type but never heard it change.
- An empty `ListBox` kept showing its first `emptyText` and `emptyEmblem` as they changed.
- A `ListBox` of rows with no `rowHeight` reported a shown range of `(0, 0)` as it mounted.
- An open `MultiSelect` kept its rows, its typing and its first focused row as they were when `item`, `itemText` or
  `itemDisabled` changed.
- An open `Menubar` dropdown kept its rows when its header's `items` changed.
- A `DataTable` mounted past its last page showed the last page without reporting it.
- After a `Table`'s column count changed, a header the change left as it was could no longer be resized by its
  gripper or dragged to a new place.
- TRL3016 sized a callback's state from the fields a reference assembly shows, so a `Guid`, `DateTimeOffset`,
  `Int128`, `Complex`, a nullable or record struct over one, or an inline array passed, and the callback threw on
  every render.
- TRL3001, TRL3012 and TRL3204 passed a record struct holding a struct that isn't `IEquatable<T>`, whose generated
  equality boxes it on every compare.
- TRL3016 passed a callback state from another assembly whose `StructLayout` gave it explicit or automatic layout or
  a `Size` past its fields, and the callback threw on every render. It also rejected a struct `Pack` keeps to 8
  bytes, and a generic struct over a type parameter constrained only to `struct`, whose type argument decides it.
- TRL3001, TRL3012 and TRL3204 named a nullable, tuple or record struct as the type to make `IEquatable<T>` when what
  boxed was a struct inside it, which they name now.
- TRL3010 passed a scope handed to a user-defined conversion, such as the resource of `using ((Wrapper)ui.Box())`,
  though the conversion, not the `using`, holds the scope.
- The frame-path rules (TRL2001–2006) skipped a local function marked `[FramePath]`, such as a render function in
  top-level statements, and what it calls; and missed what a `ref`-returning property's getter allocates when the
  frame path wrote through it.
- TRL2005 reported a lambda that reads only a `const` local, TRL3010 a scope a switch expression picks for a `using`,
  and TRL3022 a field holding a `Callback<T>`, `Handler<T>`, `Slot<T>` or `Command<T>` of a node or model type.
- Docking: closing an element already closed closed it again, so its source's `OnClosed` ran twice and `Close`
  returned true.
- Docking: an element a loaded layout placed alone in a region, saved again before it registered, came back as an
  empty floating window in the corner.
- Docking: an `Elements` subscriber that registered or unregistered an element, which the list refuses, left that
  element half registered and the dock's lists out of step.
- A component that read a context key and provided it again read its own value from its second render on, so a depth
  it provided one deeper climbed each render, and a change to the value above it never arrived. A component's reads
  before its `ui.Provide` in a render, and its host handle's, now find the value above it; its reads after it find
  the value it provided.
- A `ui.Format` in a hole of another, or in a later argument of the call a formatted text went to, such as
  `highlight`, wrote its text into the other's too: `ui.Format($"a{ui.Format($"b")}c")` gave `abbc`.
- A component placing its caller's children that faulted before `ui.Children()`, then rendered again on its own,
  showed those children as they were before the fault.
- A faulted component wasn't rendered again when the theme, an input state or another part of its environment, or a
  context provider, that it had read before the fault changed.
- A canvas whose draw threw stopped following what the draw read after the throw, so it stayed blank once the cause
  cleared.
- An `Editable` whose owner held `editing` true stopped committing after its first Enter: its edit reset on every
  render, and Enter and Escape did nothing. It now goes on editing from its value, with the focus in its input.
- An `Editable` disabled mid-edit hid its input without ending the edit, so it never reported
  `OnEditingChange(false)` and took the focus again once enabled. It now ends, dropping the edit.
- A `SuggestionInput` row drawn by its `Item` slot kept showing the value of the answer before when a new answer
  changed only the row's `Value`, while Enter and a click took the new one.
- Typing past a `RemoteSuggestions` answer put a group's header on the next group's first row once none of the
  headed group's rows matched.
- A `RemoteSuggestions` fetch that failed for rows shown in no view was never observed. Its fault now goes where an
  async void's does, unless the text changed or the rows were dismissed since it was asked.
- A `ColorPicker.Select` disabled while open opened again by itself once enabled.
- A `Combobox` shut while filtering, by being disabled or through a controlled `Open`, kept showing the typed text.
- A `CollectionPicker` closed through a controlled `Open` showed its old search when it opened again.
- A translucent `ColorPicker` swatch was never ringed, even when it was the colour.
- A `SliderField` whose step doesn't divide its range reported a value past `Max` at the end of a drag, and one with a
  fractional step reported float noise such as `0.30000000000000004` for 0.3.
- A finger on a `Slider`'s track while another dragged its thumb started a second drag: `OnDragStart` and `OnDragEnd`
  ran twice, the value jumped, and a `SliderField` with `CommitOnRelease` committed mid-drag.
- An unkeyed tab given another `Value` showed no tab selected until its `Tabs` rendered again.
- A `Scrollbar` whose track changed length placed its thumb and paging areas from the old length for a frame, past the
  track's end.
- An overflowing `Marquee` allocated each time its width changed.
- An async `Command` whose handler threw, before or after an await, ended the process instead of reaching
  `UiContext.OnFault`, and code after an await in its handler resumed on the thread pool, where an observed
  `ObservableList` refuses changes.
- A tooltip around content its hover doesn't render again, such as plain text, never showed in a host that runs frames
  only while `NeedsFrame` is true: a post timed during input set no wake.
- A toaster or toast whose duration is longer than a `TimeSpan` holds faulted as it showed; it now never reports.
- A tooltip's `Delay` of +∞ passed its check and faulted every hover; like a toast's duration, a delay is finite.
- `UiDriver.Settle` under a hold-repeating control returned after about ten seconds of repeats as if settled. Once it
  has moved the clock on to a timed post, one still waiting as its frames run out leaves the view busy.
- `UiDriver.Settle` threw that the view was still busy when a lone timed post came due in its last two frames.
- A test that `UiDriver.Run` ran and that failed reported the failure of the fault sweep after it in place of its own.
- A test that failed inside `using var driver = UiDriver.Render(...)` reported only the fault sweep's failure when
  `Dispose`'s sweep failed too. The sweep's exception now carries the last exception the test's code threw.
- A virtual list row put aside or reused for another item while hovered, captured, focused or under a drag told no
  one, or its new item, that the pointer, focus or drag had left. The item it showed hears `onHoverChange(false)`,
  `onPointerCancel`, `onFocusChange` and `onDragLeave` again.
- A `NodeHandle` taken of a node in a row a virtual list kept spare followed the row into the next item it showed.
- The inspector kept listing a row a virtual list put aside until something else changed the tree, and missed a row
  it reused for another item, so picking a node in that row revealed nothing.
- The inspector's Open built a broken link for a source path holding a character past the Basic Multilingual Plane,
  such as an emoji.
- `DrawCommandStream.Of` and `UiDriver.Draw` between frames counted what they traced as painted, so the next frame
  kept the old text or caret of a node that had changed.
- A rounded scroll box keeping a gutter rounded its clip at the gutter's edge, cutting the corners off the content
  beside the gutter and keeping presses there from reaching it. Its clip, drawn and hit alike, rounds at the box's
  own corners and is square at the gutter.
- A box that let go of its own scroll position while another took one up in the same update could make the other's
  `onScrollChange` fire twice, the second time with no change.
- A box that stopped scrolling in the same render as an earlier box took its scroll handle kept its content shifted
  by the old offset.
- An open `Select` with no `item` slot kept its rows' text when `itemText` changed.
- An open `CollectionPicker` kept its rows, tiles and selected item as they were when `itemText`, `item`, `card`,
  `itemWidth`, `itemHeight` or `value` changed.
- `ItemsSource.FromValues` read an `ObservableList` but never heard it change.
- A `RemoteSuggestions` whose `write` threw as an answer landed on the view's thread lost the fault. It now goes to
  `UiContext.OnFault`, as a fetch's failure does.
- `RemoteSuggestions` sent answers for rows that had stopped showing in any view to the context that last showed
  them, instead of taking them where the fetch finished. A context closed while typing paused left the source never
  asking again, in any view.
- A `Scrollbar` whose track shrank below the extra-small control height kept the thumb at that height for a frame,
  overflowing the track.
- A `RepeatButton`'s `Delay` or `Interval` of +∞ passed its check and faulted every press, and one longer than a
  `TimeSpan` holds faulted too; like a tooltip's delay, both are finite, and one too long never comes round.
- Docking: elements a loaded layout named that registered later landed in another tab order, or with their group
  showing another tab, when the layout was saved and loaded again before they registered, or when they registered in
  another order.
- In a Debug build, the error box over a faulted component kept the colour of the theme it was first drawn in when
  the theme changed while it was faulted.
- Closing a modal layer with another opened beneath it gave the focus back to what the upper one had taken it from,
  then moved it into the lower one, so that node heard the focus arrive and leave. The focus now goes straight into
  the lower one, which gives it back there as it closes.
- An editable text in a virtual list row put aside as its item went away dropped an edit it hadn't committed; it now
  commits it to that item, as one leaving the view does.
- An editable text in a virtual list row reused for another item reported a commit to the new item and kept the old
  item's undo steps, so an undo wrote the old item's text into the new one's.

## [0.2.0] - 2026-11-24

### Removed

- `TralysStripCallerPaths` and the caller-path tool the Tralys.Ui package carried under `tools/`. A build that sets the
  property now keeps its source paths: strip them with a build step of your own, which may replace each distinct path
  with a distinct token.

## [0.1.0] - 2026-11-23

### Added

- `new FontCollection()`, a collection on FreeType that disposes its FreeType library with itself.
- `Story.Description`, `Story.SourcePath` and `Story.SourceLine`: each story's doc summary and where it is declared.

### Changed

- FreeType arrives from FreeType.Net: the same FreeType 2.13.2, loaded as `freetype_net`, whose Windows DLL needs no
  Visual C++ redistributable.
- The library keeps the compiler's null checks on, and its public API says what can be null:
  `Ui.State<T>` requires its initial value, `Ui.RefState<T>` returns `State<T?>`, `ContextKey<T>` requires its
  fallback, `TableRow<TItem>` requires its item, and `Pen.IsDashed` carries `[MemberNotNullWhen]`.
- TRL3001 rejects a non-nullable reference or type-parameter prop that is not `required`, since a call that omits it
  leaves it null. Mark such a prop `required` or declare it nullable.

### Fixed

- Autofocus, hover over what mounts under the pointer and a modal's first focus stop land in the update that mounts
  them, so the first frame shows them.
- An animated value that changes in the update it mounted in snaps rather than animating from a value never drawn.
- An `Editable` draws its focus outline only while its focus shows.
- Filled accent text takes the palette's colour, so light-theme Primary buttons read; it was pinned to black.

### Removed

- The `Tralys.Ui.FreeType` package. `Tralys.Ui.Engine` carries the FreeType backend, so an app drops the package and
  replaces `new FontCollection(new FreeTypeBackend())` with `new FontCollection()`.

## [0.1.0-preview.2] - 2026-11-19

### Added

- `forceStatesOn` on `Box` and `Grid`: `forceStates` then holds only on components of that type and what they
  contain, from their first render.
- `HorizontalScrollbar` on `ListBox`, `Table` and `Tree`: a bar along the bottom edge while the content scrolls
  sideways.
- Check lists and menus show a scrollbar beside rows that scroll past their maximum height.

### Changed

- `Box` and `Grid` take the new `forceStatesOn` parameter, which changes their signatures.
- Colour animations blend premultiplied, and gradients interpolate premultiplied, so a transparent end adds no tint
  of its colour channels.
- In debug builds, a component that renders a node into the box holding its caller's children throws, where the
  caller's next render used to remove the node silently.

### Fixed

- A focused `ListBox.Row` kept its focus ring only until the component rendering it rendered again.

## [0.1.0-preview.1] - 2026-11-19

Initial release.
