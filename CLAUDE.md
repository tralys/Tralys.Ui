# Tralys.Ui

What Tralys.Ui is and what each package does: `README.md`. It is also every package's nuget.org page, so it stays
consumer-facing, and relative links break there. This file covers working in the repo.

## Build and test

- `dotnet build Tralys.Ui.slnx`. Warnings are errors. `Tralys.Ui.Bgfx` compiles its D3D11 shaders through `wine` on Linux;
  `-p:TralysD3D11Shaders=false` skips them for a build that never packs or draws with D3D11.
- Test projects are TUnit executables: `dotnet run --project tests/<Project>`, never `dotnet test`.
  Narrow with `-- --treenode-filter '/*/*/<Class>/<Test>'`.
- The full suite is the `Test` step in `.github/workflows/ci.yml`, which runs every test project at once, and its
  `sweep` job; a new test project joins `Tralys.Ui.slnx`.
- CI runs the analyzers in its `analyze` job alone, and its other jobs build with `-p:RunAnalyzers=false`: the trim
  analyzer takes most of their time. `Tralys.Ui.PackageSmoke` keeps them on, to run the packed ones.
- `rerun.yml` re-runs a `ci` run up to three times while all that failed is jobs that never got a runner, as macOS ones
  often don't; a test failure is never re-run.
- A sweep of every story, as `StorySweepAllocationTests` and `PayloadWriteSweepTests` run, is
  `[Category(Shard.Category)]` and takes its stories from `Shard.Stories()`: the `sweep` job
  splits those across runners by `TRALYS_SHARD=<i>/<n>`, and the `Test` step leaves them out with
  `--treenode-filter '/**[Category!=Sweep]'`. Unset, `TRALYS_SHARD` runs every story.
- `Tralys.Ui.Engine.Tests` pins the engine with nothing above it; `Tralys.Ui.Generators.Tests` pins the generators and
  analyzers, `Tralys.Ui.Mvvm`'s and the theme compiler's included.
- `Tralys.Ui.Bgfx.Tests` runs on the OS's renderer: Vulkan on Linux (a GPU driver or lavapipe), D3D11 on Windows, Metal
  on macOS. CI runs the suite and `Tralys.Ui.AotSmoke` on all three, the `sweep` job on Windows and macOS only
  nightly, on release and by hand; the other steps run on Linux only.
- `Tralys.Ui.AotSmoke` fails on any trim or AOT warning, then on any allocating frame; publishing needs clang:
  `dotnet publish tests/Tralys.Ui.AotSmoke -c Release && tests/Tralys.Ui.AotSmoke/bin/Release/net11.0/linux-x64/publish/Tralys.Ui.AotSmoke`
- `Tralys.Ui.PackageSmoke` restores the `Tralys.Ui` IDs only from `artifacts/packages`, so pack first:
  `dotnet pack Tralys.Ui.slnx -c Release -o artifacts/packages`, then
  `dotnet run --project tests/Tralys.Ui.PackageSmoke -c Release -p:TralysUiVersion=<packed version>`.
- The GPU vertex contract (`UiVertex`, `UiPrimitive`, `UiPaint`, `DrawBatch`, `DrawLayer`, `VertexRange` and the
  `DrawList` members exposing them) is `[Experimental("TRL5001")]`; `Tralys.Ui.Engine`, `Tralys.Ui.Bgfx`, `Tralys.Ui.Testing`,
  `samples/Tralys.Ui.Demo` and every project under `tests/` opt in with `NoWarn`.

## Zero allocation per frame

- Code that runs every frame carries `[FramePath]`, on the member or its type. It and `[ColdPath]` are Tralys.Analyzers'
  (namespace `Tralys.Analyzers`, generated into every assembly), whose TRA0008–TRA0013 reject LINQ, iterators, `params`
  arrays, string concatenation, capturing lambdas and boxing, except in what a `throw` builds, which only a failure
  runs. Restructure: those rules can't be suppressed. That package decides what a frame path reaches, and
  `FramePaths` in the analyzers here must give the same answers.
- These analyzers add what is the UI's own: TRL3002 makes a callback, handler, slot or draw lambda a frame path builds
  `static`, and TRL3005 marks every method taking a `Ui`. A component's `Render` is marked. A change on the frame path
  also gets a case in a `*AllocationTests.cs` that asserts `AllocationGate.WorstFrameBytes(...)` is 0.
- A consumer may leave Tralys.Analyzers out, as `Tralys.Ui.PackageSmoke` does: a generator writes the mark only where
  `FramePathMark.Declared` finds it in the compilation, and a rule that reads the mark stays silent where it doesn't.
- `StorySweepAllocationTests` in `tests/Tralys.Ui.Demo.Tests` runs every story under every `Input`, so a component is
  swept once it has a story, and a new kind of input is a new `Input`. Nothing is exempt: a story that allocates is
  fixed. Its walk mounts every story twice on one stage, and the second must rent nothing a shared pool lacks: every
  shared pool reports its misses to `PoolMisses`, which records each with its stack while a test traces, and storage
  a pooled object grows comes from `SharedArrays` and goes back when the object is released.
