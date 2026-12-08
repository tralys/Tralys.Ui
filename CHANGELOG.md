# Changelog

All notable changes to this project are documented here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `Tralys.Ui.Testing`: `UiDriver.Hover(Vector2)` moves the mouse to a point, `UiDriver.GamepadDown` and `GamepadUp`
  hold a pad button as `KeyDown` and `KeyUp` hold a key, and `HeldPointer.Taken` tells whether the UI took the press.

### Changed

- Forcing `InputStates.Focused`, through `forceStates` or `UiView.ForceStates`, holds the focus a press gives, with no
  focus ring; forcing `InputStates.FocusVisible` holds the focus a key gives, ring and all. Forcing `Focused` used to
  show the ring too. The inspector's Focused hold forces `FocusVisible`.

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
