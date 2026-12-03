# Tests

## Layout

| Project | What it is |
|---|---|
| `Broadside.Tests` | Tests for the core package (COS layer, document model, filters, security, content, text, layout, forms, signatures). |
| `Broadside.Rendering.Tests` | Tests for the managed rasterizer, color engine and PNG encoder. Rendering snapshots live here. |
| `Broadside.Rendering.Skia.Tests` | Tests for the SkiaSharp backend against the same display lists. |
| `Broadside.Rendering.CoreGraphics.Tests` | Tests for the CoreGraphics backend: its renders of corpus pages against the golden images, and replay allocation. A macOS app (`net10.0-macos`) under the same platform gate as the package; see "The CoreGraphics backend" below. |
| `Broadside.Rendering.Android.Device` | An Android app (built only with the android workload) whose instrumentation renders corpus pages through the Android backend on a device or emulator and measures replay allocations there. Not a test project. |
| `Broadside.Rendering.Android.Tests` | Host tests for the Android backend: install the device app over adb, run it, and compare its renders with the golden images. Skip without adb, a device or the built APK (`BROADSIDE_ANDROID_REQUIRED=1` fails instead); not in `Broadside.Core.slnf`; run by `.github/workflows/android.yml`. |
| `Broadside.Rendering.Direct2D.Tests` | Tests for the Direct2D backend: renders on a WARP device compared with the golden images, and replay allocation tests. Windows only: outside `Broadside.Core.slnf`, run by the Windows leg of CI. |
| `Broadside.Rendering.AotSmoke` | A console host published with Native AOT that renders the rendering corpus files and compares them with the rasterizer's snapshots, then extracts text and saves. Not a test project; see "The AOT smoke host" below. |
| `Broadside.Fonts.Standard14.Tests` | Tests for the standard 14 font metrics and programs. |
| `Broadside.Fonts.Cmaps.Tests` | Tests for the predefined CMaps. |
| `Broadside.TestSupport` | A plain library shared by the test projects: the `Corpus` helper and the Verify configuration. Not a test project. |
| `Broadside.GoldenImages` | A plain library for rendering test projects: the golden-image harness (perceptual comparison, the reviewed threshold table, access to `Golden/`). Sees public API only. See "Golden images" below. |
| `Golden/` | The golden images: every page of every corpus file rendered by the software rasterizer at 72 DPI. |
| `Broadside.Fuzz` | The SharpFuzz harness. A console application, not a test project; see its [README](Broadside.Fuzz/README.md). |
| `Corpus/` | Hand-written minimal PDFs, one feature each; see its [README](Corpus/README.md). |

One test project per core package, named `<Package>.Tests`; `src/Directory.Build.props` grants each one `InternalsVisibleTo` on its package (and grants it to `Broadside.Benchmarks` and `Broadside.Fuzz`). Unit tests sit next to the feature they cover, in the same namespace as the code plus `.Tests`. The platform backends' tests run on their own platforms: the Android backend's on the host against a device (see the two `Broadside.Rendering.Android.*` rows above and the `adding-a-rendering-backend` skill); the CoreGraphics backend's are a macOS app (see "The CoreGraphics backend" below); `Broadside.Rendering.Direct2D.Tests` builds everywhere (the Windows targeting pack is a NuGet package) but runs only on Windows: `dotnet test --project tests/Broadside.Rendering.Direct2D.Tests`.

Every test project is xUnit v3 on the Microsoft Testing Platform runner (`tests/Directory.Build.props` sets `OutputType=Exe`, the runner, and a global `using Xunit`), with `AnalysisLevel=latest-all` and warnings as errors like the rest of the repository; the folder props relax the few rules that only matter for shipping code.

## Running

```sh
dotnet test Broadside.Core.slnf                        # every test project, no workloads needed
dotnet test tests/Broadside.Tests                      # one project
dotnet test tests/Broadside.Tests -- --filter-method '*.Package_assembly_loads'   # one method (fully qualified, '*' at either end)
dotnet test Broadside.Core.slnf -- --help              # the runner's own options
```