- `tests/Tralys.Ui.Bench` runs the scale workloads and prints each workload's median: `dotnet run --project
  tests/Tralys.Ui.Bench -c Release`; `--profile <workload>` runs one for ten seconds under a profiler.
- Time a frame where everything changes with `dotnet run --project samples/Tralys.Ui.Demo -c Release -- --workload
  --bench --headless --renderer vulkan --frames 600`: per-phase times, draw calls and the worst frame's bytes;
  `DemoHostAllocationTests` holds its worst frame to 0 B.

## Tests

- Interaction goes through `UiDriver` (`Click`, `Drag`, `Type`, `Press`, `Settle`, ...), never by raising events
  or setting state the input would have set.
- `UiDriver` and `StoryStage` run `UiChecks` every frame, and a driver's `Dispose` sweeps injected faults; a failure
  there is a framework defect, never a test to loosen.

## Components

- A component is `src/Tralys.Ui/Components/<Name>.cs`, with parts a family shares in a `*Parts.cs` beside it; the
  generators give each its `ui.<Name>(...)` call.
- Its stories are `[Stories<T>("<Category>")]` classes in
  `samples/Tralys.Ui.Demo.Gallery/Stories/<Category>/<Name>Stories.cs`; a generator registers them.
- Check a story by eye: `dotnet run --project samples/Tralys.Ui.Demo -c Release -- --story Switch.States --headless
  --frames 30 --screenshot <dir>/shot`, then `magick <dir>/shot.tga <dir>/shot.png` and read the PNG. It takes
  `--theme light` and `--density touch`; `--devtools` opens the inspector beside the story, and F12 opens and shuts it.
- `dotnet run --project samples/Tralys.Ui.Demo -c Release` opens the gallery in a window; `--gallery --story
  Switch.States` opens it at a story, `--states` holds it in each state, and `--panel` shows the view in a texture.
  `--mcp <port>` serves the gallery, the inspector and the dock windows over `Tralys.Ui.Mcp`, its input injected into
  the window's queue so F12 and the shortcuts see it.
- `tests/Tralys.Ui.Demo.Tests/Goldens` holds every story's layout in both densities and its draw commands in Dark, Light
  and each held state that changes them, all made without a GPU, plus PNGs of the stories `PixelGoldenTests.Rendered`
  names, which lavapipe (`vulkan-swrast` on Arch), WARP on Windows and the Apple GPU all draw within tolerance. Held
  states are forced, not driven through `UiDriver`. After an intended change, rebaseline with `TRALYS_UPDATE_GOLDENS=1
  dotnet run --project tests/Tralys.Ui.Demo.Tests -c Release` and review the goldens' diff; a failing run writes what it
  got under `artifacts/goldens`, which CI uploads.
- `--capture-stories <dir>` writes every story's layout as JSON with no GPU. `--pixels --headless --renderer vulkan`
  draws too, and writes each layout's frame beside it as a top-down 24-bit TGA; `--gpu nvidia` or `--gpu amd` picks
  the GPU.
- Compare two captures with `dotnet run --project src/Tralys.Ui.Compare -- compare --out <dir> --set stories <before>
  <after>` and open `<dir>/index.html`. `noise --scope repeat` over five captures on one GPU, then `--scope driver`
  over one each on NVIDIA and RADV, with `--write src/Tralys.Ui.Compare/noise.json`, re-measures the noise it
  discounts. `calibrate <dir>` injects one known difference of each kind into a capture and fails on one it misses.
- The comparer is not a gate: it ranks differences between two runs on real GPUs, where some noise is expected, while
  `PixelGoldenTests` hold software rasterizers to fixed images. CI only checks that the packed tool runs.

## Web gallery

- `samples/Tralys.Ui.Gallery.Web` runs the demo's gallery in a browser on WebGPU: the shell, models and asset images live
  in `samples/Tralys.Ui.Demo.Gallery` beside the stories, so both hosts show the same gallery. It stays out of
  `Tralys.Ui.slnx` and `ci.yml`, so nothing else waits on emscripten; `pages.yml` publishes it on a `v*` tag or by hand,
  and builds it weekly.
- It runs on CoreCLR (`UseMonoRuntime=false`), with crossgen2 compiling it to wasm ahead of time
  (`PublishReadyToRun`), on the .NET 12 daily SDK its `global.json` pins and finds in the repo's `.dotnet`, where
  its `install-sdk.sh` installs it with the `wasm-tools` workload from that SDK's feed; the libraries stay `net11.0`.
  From its folder: `dotnet publish -c Release --artifacts-path ../../artifacts/web`. The site lands in
  `artifacts/gallery/wwwroot`.
- Run it from a static server, then open `?story=Button.Variants`. Headless Chrome finds a WebGPU adapter only with
  `--enable-unsafe-webgpu --enable-features=Vulkan --use-angle=vulkan`, and a page's screenshot comes back blank, so
  read the canvas: `canvas.toDataURL()` inside a `requestAnimationFrame`.

## Dependencies and release

- Package versions live only in `Directory.Packages.props`; packable projects share `VersionPrefix` in
  `Directory.Build.props`: the version in progress, which a CI build given no version packs with a `ci` suffix.
- Each packable project lists its public API in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt`; a public
  change that isn't in them fails the build (RS0016/RS0017), and its code fix writes the line. A shipped member that
  goes keeps its line in `PublicAPI.Shipped.txt`, and `PublicAPI.Unshipped.txt` repeats it after `*REMOVED*`.
- Release: give `CHANGELOG.md` a section for the version, move every `PublicAPI.Unshipped.txt` entry into
  `PublicAPI.Shipped.txt` (a `*REMOVED*` entry deletes the line it names) and each `AnalyzerReleases.Unshipped.md`'s
  rows into its `AnalyzerReleases.Shipped.md` under `## Release <version>`, then push `v<version>` from `master` and
  move `VersionPrefix` on to the next version. A prerelease leaves the rows unshipped, and a release that changed no
  rule adds no section: RS2007 rejects a prerelease version and an empty section. `release.yml` tests, packs,
  publishes to nuget.org and cuts the GitHub Release from the `CHANGELOG.md` section; a `-` in the tag makes a
  prerelease.