`Broadside.Core.slnf` lists the core packages and their test projects; the benchmark and fuzz projects are in `Broadside.slnx` only, so `dotnet test` on the filter never tries to run them.

## The corpus helper

`Broadside.TestSupport.Corpus` finds `tests/Corpus/` at run time by walking up from the test assembly to the directory that holds `Broadside.slnx`, so tests work from any output path and any working directory as long as they run from a checkout.

```csharp
using Broadside.TestSupport;

byte[] bytes = Corpus.Bytes("empty-page.pdf");
using FileStream stream = Corpus.Open("xref-stream.pdf");
string path = Corpus.Path("outline.pdf");

[Theory]
[MemberData(nameof(Corpus.WellFormedFiles), MemberType = typeof(Corpus))]
public void Opens(string fileName) { ... }
```

`Corpus.WellFormedFiles`, `Corpus.MalformedFiles` and `Corpus.AllFiles` are `TheoryData<string>` over the well-formed and broken tables in the corpus README (`Corpus.PasswordProtectedFiles` is `TheoryData<string, string>` of file name and user password over its password-protected table; `Corpus.CustomHandlerFileNames` lists the files of its custom-security-handler table, which open only through `CustomHandlerCorpus.Options` and are not in `AllFileNames`); `WellFormedFileNames`, `MalformedFileNames` and `AllFileNames` are the same lists as `IReadOnlyList<string>`. The lists are hard-coded and `CorpusSmokeTests.File_lists_match_the_corpus_directory` fails if they drift from the directory, so adding a corpus file means adding it to `Corpus.cs` and to the README table.

## The real-world corpus gate

The real-world corpora in `corpus/` (gitignored, fetched by `tools/CorpusFetcher`) are reached through `RealWorldCorpus` in `Broadside.TestSupport`. It finds `corpus/` in this checkout or the nearest enclosing one (so a worktree under `.claude/worktrees/` reuses the main checkout's corpora), or the directory named by `BROADSIDE_CORPUS_DIR`. CI does not fetch the corpora; every corpus test then skips.

```sh
dotnet run --project tools/CorpusFetcher -- --only pdfjs,pdfbox,qpdf,pdfium-tests,verapdf-corpus,pdf20examples
dotnet test tests/Broadside.Tests -- --filter-trait "Category=Corpus"
```

- `RealWorldCorpusTests` (issue #47): one theory row per PDF of pdf.js, PDFBox, qpdf, PDFium and the PDF 2.0 examples, opened leniently and walked completely (`DocumentWalker`: pages, every object, every stream decoded) within 30 s. Password, certificate and unsupported-encryption outcomes are counted, not failures; a file lenient mode gives up on must be listed, with the reason qpdf and poppler fail too, in `RealWorldCorpusTests.Unreadable`. The per-corpus counts and diagnostic histograms are a Verify snapshot, so a change in what the reader reports shows as a diff.
- `VeraPdfAgreementTests`: strict mode against the pass/fail verdict in each veraPDF corpus file name, on the syntactic "6.1 File structure" tests of PDF/A-1b, PDF/A-2b and PDF/A-4. Every disagreement is triaged per rule in `VeraPdfAgreementTests.Triage` and listed in the snapshot.
- `DocumentWalker` is meant to be shared with the open-and-walk fuzz target and benchmark: link it as source, as `CorpusLocator` is.

## Snapshots (Verify)

Rendering output, extracted text, serialized object graphs and the like are checked with [Verify](https://github.com/VerifyTests/Verify). `Broadside.TestSupport.VerifyConfiguration` runs as a module initializer in every test project and puts snapshots in a `Snapshots/` folder next to the test source file, named `<TestClass>.<TestMethod>.verified.<ext>`.

- `*.verified.*` is the accepted snapshot. It is committed.
- `*.received.*` is what the test produced this run. It is gitignored. A test fails when the two differ, or when there is no verified file yet.

To accept a change, replace the verified file with the received one and commit it:

```sh
mv tests/Broadside.Tests/Snapshots/Foo.Bar.received.txt tests/Broadside.Tests/Snapshots/Foo.Bar.verified.txt
```

or install the [Verify CLI](https://github.com/VerifyTests/Verify.Terminal) (`dotnet tool install --global verify.tool`) and run `dotnet verify review` to step through pending snapshots, or let a diff tool handle it: Verify launches one automatically when it finds it installed and `DiffEngine_Disabled` is not set. CI sets `DiffEngine_Disabled=true` (Verify also detects the `CI` variable). Review every snapshot change in the PR as carefully as the code: an accepted wrong snapshot is a wrong test.

Verify 33 and later require the consumer to state its license terms at build time; `tests/Directory.Build.props` claims the open-source exemption with a twelve-month expiry that has to be bumped before it lapses. The comment there says what to do.

Rendering snapshots in `Broadside.Rendering.Tests` are PNG files (`Bitmap.SavePng`) compared by their decoded pixels, not their bytes (`PngSnapshots` registers the comparer), so a different zlib build never fails a test whose image is the same. Decoding uses StbImageSharp, a managed decoder independent of the encoder. Open the `.received.png` and look at it before accepting it.

## Golden images

Every page of every hand-written corpus file is rendered by the software rasterizer at 72 DPI and kept as a reviewed PNG in `tests/Golden/<file>.page<N>.verified.png` (issue #120). `Broadside.Rendering.Tests.Golden.GoldenImageTests` produces them through the normal Verify flow, so adding a corpus file (or changing what the rasterizer draws) fails once per affected page and leaves a `.received.png` to look at and accept. To re-baseline after a deliberate rendering change, run the rendering tests once with `BROADSIDE_ACCEPT_GOLDEN=1`, then review every changed image before committing.

The comparison (`tests/Broadside.GoldenImages`, `GoldenComparison`) is perceptual, not byte-exact: each pixel's difference is a YIQ distance scaled so white against black is 1. Pixels on an edge of the golden image may differ up to an edge tolerance (anti-aliasing), pixels in flat areas only up to a much tighter one (a wrong colour is a bug), and a page matches when at most a given number of pixels exceed their tolerance. The default, `GoldenThreshold.Default` (edges 0.3, flat 0.05, no pixel over), tolerates another renderer's anti-aliasing at every edge yet fails a glyph moved by one pixel; `GoldenComparisonTests` proves both on synthetic glyphs. The software rasterizer is held to its own images more tightly (0.01). Any looser threshold for a page is a row with a reason in `GoldenThresholds.Rules`, the one reviewed table.

A failing comparison writes a `.diff.png` beside the received image: red pixels are beyond tolerance, amber ones within it, the rest is the golden image faded. Both are gitignored, and CI uploads them as the `golden-images-<os>` artifact when a run fails.

Backend test projects reference `Broadside.GoldenImages` and call `GoldenCorpus.AssertMatchesReference("<backend>", fileName, page, GoldenImage.FromPixels(...))` with their own render; see `Broadside.Rendering.Skia.Tests.GoldenHarnessTests` and the `adding-a-rendering-backend` skill. They need no rasterizer internals. A test that fails a comparison on purpose (a test of the harness itself) passes its own temporary directory as the last argument of `AssertMatchesReference`, never writing a fixed name into `Golden/`, so test runs sharing a checkout do not race (#293).

## The AOT smoke host

`tests/Broadside.Rendering.AotSmoke` proves that rendering, text extraction and saving run trimmed and natively compiled with no native dependency besides the runtime (issues #95 and #272). The Blazor browser tests run the same steps in both WebAssembly builds and compare them with the desktop runtime (`PlatformParityTests`). It is a console program, not a test project, so `dotnet test` skips it; the `aot-smoke` CI job publishes and runs it on all three operating systems:

```sh
dotnet publish tests/Broadside.Rendering.AotSmoke -c Release --use-current-runtime -o artifacts/aot-smoke
artifacts/aot-smoke/Broadside.Rendering.AotSmoke --require-aot     # exit 0 when every check passes
```

Trim and AOT analysis warnings fail the publish. Native AOT needs the platform linker (clang, Xcode or the MSVC tools); on a Mac whose Command Line Tools SDK is newer than its linker, point the build at an Xcode with `DEVELOPER_DIR` and `SDKROOT`. `dotnet run --project tests/Broadside.Rendering.AotSmoke` runs the same checks under the JIT.

## The CoreGraphics backend

`Broadside.Rendering.CoreGraphics.Tests` targets `net10.0-macos`, so it builds as an app bundle and runs on macOS only; it is in `Broadside.slnx`, not in `Broadside.Core.slnf`, and the macOS CI leg runs it after the solution build. It needs the `macos` workload, and on a machine with several .NET installs the SDK that has it (on the owner's Mac, `/usr/local/share/dotnet/dotnet`). Two things differ from the other test projects: xUnit's check for a .NET app host is replaced (a macOS app's host is the native launcher inside its bundle), and `Program.cs` replaces xUnit's generated entry point, because the macOS framework delivers some completions on the main run loop, which xUnit's entry point would block forever.

```sh
dotnet test tests/Broadside.Rendering.CoreGraphics.Tests
```

The package itself also builds for iOS and Mac Catalyst; nothing runs on a simulator.

## Benchmarks

`bench/Broadside.Benchmarks` is a BenchmarkDotNet console application. Every hot path gets a benchmark class with `[MemoryDiagnoser]` (CLAUDE.md, "Code conventions"); `CorpusBenchmarks` is the placeholder that proves the harness runs.

```sh
dotnet run -c Release --project bench/Broadside.Benchmarks -- --filter '*'              # full run, Job.Default
dotnet run -c Release --project bench/Broadside.Benchmarks -- --filter '*' --job short  # quick local signal (3 iterations)
dotnet run -c Release --project bench/Broadside.Benchmarks -- --filter '*' --job dry    # CI smoke: one in-process iteration, no measurement
dotnet run -c Release --project bench/Broadside.Benchmarks -- --list flat               # the benchmark names
```

`bench/Broadside.Rendering.CoreGraphics.Benchmarks` holds the CoreGraphics backend's benchmarks. It is a macOS app (it cannot live in the `net10.0` project) and runs every job in process; it takes the same `--filter` and `--job` options:

```sh
dotnet run -c Release --project bench/Broadside.Rendering.CoreGraphics.Benchmarks -- --filter '*' --job short
```

`bench/Broadside.Rendering.Direct2D.Benchmarks` holds the Direct2D backend's benchmarks in a project of its own, because it targets Windows; it links `BenchmarkConfig` and takes the same options (`dotnet run -c Release --project bench/Broadside.Rendering.Direct2D.Benchmarks -- --filter '*'`), and CI dry-runs it on Windows.

`--job short` and `--job dry` are handled by `BenchmarkConfig`; any other BenchmarkDotNet option, including other `--job` values, passes through. Results land in `BenchmarkDotNet.Artifacts/` (gitignored).

Every pull request that touches library, benchmark or corpus code also runs the benchmark regression gate (`.github/workflows/bench-gate.yml`): each case's allocations must equal `bench/baselines/gate/allocations.json`, and, on pull requests that touch a hot path or carry the `perf` label, pull requests into `main` and nightly, its time must not be measurably slower than the base commit's on the same runner. What it checks, when it compares times, its thresholds and how to update the baseline are in [`bench/baselines/gate/README.md`](../bench/baselines/gate/README.md).

## Fuzzing

`tests/Broadside.Fuzz` holds one SharpFuzz target per parser and codec. Without any fuzzer installed, `--smoke <target> [seconds]` runs the target over the corpus and random mutations of it; CI runs that for 60 s per target. Real fuzzing with libFuzzer or AFL is described in [Broadside.Fuzz/README.md](Broadside.Fuzz/README.md).

```sh
dotnet run -c Release --project tests/Broadside.Fuzz -- --smoke object-parser 10
```
