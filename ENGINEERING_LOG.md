# Jaxe-Tuning v0.1 engineering log

## AMD branch port

The six tuning commits were ported onto upstream AMD commit `3592b6a07c2c2a13ec714b74f5cf76fb851e1174`. The AMD branch includes the full WPF launcher from the original tuning branch alongside AMD’s existing Windows Forms launcher. The AMD texture test keeps its upstream resource lifetime guard. Windows CI also runs on pushes to `amd`. The original audit and its build results below describe the initial tuning branch. AMD adds `warm --import FOLDER` and omits the original installer and development launch scripts.

GitHub Actions run 47007038848 identified three outdated switch entries, AMD compiler and Clippy warnings, and a release-build requirement to select a D3D12 runtime. The Windows 11 artifact now explicitly opts into the system D3D12 runtime. The documented-switch test and strict lint gates remain enabled.

Run 47009239044 published the Windows x64 artifact and passed native Clippy. The default suite exposed a descriptor test that relied on a global counter while other tests ran in parallel. It now asserts the encoding and shape of its own records. The diagnostics job timed out in the pooled-texture bookkeeping test. Texture creation now releases the allocation pool lock after reserving a piece and snapshots diagnostic metadata before entering bookkeeping.

Run 47094163673 passed the Windows build, Clippy and default tests. Its remaining diagnostics assertion inspected raw dirty spans before the production submission path sorted and merged them. The test helper now uses the same coalescing routine as submission, so the test still checks exact byte coverage without depending on how workers record the spans.

## Baseline and scope

- Fork baseline `a60ac13880928c61c1cc3013b07ae1781039bbc1` from `eikkapine/jaxe`. Target is Windows 11 x64, Ryzen 7 5700X3D, Radeon RX 6800 16 GB (RDNA2), DDR4 and a 2560×1440 display. System RAM capacity, driver version and the title build installed on the target are unverified.
- Cargo workspace and lockfile contain the Rust front end, executable loader, Windows API compatibility, GPU translation, shader compiler, title tools and synthetic tests. Rust is pinned to 1.98.1 with the Windows MSVC target. The existing Windows workflow checks Clippy, default tests and serial diagnostics tests. Optional D3D12 Agility runtime provisioning is a separate `cargo xtask agility` operation.
- `release/jaxe Launcher.cmd` starts the Windows Forms launcher in `release/jaxe.ps1`. It maintains `jaxe.ini`, a per-run log and a settings snapshot. `tools/launcher` is a separate Windows 10/11 WPF launcher targeting .NET 8. The installer and batch presets provide additional launch paths. Engine commands are shared across these front ends.
- Workspace metadata specifies GPL-3.0-or-later and the license text is in `LICENSE`. Keep upstream notices and the existing BCPack format-table exception documented in `docs/asset-policy.md`. Use local title paths and locally supplied runtime dependencies. The repository does not accept title executables, assets, captures or derived shader data.

## Engine configuration and command-line inventory

Engine configuration precedence is environment variable, then `[paths]` in a TOML file, then built-in defaults. `JAXE_CONFIG` chooses an explicit file. Without it, the engine checks `jaxe.toml` in the working directory and then the older filename. Unsupported TOML fields are rejected. Graphics and performance settings use CLI or environment values. The release launcher's INI is a launcher preference file, separate from engine TOML. [Engine parser](crates/jaxe-core/src/config.rs) · [Example TOML](jaxe.example.toml)

| TOML field | Environment | Default |
| --- | --- | --- |
| `paths.game_dir` | `JAXE_GAME_DIR` | Unset |
| `paths.fidelityfx_dir` | `JAXE_FIDELITYFX_DIR` | Unset |
| `paths.cache_dir` | `JAXE_CACHE_DIR` | Local AppData under `jaxe/cache` |
| `paths.data_dir` | `JAXE_DATA_DIR` | Local AppData under `jaxe/data` |
| `paths.test_titles` | `JAXE_TEST_TITLES` | Empty list. Environment entries separated by semicolons on Windows |

Every subcommand has Clap help via `--help` / `-h` or `jaxe help <command>`. The top-level engine also supports `--version` / `-V`. Square brackets indicate optional parameters. [Main declarations](apps/jaxe/src/main.rs) · [Replay declarations](apps/jaxe/src/replay.rs) · [Maintenance declarations](xtask/src/main.rs)

| Command | Parameters |
| --- | --- |
| `inspect` | `<file> [--imports] [--exports]` |
| `census` | `[paths...] [--strict] [--missing]` |
| `lib-exports` | `<lib> [--list]` |
| `shader-info` | `[paths...] [-v/--verbose] [--disasm]` |
| `translate` | `[paths...] [--validate] [--pipelines] [--list] [--jobs N] [--warm PATH]` |
| `shaders` | `[paths...] [--jobs N] [--list PATH]` |
| `warm` (Windows) | `[--jobs N] [--limit N] [--again] [--used]`. Hidden `--these VALUE` is for worker processes. |
| `run` | `<exe> [--unimplemented trap\|zero] [--strict] [--execute] [--console series-x\|series-s] [-- <title arguments...>]`. Engine console default is Series X. Without `--execute` only prepare, map and bind. |
| `config` | No arguments. Checks resolved engine paths. |
| `replay` (Windows diagnostics) | `<folder>`. Options follow below. |
| `cargo xtask policy` | `[--staged]` |
| `cargo xtask install-hooks` | No arguments. |
| `cargo xtask agility` | `[--target-dir PATH]` |

Replay accepts `--loops N`, `--no-restore`, `--timing lists|detailed`, `--top N`, `--image PATH`, `--compare`, `--no-barriers`, `--merge-barriers`, `--skip-clamps`, `--batch-clamps [N]`, `--skip-hash-passes`, `--buffers as-recorded|vram|sysmem`, `--only-buffers RULE` (repeatable), `--one-submit`, `--no-merge`, `--wait-all`, `--wait-lists`, `--pace MS`, `--awake`, `--breadcrumbs`, `--only RANGE`, `--skip-shader FILTER` (repeatable), `--diverge [N]`, `--diverge-picture [N]`, `--draws FILTER`, `--watch LIST:OFFSET:BYTES` (repeatable), `--commands RANGE`, `--step N`, `--lists RANGE`, `--roots N`, `--check-written`, `--upcopies`, `--slots LIST:COMMAND`, `--dump FILTER`, `--listing RANGE`, `--flow RANGE`, `--flow-draws`, `--flow-slots N`, `--images PATH`, `--texture RESOURCE[.SUBRESOURCE]` (repeatable), `--least N`, `--width N`, `--raw`, `--until LIST:COMMAND`, `--pixel COORDINATES` (repeatable), `--of WIDTHxHEIGHT`, `--depth`, `--targets-only`, `--split LIST:COMMAND` (repeatable), `--shaders PATH`, `--shaders-b PATH`, `--retranslate PATH`, `--view-limit N`, `--raw-views N`, `--debug-layer`.

## Launcher and installer inputs

- Release launcher `release/jaxe.ps1` accepts optional `-NoGui` to play and `-Warm` to warm caches. Its baseline `jaxe.ini` preferences are `GameDir`, `Quality`, `Resolution`, `Console`, `FrameRate`, `RayTracing`, `Window`, `Overlay`, `Mouse`, `Performance`, `Upscaler`, `UpscaleQuality`, `FrameGen`, `Precompile`, `Ultrawide`, `SkipIntro` and `Extra`. The release launcher sets the allocator-specific `MIMALLOC_PURGE_DELAY` and `MIMALLOC_ARENA_EAGER_COMMIT` for mimalloc. [Release launcher](release/jaxe.ps1)
- The WPF launcher stores `GAME_DIR` and `GAME_EXE` in `config.bat`. `launcher_prefs.bat` holds the launcher's existing profile, frame-gen and intro preferences. Its existing customizer exports JSON corresponding to `CustomOverrides` and exports batch launch settings. [Configuration store](tools/launcher/Services/ConfigStore.cs) · [Existing catalog](tools/launcher/Services/EnvCatalog.cs)
- Development script `scripts/play.ps1` requires `-Exe PATH`. The `-Safe`, `-RayTracing`, `-Build diag|release` and `-More HASHTABLE` environment overrides are optional. [Development launcher](https://github.com/bennyboopy/jaxeplay/blob/a60ac13880928c61c1cc3013b07ae1781039bbc1/scripts/play.ps1)
- Installer `installer/setup.ps1` accepts `-PackDir PATH` and `-TargetDir PATH`. The graphics setup script `installer/jaxe-graphics.ps1` accepts optional `-Preset low|medium|console|high`, default console. [Installer](https://github.com/bennyboopy/jaxeplay/blob/a60ac13880928c61c1cc3013b07ae1781039bbc1/installer/setup.ps1) · [Graphics setup](https://github.com/bennyboopy/jaxeplay/blob/a60ac13880928c61c1cc3013b07ae1781039bbc1/installer/jaxe-graphics.ps1)

## Tuning eligibility and evidence

“Source-verified” means the parser and runtime consumer are present. It does not indicate a test on the target GPU.

| Area | Status and evidence |
| --- | --- |
| Output | Experimental and title-build-specific. `JAXE_OUTPUT` accepts 1280×720, 1664×936, 1920×1080, 2560×1440 and 3840×2160. The loader checks signatures before patching the title. A reported display mode differs from changing the title's actual output. [Resolution patches](crates/jaxe-loader/src/resolution.rs) |
| Internal scale and upscaler | Experimental, title build 1.0.2.1. `JAXE_UPSCALER=6` chooses the title's native upscaler and `7` chooses FidelityFX. `JAXE_RENDER_SCALE` sets the native upscaler scale (0.5–1.0, with the upstream Series X test at 1.0). `JAXE_FFX_SCALE` targets FidelityFX. Upstream records a Series S divide-by-zero crash at 0.5. `JAXE_FSR_4K` is the separate Series X PC FSR path, and engine options are quality, balanced, performance or 0. The FidelityFX upscaler SDK and driver determine availability. `JAXE_FSR_VERSION=3` explicitly prefers 3.1. [Resolution patches](crates/jaxe-loader/src/resolution.rs) · [FSR presets](apps/jaxe/src/fsr_4k.rs) · [FidelityFX](crates/jaxe-hle/src/modules/fidelityfx.rs) |
| Console profile | Source-verified. `run --console series-x\|series-s` changes the device and memory model seen by the title. Upstream release Auto selects Series S. Series X can increase memory use and cost native FPS by scene. [CLI](apps/jaxe/src/main.rs) · [Release launcher](release/jaxe.ps1) |
| Texture quality and mip selection | Source-verified cap for eligible streamed placed 2D textures. `JAXE_TEXTURE_MAX` caps the largest retained mip edge in pixels, 0 removes the explicit cap, and unset adapts to VRAM pressure (1024 / 512 / 256). This affects eligible textures only. Title-supplied sampler mip bias comes from descriptors. [Resource cap](crates/jaxe-gpu/src/resource.rs) · [Sampler](crates/jaxe-gpu/src/sampler.rs) |
| Sharpening, global mip bias, shadow quality and geometry LOD | Unavailable as independent supported engine switches. The engine consumes title-supplied sharpening and sampler parameters. Console profile may alter title LOD choices. [FidelityFX dispatch](crates/jaxe-hle/src/modules/fidelityfx.rs) · [Sampler](crates/jaxe-gpu/src/sampler.rs) |
| Ray tracing | Experimental software BVH build via `JAXE_BVH_BUILDER=1`. The builder runs only when all required programs have pipelines. This is distinct from a hardware DXR quality setting. [Builder](crates/jaxe-gpu/src/pipeline.rs) |
| Frame generation and synchronization | Source-verified presentation settings include `JAXE_FIDELITYFX_FRAMEGEN`, `JAXE_FRAMEGEN_HUDLESS`, `JAXE_FRAME_INTERVAL_MS`, `JAXE_VSYNC` and `JAXE_ALLOW_TEARING`. FG requires a compatible FidelityFX path and generated presentation FPS differs from native rendering FPS. [Host presentation](crates/jaxe-gpu/src/host.rs) · [Frame generation](crates/jaxe-gpu/src/framegen.rs) |
| Shader compilation and caching | Source-verified. Set `JAXE_PIPELINE_WORKERS` for host compilation workers and `JAXE_LIBRARY` for the disk pipeline library. `shaders --jobs` warms translated shaders. `warm --used --jobs` warms observed pipelines after a run recorded with `JAXE_PIPELINE_BOOK=1`. Runtime assets, driver version and the translated shader version affect results. [Pipeline workers](crates/jaxe-gpu/src/pipeline/make.rs) · [Library](crates/jaxe-gpu/src/pipeline/library.rs) · [CLI](apps/jaxe/src/main.rs) |
| Worker threads and transfers | Source-verified. `JAXE_THIN_THREADS` sets worker count for thin list translation. `JAXE_UP_QUEUE=1` uses an upload copy queue and `JAXE_UPLOAD_AHEAD=1` enables early texture uploads. These transfer choices can affect residency and image completeness, so compare scene captures and per-frame data. [Up queue](crates/jaxe-gpu/src/host/upq.rs) · [Upload ahead](crates/jaxe-gpu/src/texture/ahead.rs) |
| Performance logging | Source-verified. `JAXE_FRAME_TIMES_FILE` writes `elapsed_s,dt_ms,draws` per pacing sample, with periodic flushing. `JAXE_LOG_FILE` records engine messages. The Windows diagnostics build accepts `JAXE_AB` to alternate runtime-toggleable switches and logs phase summaries, discarding the first second of each phase. Whole-profile comparison requires separate launches. [Pacing](crates/jaxe-gpu/src/host.rs) · [Logging](crates/jaxe-core/src/logging.rs) · [In-run diagnostics A/B](crates/jaxe-gpu/src/ab.rs) |

## v0.1 implementation

Open the existing WPF launcher (`jaxe Launcher.exe`), then open **Advanced Tuning**. The PowerShell release launcher remains a separate entry point. The Windows CI artifact contains the Rust executable, WPF launcher and GPL license. Extract it into a dedicated runtime directory outside the source checkout, with the title files elsewhere. This framework-dependent build needs the **.NET 8 Desktop Runtime (x64)**. The CI engine uses the in-box D3D12 runtime on Windows 11. Windows 10 needs a runtime built with the upstream Agility SDK workflow. Add locally obtained FidelityFX DLLs under `fidelityfx/` before selecting the PC provider.

On first run, save the title executable in the setup wizard, even if it reports missing legacy runtime DLLs. Choose a profile in the **Launch preset** menu on **Home**, then click **Launch**. The menu saves the active choice immediately and includes all built-in profiles and the last saved Custom profile. For 1440p, choose **RX 6800 Direct Uploads (Experimental)** for the 1 GiB cap or **RX 6800 Balanced** to follow the engine’s standard VRAM policy. All presets use the installed runtime. Complete existing installations continue to use **Existing launcher settings** until another profile is applied. The Home profile, frame generation and legacy customizer controls feed that mode. Advanced profiles form their own engine environment, with launcher paths and logging supplied as usual. Inherited current and former engine environment prefixes are cleared for those launches.

| Profile | Engine changes relative to Upstream Default | Rationale |
| --- | --- | --- |
| Upstream Default | CLI default Series X with tuning variables unset | Baseline for comparison and recovery |
| RX 6800 Balanced | Series S, 2560×1440, title upscaler, 2048 px streamed mip cap, 4 pipeline and 8 translation workers, pipeline book | Test sharper output and eligible textures while retaining the Series S workload. The fixed cap bypasses the adaptive cap and may increase VRAM pressure. |
| RX 6800 Direct Uploads (Experimental) | RX 6800 Balanced settings plus a 1 GiB mapped upload window cap | Optional quick setup from Home |
| RX 6800 Adaptive Direct Uploads (Experimental) | RX 6800 Balanced settings plus adaptive mapped upload windows | Compare against the fixed cap with the same 1440p settings |
| Maximum Quality | Series X, 2560×1440, title upscaler at 1.0 internal scale, 4096 px streamed mip cap, pipeline book | Higher image quality target with a likely performance cost |
| Maximum Performance | Series S, 1920×1080, title upscaler, 1024 px streamed mip cap, 4 pipeline and 8 translation workers, upload copy queue, upload ahead, pipeline book | Lower pixel workload with experimental transfers. Compare against Balanced to verify scene-specific effects. |
| Custom | Only explicitly chosen advanced overrides | Use **Edit as Custom** to start from a named preset |

The launcher persists the applied profile and last saved Custom settings in versioned `jaxe-tuning.json` in the runtime directory. **Import** validates the version, keys, values and dependencies before changing the saved profile. **Export** writes the selected configuration as JSON. **Restore upstream defaults** selects Upstream Default while retaining a saved Custom profile. These operations preserve title paths, saves and caches. UI selections use a conservative subset of source-supported values. The FidelityFX scale control requires Series S and upscaler 7 and omits the known problematic 0.5. The advanced Frame Generation setting requires the PC provider and upscaler 7. **Warm Shaders** uses the active profile's engine environment.

Experimental resolution, renderer and scale controls require matching title bytes. Check the engine log for `resolution: patched` or a mismatch before attributing differences to these switches. No independent sharpening, arbitrary mip bias, shadow quality or geometry LOD controls are exposed. The texture control changes the largest streamed placed 2D mip, and the software BVH option changes how eligible acceleration structures are built.

## Benchmark procedure

1. Apply profile A and enable **Record frame times on the next Home launch**. Play a reproducible route with the game visible, same display mode, and a known cache state. Close normally after the desired measurement interval.
2. Repeat for profile B. Match the location, camera route, sync settings and cache state. Keep frame generation off for these runs, as the launcher does automatically. Repeat in reverse order if shader warming or run order might explain a difference.
3. Choose a common interval from engine capture start, then select A and B in **Compare two recordings**. The launcher uses complete frame intervals within that window, shows sample count, mean-derived FPS, p95 and p99 frame times, and B-minus-A changes. Compare image quality in the same scene before retaining any settings.

Each run writes an engine CSV, trace log and JSON settings snapshot under `logs/benchmarks/`. CSV pacing starts when the presenter is created, can include occluded frames, flushes roughly every five seconds, and may restart if the presenter is recreated. Windowed comparisons reject a capture that does not cover the full requested period. The recorded FPS reflects present pacing with launcher frame generation disabled. There is no controlled playback, scoring for image quality or target GPU measurement in CI.

## Experimental Direct Uploads

In **Advanced Tuning**, edit RX 6800 Balanced as Custom to compare **Direct Uploads (Resizable BAR)** at 1440p. **Default** leaves `JAXE_WINDOWS_BAR_MB` unset and uses the engine's VRAM policy. **Off** sets it to 0. **1 GiB** sets it to 1024 MiB. The cap applies to CPU-mapped title upload windows. The engine still checks D3D12 GPU upload heap support and available VRAM before allocating. The optional Direct Uploads preset applies the 1 GiB cap at 1440p. The Home preset menu applies and saves that preset. [Launcher options](tools/launcher/Services/TuningProfiles.cs) · [Allocation and fallback](crates/jaxe-gpu/src/shadow.rs)

Record one run with **Off**, then one with **1 GiB**, changing only this control. The benchmark JSON records an explicit cap. In the engine trace, `direct upload window budget` reports the resolved cap when the path is considered, `card memory the CPU maps` reports driver support when queried, and `direct uploads active` confirms that the engine installed its first mapped title window. Compare native FPS and p95/p99 frame times with warm caches. RX 6800 performance remains unmeasured. [Capability check](crates/jaxe-gpu/src/host.rs) · [SandBar reference](https://github.com/SandBar-developer/VIctory-SandBar/blob/a4f4ee3133217e17bee54a1f1215e6e7ce7a8a13/docs/memory.md)

The Direct Uploads regression checks, Windows x64 launcher publish, Windows-target Rust diagnostics cross-check and staged asset policy passed. Native GPU upload heap activation still needs a run on Windows with the target adapter.

### Adaptive Direct Uploads

Select **RX 6800 Adaptive Direct Uploads (Experimental)** in the Home preset menu, or choose **Adaptive** for Direct Uploads in Custom. The launcher sets `JAXE_WINDOWS_BAR_MB=adaptive`. Each new eligible title window uses the current driver-reported local VRAM usage and budget to calculate a live mapped-window cap. The cap is the smaller of 1 GiB and one quarter of the unused space below the existing VRAM pressure line. The allocator uses its existing fallback when the live allocation total would exceed that cap, the budget sample is unavailable, or the GPU upload heap allocation fails. Existing buffers keep their backing and use their existing lifetime and synchronization rules. [Allocation policy](crates/jaxe-gpu/src/shadow.rs)

Compare the adaptive preset against the fixed 1 GiB preset using matching 1440p recordings. The engine logs `adaptive=true` with the configured ceiling and `direct uploads active` if a mapped window is installed. These runs are needed to establish the impact on the RX 6800.

### Prioritized texture uploads

In Advanced Tuning, edit a profile as Custom and set **Prioritize texture uploads** to **On**. The launcher sets `JAXE_UPLOAD_PRIORITY=1` and enables Upload Ahead. Default and Off retain FIFO dispatch. When a draw list reaches a texture whose first upload is already pending, it promotes that job, including jobs whose staging buffer is still being prepared. The worker favors urgent jobs in queue order and gives the head of the queue precedence once it has aged 100 ms. With priority enabled, batches target at most 4 MiB and eight jobs. An individual oversized texture runs on its own. Priority applies only to queued Upload Ahead jobs, with existing eligibility checks, graphics commands and fence dependencies still in effect. [Scheduler](crates/jaxe-gpu/src/texture/ahead.rs)

For A/B, enable **Upload ahead of first draw** in both recordings and change only **Prioritize texture uploads**. Use a repeatable streaming route and compare native FPS, p95 and p99 frame time, and texture pop-in. The trace reports priority overtakes and cumulative draw-list wait time when it emits Upload Ahead statistics. Hardware effects remain unmeasured.

### Resource capture, placement and readback experiments

Advanced Tuning exposes three Custom settings. `JAXE_RESOURCE_CAPTURE=1` logs a bounded set of resource IDs with loose-window uses, CPU refresh bytes, declared GPU writes, and planned buffer upload and readback bytes. It also logs relay fence wait time and a separate ranking of host pipeline requests. A pipeline request can include a lookup for a pending or failed pipeline. CPU refreshes and GPU declarations are proxies for access patterns. Actual CPU loads are outside the capture. Capture adds instrumentation overhead, so disable it for final FPS comparisons. [Resource capture](crates/jaxe-gpu/src/resource_use.rs)

`JAXE_RESOURCE_PLACEMENT=1` applies usage history to loose title windows. It considers a new backing for an address and size pair on recreation after the existing idle sweep retires the previous window. It admits repeated CPU refreshes from at least three frames to the existing Resizable BAR budget checks when no GPU writes or readbacks were observed. Other windows follow the existing local VRAM or system RAM path. The launcher defaults this mode to the adaptive BAR cap and honors an explicit Off. Placement history expires after 600 frames. Live resources keep their existing backing and queue dependencies. [Window lifecycle](crates/jaxe-gpu/src/shadow.rs)

`JAXE_LAND_SKIP=1` reuses bytes from completed relay fetches. A repeat fetch can be omitted if ranges from a single eligible prior fence collectively cover it without gaps, for the same resource and block. With texture upload priority enabled, an urgent upload gets its own batch so unrelated background detiling cannot delay it inside that batch. Frame pacing and rendered output still need validation on the target GPU. [Readback coverage](crates/jaxe-gpu/src/land.rs) · [Upload scheduler](crates/jaxe-gpu/src/texture/ahead.rs)

## Verification and blockers

| Check | Result |
| --- | --- |
| Clean baseline WPF build | Passed on the untouched baseline with .NET SDK 8.0.428 and `EnableWindowsTargeting=true`. Zero warnings or errors. |
| Clean baseline Rust workspace build | Blocked on Linux by the Windows-specific loader in `jaxe-loader/src/crash.rs`. The attempt used an archive of the untouched baseline. |
| Windows-target Rust cross-check | Passed with Rust 1.98.1, `--target x86_64-pc-windows-msvc --no-default-features --features blake3/pure`. The diagnostics feature also passed with those cross-check flags and `--all-targets`. A native MSVC link and default allocator build still require Windows tools. The initial cross-check with the normal BLAKE3 assembly path required `ml64.exe`. |
| Windows x64 WPF publish | Passed with .NET SDK 8.0.428 from Linux using Windows targeting. Produced the single-file WPF launcher. |
| Launcher regression checks | Passed `dotnet run --project tests/launcher/TuningChecks.csproj -c Release`. Covers profile round trip, rejection of invalid imports and incompatible switches, restoration, required worker switches, CSV validation, percentile and FPS calculation, and explicit measurement windows. |
| Rust tests available on Linux | `xtask` passed all 11 tests, including repository asset policy and documented switches. Core passed all 15 tests. Formats passed 51 tests with five ignored. The PE suite had 32 passing tests and four failures where tests open their own Linux ELF test executable as a Windows PE image. |
| Windows workflow | YAML, development-branch trigger and build status gate validated locally. Native Windows builds, tests and artifact upload are pending a GitHub Actions run. |
| Independent review | A subagent audited the source inventory and reviewed profile dependencies, WPF integration, benchmark math and CI packaging. The checked-in launcher tests also passed in the reviewer’s run. |

The Windows 11 launcher UI, real title startup, and FPS or image quality on the Ryzen 7 5700X3D and RX 6800 remain unverified. Title data and hardware are required for those checks. Keep the benchmark JSON, engine trace and matching frame-time windows when evaluating presets. The development branch is `dev/jaxe-tuning-v0.1`.

## Environment variable source index

The index covers 484 engine, build and test names from the baseline Rust workspace plus switches added in JaxePlay. Links lead to every Rust file with a matching literal. The index includes diagnostics, tests, build inputs, child-process plumbing and experimental switches. Treat the eligibility table as the launcher support boundary. Consult the linked source for accepted values, platform guards and defaults.

Unprefixed inputs include `RUST_LOG` as the fallback tracing filter and `LOCALAPPDATA`, `XDG_CACHE_HOME` and `HOME` for default storage. Build and maintenance read Cargo-provided variables including `CARGO`, `CARGO_CFG_TARGET_ENV`, `CARGO_MANIFEST_DIR`, `CARGO_TARGET_DIR`, `CARGO_TARGET_TMPDIR` and `OUT_DIR`. Test inputs include `BIG_FOLDER`, `TEMP` and `TEST_UNWATCHED`. The CLI accepts its former environment prefix as a fallback for unset current variables.

| Variable | Source files |
| --- | --- |
| `JAXE_A` | [jaxe-gpu/src/ab.rs](crates/jaxe-gpu/src/ab.rs) |
| `JAXE_AB` | [jaxe-gpu/src/ab.rs](crates/jaxe-gpu/src/ab.rs) |
| `JAXE_ALIAS_COPY` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_ALLOW_TEARING` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_AMBIENT` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_AMBIENT_AIR` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_AMBIENT_REFLECT` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_AMBIENT_RT` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_AMBIENT_SETTLE` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_AMBIENT_SHADE` | [jaxe-gpu/src/ambient.rs](crates/jaxe-gpu/src/ambient.rs) |
| `JAXE_ASK_EARLY` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_ASK_NORESET` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_ASK_ONCE` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_ASK_SPREAD` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_ASYNC_SUBMIT` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) · [jaxe-gpu/src/queue/behind.rs](crates/jaxe-gpu/src/queue/behind.rs) |
| `JAXE_AUDIO_CAPTURE` | [jaxe/tests/worker_count.rs](apps/jaxe/tests/worker_count.rs) · [jaxe-hle/src/modules/audio/capture.rs](crates/jaxe-hle/src/modules/audio/capture.rs) |
| `JAXE_AUDIO_CAPTURE_OF` | [jaxe-hle/src/modules/audio/capture.rs](crates/jaxe-hle/src/modules/audio/capture.rs) |
| `JAXE_B` | [jaxe-gpu/src/ab.rs](crates/jaxe-gpu/src/ab.rs) |
| `JAXE_BAKE_EXACT` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_BAKE_TEXTURES_MS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_BARRIER_TEST` | [jaxe-gpu/src/copystat.rs](crates/jaxe-gpu/src/copystat.rs) |
| `JAXE_BATCH_EXACT` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_BATCH_TRUST` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_BCPACK_CASES` | [jaxe-formats/src/bcpack.rs](crates/jaxe-formats/src/bcpack.rs) |
| `JAXE_BCPACK_TABLES` | [jaxe-formats/src/bcpack.rs](crates/jaxe-formats/src/bcpack.rs) |
| `JAXE_BENCH_CS` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BENCH_FILE` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) · [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_BENCH_HOLES` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_BENCH_N` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BENCH_S` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BENCH_THREADS` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BENCH_WARP` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BIND_CACHE` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_BLOCK_WAY` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_BOOK` | [jaxe-gpu/src/book.rs](crates/jaxe-gpu/src/book.rs) |
| `JAXE_BURY_ASYNC` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_BURY_LAG` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_BVH_BOUNDS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_BVH_BUILDER` | [jaxe-gpu/src/memory.rs](crates/jaxe-gpu/src/memory.rs) · [jaxe-gpu/src/pipeline.rs](crates/jaxe-gpu/src/pipeline.rs) |
| `JAXE_BVH_FENCES` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_BVH_QUARANTINE` | [jaxe-gpu/src/pipeline.rs](crates/jaxe-gpu/src/pipeline.rs) |
| `JAXE_BVH_SIZES_WAIT` | [jaxe-gpu/src/memory.rs](crates/jaxe-gpu/src/memory.rs) |
| `JAXE_BVH_TRACE` | [jaxe-gpu/src/memory.rs](crates/jaxe-gpu/src/memory.rs) |
| `JAXE_CACHE_CORES` | [jaxe-gpu/src/cores.rs](crates/jaxe-gpu/src/cores.rs) · [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_CACHE_DIR` | [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) · [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) · [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_CAPTURE` | [jaxe-gpu/src/capture.rs](crates/jaxe-gpu/src/capture.rs) |
| `JAXE_CAPTURE_FRAMES` | [jaxe-gpu/src/capture.rs](crates/jaxe-gpu/src/capture.rs) |
| `JAXE_CAPTURE_WORLD` | [jaxe-gpu/src/capture.rs](crates/jaxe-gpu/src/capture.rs) |
| `JAXE_CAPTURE_WORLD_ALSO` | [jaxe-gpu/src/capture.rs](crates/jaxe-gpu/src/capture.rs) |
| `JAXE_CARD_ACCOUNTING` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_CARD_ALL` | [jaxe-gpu/src/host/upcheck.rs](crates/jaxe-gpu/src/host/upcheck.rs) · [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_AWAKE` | [jaxe-gpu/src/host/awake.rs](crates/jaxe-gpu/src/host/awake.rs) |
| `JAXE_CARD_BUFFERS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_BUFFERS_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_BUFFERS_MIN_KB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_BUFFERS_MIN_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_CENSUS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_CPU_HEAP` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_HASH_LEN` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_REHASH_RUNS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_CARD_ROOM_FOR_BUFFERS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_ROOM_FOR_TARGETS_MB` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_CARD_SPANS` | [jaxe-gpu/src/host/spans.rs](crates/jaxe-gpu/src/host/spans.rs) |
| `JAXE_CARD_STEPS` | [jaxe-gpu/src/host/card_steps.rs](crates/jaxe-gpu/src/host/card_steps.rs) |
| `JAXE_CARD_WINDOWS_DIRECT` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_WINDOWS_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_WINDOWS_PERCENT` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CARD_WINDOW_IDLE_MS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_CAR_AIM` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_CAR_FIRE` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_CLAMP_ENHANCED` | [jaxe-gpu/src/indirect/batch.rs](crates/jaxe-gpu/src/indirect/batch.rs) |
| `JAXE_CLAMP_FENCED` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_CLOSED_PLAN` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_CLZERO_ASK` | [jaxe-loader/src/console_insn.rs](crates/jaxe-loader/src/console_insn.rs) |
| `JAXE_COMMITTED_QUERY` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_COMPILER_GUARD` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_COMPUTE_LATE_WAIT_MS` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_COMPUTE_WAIT_MS` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_CONFIG` | [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) · [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe/tests/worker_count.rs](apps/jaxe/tests/worker_count.rs) · [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) |
| `JAXE_CONSOLE_DXC` | [jaxe-shader/src/emit/diff_tests.rs](crates/jaxe-shader/src/emit/diff_tests.rs) |
| `JAXE_COPIES_IN_PLACE` | [jaxe-gpu/src/host/place.rs](crates/jaxe-gpu/src/host/place.rs) |
| `JAXE_COPY_ASK` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_COPY_BESIDE` | [jaxe-gpu/src/titlewrite.rs](crates/jaxe-gpu/src/titlewrite.rs) |
| `JAXE_COPY_MODE` | [jaxe-gpu/src/copystat.rs](crates/jaxe-gpu/src/copystat.rs) |
| `JAXE_COPY_OVER_TITLE` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_CRASH_SAVE` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_CUT_WAITS` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_CUT_WRITES` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_D3D12_ADAPTER` | [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-shader/src/emit/host.rs](crates/jaxe-shader/src/emit/host.rs) |
| `JAXE_D3D12_BACKGROUND` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_D3D12_DEBUG` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-shader/src/emit/host.rs](crates/jaxe-shader/src/emit/host.rs) |
| `JAXE_D3D12_DRED` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_D3D12_GBV` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_D3D12_WARP` | [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_DATA_DIR` | [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) · [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) |
| `JAXE_DECLARE_ONCE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_DEPTH_TWINS` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_DESC_WHY` | [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_DIFF_ONLY` | [jaxe-shader/src/emit/diff_tests.rs](crates/jaxe-shader/src/emit/diff_tests.rs) |
| `JAXE_DIRECT_WRITES` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_DISPLAY_MODE` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) · [jaxe-gpu/src/dxgi.rs](crates/jaxe-gpu/src/dxgi.rs) |
| `JAXE_DISPLAY_PROFILE_TEST_IMAGE` | [jaxe/src/fsr_4k.rs](apps/jaxe/src/fsr_4k.rs) |
| `JAXE_DROP_LOG` | [jaxe-gpu/src/pipeline.rs](crates/jaxe-gpu/src/pipeline.rs) |
| `JAXE_DSTORAGE_HALF` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DSTORAGE_IO` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DSTORAGE_LOG` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DSTORAGE_RETRIES` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DSTORAGE_STAGING_MB` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DSTORAGE_TRACE` | [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_DUMP_MATCH` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_DUMP_TARGETS` | [jaxe-gpu/src/capture.rs](crates/jaxe-gpu/src/capture.rs) |
| `JAXE_DXIL` | [jaxe-shader/src/emit/validator.rs](crates/jaxe-shader/src/emit/validator.rs) |
| `JAXE_DYNAMIC_SLOTS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_EARLY_ALL` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_EARLY_TEXTURES_MS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_EFFICIENCY_MODE` | [jaxe-hle/src/runtime.rs](crates/jaxe-hle/src/runtime.rs) |
| `JAXE_EMIT_DUMP` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) · [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) · [jaxe/tests/worker_count.rs](apps/jaxe/tests/worker_count.rs) · [jaxe-shader/src/emit/diff_tests.rs](crates/jaxe-shader/src/emit/diff_tests.rs) |
| `JAXE_EXACT_BACK` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_EXIT_CHILD` | [jaxe-loader/src/threads.rs](crates/jaxe-loader/src/threads.rs) |
| `JAXE_F16_NEAREST` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_FAIL_DUMP` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_FALLBACK_HEAPS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_FAST_CORES` | [jaxe-gpu/src/cores.rs](crates/jaxe-gpu/src/cores.rs) |
| `JAXE_FAULT_BOOK` | [jaxe-gpu/src/faultbook.rs](crates/jaxe-gpu/src/faultbook.rs) |
| `JAXE_FAULT_BOOK_AT` | [jaxe-gpu/src/faultbook.rs](crates/jaxe-gpu/src/faultbook.rs) |
| `JAXE_FETCH_CHECK` | [jaxe-gpu/src/host/torn.rs](crates/jaxe-gpu/src/host/torn.rs) |
| `JAXE_FFX_SCALE` | [jaxe-loader/src/resolution.rs](crates/jaxe-loader/src/resolution.rs) |
| `JAXE_FIDELITYFX_DIR` | [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) · [jaxe-hle/tests/fidelityfx.rs](crates/jaxe-hle/tests/fidelityfx.rs) |
| `JAXE_FIDELITYFX_FRAMEGEN` | [jaxe-hle/src/modules/fidelityfx.rs](crates/jaxe-hle/src/modules/fidelityfx.rs) |
| `JAXE_FILE_CACHE` | [jaxe-hle/src/modules/files.rs](crates/jaxe-hle/src/modules/files.rs) |
| `JAXE_FILE_PHYSICAL` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_FILE_PHYSICAL_DIR` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_FILL_TITLE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_FIRSTLANE_OWN` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_FIRST_HALF` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_FRAMEGEN_AHEAD` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_FRAMEGEN_HUDLESS` | [jaxe-gpu/src/framegen.rs](crates/jaxe-gpu/src/framegen.rs) |
| `JAXE_FRAME_INTERVAL_MS` | [jaxe-gpu/src/frame.rs](crates/jaxe-gpu/src/frame.rs) · [jaxe-loader/src/frame_rate.rs](crates/jaxe-loader/src/frame_rate.rs) |
| `JAXE_FRAME_TIMES_FILE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_FSR_4K` | [jaxe/src/fsr_4k.rs](apps/jaxe/src/fsr_4k.rs) |
| `JAXE_FSR_PC` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_FSR_TEST_PRESET` | [jaxe-hle/tests/fidelityfx.rs](crates/jaxe-hle/tests/fidelityfx.rs) |
| `JAXE_FSR_VERSION` | [jaxe-hle/src/modules/fidelityfx.rs](crates/jaxe-hle/src/modules/fidelityfx.rs) |
| `JAXE_FULL_CARD_PASS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_GAME_DIR` | [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) |
| `JAXE_GPU_LOAD_MS` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_GPU_TIMING` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_GROUP_SYNC` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_GUARD_ASK` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_GUARD_HOLES` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_GUARD_HOT` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_GUARD_REST` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_HEAP_PASS_ASIDE` | [jaxe-gpu/src/host/aside.rs](crates/jaxe-gpu/src/host/aside.rs) |
| `JAXE_HEAP_RECHECK` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_HEAP_SPREAD` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_HEAP_SYNC` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) · [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_HEAP_SYNC_ASIDE` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_HEAP_SYNC_EARLY` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_HEAP_TEXTURES` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_HELD_LEVELS` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_HELPER_OWN` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_HELPER_PRIORITY` | [jaxe-gpu/src/cores.rs](crates/jaxe-gpu/src/cores.rs) |
| `JAXE_HOG_GB` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_HOG_S` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_HOLES_ONCE` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_HOST_LOCK_CHILD` | [jaxe-hle/src/host.rs](crates/jaxe-hle/src/host.rs) |
| `JAXE_HOST_MAX_WAVE` | [jaxe/src/main.rs](apps/jaxe/src/main.rs) · [jaxe/src/translate/host_wave.rs](apps/jaxe/src/translate/host_wave.rs) · [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) |
| `JAXE_HOST_RDNA` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_HOST_WAVE` | [jaxe/src/main.rs](apps/jaxe/src/main.rs) · [jaxe/src/translate/host_wave.rs](apps/jaxe/src/translate/host_wave.rs) · [jaxe/tests/translate_host_wave.rs](apps/jaxe/tests/translate_host_wave.rs) |
| `JAXE_IMAGE_WATCH` | [jaxe-hle/src/image_watch.rs](crates/jaxe-hle/src/image_watch.rs) |
| `JAXE_INDIRECT_BATCH` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_INDIRECT_CARD_BUDGET` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_INDIRECT_REST` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_INDIRECT_WIDE` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_INDIRECT_WINDOW` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_INPLACE` | [jaxe-gpu/src/inplace.rs](crates/jaxe-gpu/src/inplace.rs) |
| `JAXE_INPLACE_MB` | [jaxe-gpu/src/inplace.rs](crates/jaxe-gpu/src/inplace.rs) |
| `JAXE_INPLACE_PROBE` | [jaxe-gpu/src/inplace.rs](crates/jaxe-gpu/src/inplace.rs) |
| `JAXE_INPLACE_PROBE_MB` | [jaxe-gpu/src/inplace.rs](crates/jaxe-gpu/src/inplace.rs) |
| `JAXE_JOIN_BARRIERS` | [jaxe-gpu/src/host/rec.rs](crates/jaxe-gpu/src/host/rec.rs) |
| `JAXE_JOIN_COPIES` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_JOIN_LISTS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_JOIN_PARTS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_KBM_PC` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_KEEP_FREED` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_KEEP_SHOWN` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) · [jaxe-gpu/src/popwatch.rs](crates/jaxe-gpu/src/popwatch.rs) |
| `JAXE_KEEP_SNAPSHOTS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_KEEP_SNAPSHOTS_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_KEEP_VIEWS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_KEYS` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_KNOWN_HOLES` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_LAND` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LAND_ANYTIME` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LAND_BESIDE` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LAND_ECHO` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_LAND_SKIP` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LAND_TAKEN` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LAND_THREADS` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_LANE_CORE` | [jaxe-gpu/src/cores.rs](crates/jaxe-gpu/src/cores.rs) · [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_LATE_WAIT` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_LATE_WAITS` | [jaxe-gpu/src/frame.rs](crates/jaxe-gpu/src/frame.rs) |
| `JAXE_LATE_WAIT_LISTS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_LATE_WAIT_WRITES` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_LAZY_PRELUDE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_LAZY_TEXTURES` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_LDS_FLAGS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_LENT_HEAP` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_LEVELS_MIN_KB` | [jaxe-gpu/src/tiles.rs](crates/jaxe-gpu/src/tiles.rs) |
| `JAXE_LEVELS_ON_DEMAND` | [jaxe-gpu/src/tiles.rs](crates/jaxe-gpu/src/tiles.rs) |
| `JAXE_LIBRARY` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_HANDLE` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_LOCK` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_MAP` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_SAVE_S` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_STORE_LATER` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIBRARY_TRIM` | [jaxe-gpu/src/pipeline/library.rs](crates/jaxe-gpu/src/pipeline/library.rs) |
| `JAXE_LIGHT_PROBE` | [jaxe-gpu/src/lightprobe.rs](crates/jaxe-gpu/src/lightprobe.rs) |
| `JAXE_LIGHT_PROBE_LUX` | [jaxe-gpu/src/lightprobe.rs](crates/jaxe-gpu/src/lightprobe.rs) |
| `JAXE_LIGHT_REFRESH` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_LIST_IDLE_MOST` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_LIST_IDLE_TRIM_S` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_LIST_POOL` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_LIST_SLOTS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_LIST_VIEWS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_LOG` | [jaxe-core/src/logging.rs](crates/jaxe-core/src/logging.rs) |
| `JAXE_LOG_FILE` | [jaxe-core/src/logging.rs](crates/jaxe-core/src/logging.rs) |
| `JAXE_LOW_HOLD` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_MAPPED_BY_PAGE` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_MAPPED_BY_VIEWS` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_MAP_LEAN` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_MAP_SAME` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_MAP_THREADS` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_MEMORY_CARD_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_MEMORY_CATEGORIES` | [jaxe-gpu/src/copystat.rs](crates/jaxe-gpu/src/copystat.rs) |
| `JAXE_MEMORY_DUMP` | [jaxe-gpu/src/memory.rs](crates/jaxe-gpu/src/memory.rs) |
| `JAXE_MEMORY_MAP` | [jaxe-gpu/src/copystat.rs](crates/jaxe-gpu/src/copystat.rs) |
| `JAXE_MESH_ONE_DIM` | [jaxe-gpu/src/indirect.rs](crates/jaxe-gpu/src/indirect.rs) |
| `JAXE_MESH_OUTPUT_STRICT` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_MESH_TEST` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_METER_THREAD` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_MOUSE_INVERT_Y` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_MOUSE_SENS` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_NONE_SUCH` | [jaxe-gpu/src/ab.rs](crates/jaxe-gpu/src/ab.rs) |
| `JAXE_ONE_PAD` | [jaxe-hle/src/modules/gameinput.rs](crates/jaxe-hle/src/modules/gameinput.rs) |
| `JAXE_OPEN_ONE_VIEW` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_OUTPUT` | [jaxe-loader/src/resolution.rs](crates/jaxe-loader/src/resolution.rs) |
| `JAXE_OWNERLESS_VIEWS` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_PAGE_PARTS` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_PAGE_WRITES` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_PAIRS` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_PANEL` | [jaxe-gpu/src/host/panel.rs](crates/jaxe-gpu/src/host/panel.rs) |
| `JAXE_PANEL_POS` | [jaxe-gpu/src/host/panel.rs](crates/jaxe-gpu/src/host/panel.rs) |
| `JAXE_PATCH_CLZERO` | [jaxe-loader/src/console_insn.rs](crates/jaxe-loader/src/console_insn.rs) |
| `JAXE_PATCH_WAITS` | [jaxe-loader/src/console_insn.rs](crates/jaxe-loader/src/console_insn.rs) |
| `JAXE_PC_DXC` | [jaxe-gpu/src/pipeline/host.rs](crates/jaxe-gpu/src/pipeline/host.rs) · [jaxe-shader/src/emit/diff_tests.rs](crates/jaxe-shader/src/emit/diff_tests.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_PHASE2_PROFILE` | [jaxe-gpu/src/phase2_prof.rs](crates/jaxe-gpu/src/phase2_prof.rs) |
| `JAXE_PICKED_MB` | [jaxe-gpu/src/picked.rs](crates/jaxe-gpu/src/picked.rs) |
| `JAXE_PICKED_WRITES` | [jaxe-gpu/src/picked.rs](crates/jaxe-gpu/src/picked.rs) |
| `JAXE_PIPELINE_BOOK` | [jaxe-gpu/src/pipeline/known.rs](crates/jaxe-gpu/src/pipeline/known.rs) |
| `JAXE_PIPELINE_LOWEST` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_PIPELINE_SLOW` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_PIPELINE_WAIT_MS` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_PIPELINE_WAIT_SHARED` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_PIPELINE_WORKERS` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_PLACED_FILLER` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_PLACED_ORDER` | [jaxe-gpu/src/host/card_steps.rs](crates/jaxe-gpu/src/host/card_steps.rs) |
| `JAXE_PLACED_READERS` | [jaxe-gpu/src/host/place.rs](crates/jaxe-gpu/src/host/place.rs) |
| `JAXE_PLANES` | [jaxe-gpu/src/compose.rs](crates/jaxe-gpu/src/compose.rs) |
| `JAXE_POKE` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_POOL_RECLAIM` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_POOL_SMALL` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_POP_ALL` | [jaxe-gpu/src/popwatch.rs](crates/jaxe-gpu/src/popwatch.rs) |
| `JAXE_POP_FOLDER` | [jaxe-gpu/src/popwatch.rs](crates/jaxe-gpu/src/popwatch.rs) |
| `JAXE_POP_WATCH` | [jaxe-gpu/src/popwatch.rs](crates/jaxe-gpu/src/popwatch.rs) |
| `JAXE_PORT_ALL` | [jaxe-gpu/src/port.rs](crates/jaxe-gpu/src/port.rs) |
| `JAXE_PORT_CBV` | [jaxe-shader/src/emit/shader.rs](crates/jaxe-shader/src/emit/shader.rs) |
| `JAXE_PORT_CBV_PLACE` | [jaxe-gpu/src/port_cbv.rs](crates/jaxe-gpu/src/port_cbv.rs) |
| `JAXE_PORT_CBV_SHADOW` | [jaxe-gpu/src/port_cbv.rs](crates/jaxe-gpu/src/port_cbv.rs) |
| `JAXE_PORT_CONSTANTS` | [jaxe-gpu/src/port.rs](crates/jaxe-gpu/src/port.rs) · [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_PORT_DESCRIPTORS` | [jaxe-gpu/src/port_descriptors.rs](crates/jaxe-gpu/src/port_descriptors.rs) |
| `JAXE_PORT_DESCRIPTORS_CHECK` | [jaxe-gpu/src/port_descriptors.rs](crates/jaxe-gpu/src/port_descriptors.rs) |
| `JAXE_PORT_DESCRIPTORS_EVERY` | [jaxe-gpu/src/port_descriptors.rs](crates/jaxe-gpu/src/port_descriptors.rs) |
| `JAXE_PORT_GUARD` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_PORT_GUARD_PLAN` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_PORT_JOURNAL` | [jaxe-gpu/src/port_journal.rs](crates/jaxe-gpu/src/port_journal.rs) · [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_PRESSURE_LEVELS` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_PRESSURE_PHYSICAL` | [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_PROBE` | [jaxe-shader/src/emit/probe_tests.rs](crates/jaxe-shader/src/emit/probe_tests.rs) |
| `JAXE_PROCESS_PRIORITY` | [jaxe-hle/src/runtime.rs](crates/jaxe-hle/src/runtime.rs) |
| `JAXE_PROFILE` | [jaxe-loader/src/profile.rs](crates/jaxe-loader/src/profile.rs) |
| `JAXE_QUEUE_WAIT` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_QUICK_FIND` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_QUICK_MIRROR` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_RAM_TIGHT_WINDOWS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_RAW_VIEWS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_RDNA_FLOAT` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_READY_ONCE` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_READ_BACK` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_READ_KEEP_MB` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_RECHECK_SOON` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_RECORD` | [jaxe-gpu/src/replay/record.rs](crates/jaxe-gpu/src/replay/record.rs) |
| `JAXE_RECORD_ALWAYS` | [jaxe-gpu/src/replay/record.rs](crates/jaxe-gpu/src/replay/record.rs) |
| `JAXE_RECORD_AT` | [jaxe-gpu/src/replay/record.rs](crates/jaxe-gpu/src/replay/record.rs) |
| `JAXE_RECORD_FRAMES` | [jaxe-gpu/src/replay/record.rs](crates/jaxe-gpu/src/replay/record.rs) |
| `JAXE_REFRESH_AHEAD` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_REFRESH_CHECK` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_REFRESH_FRONT` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_REF_PS` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_REF_VS` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_RELAUNCHED_FROM` | [jaxe-hle/src/modules/lifecycle.rs](crates/jaxe-hle/src/modules/lifecycle.rs) |
| `JAXE_RELAY` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_RELAY_COPY` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_RENDER_SCALE` | [jaxe-loader/src/resolution.rs](crates/jaxe-loader/src/resolution.rs) |
| `JAXE_REPLAY_GBV` | [jaxe-gpu/src/replay/play.rs](crates/jaxe-gpu/src/replay/play.rs) |
| `JAXE_REPLAY_PEEK` | [jaxe-gpu/src/replay/play/diverge.rs](crates/jaxe-gpu/src/replay/play/diverge.rs) |
| `JAXE_RESOURCE_CAPTURE` | [jaxe-gpu/src/resource_use.rs](crates/jaxe-gpu/src/resource_use.rs) |
| `JAXE_RESOURCE_PLACEMENT` | [jaxe-gpu/src/resource_use.rs](crates/jaxe-gpu/src/resource_use.rs) |
| `JAXE_RESIDENCY` | [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_RESIDENCY_LIMITED` | [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_REUPLOAD_WHEN_FULL` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_RIPE_BLOCKS` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_ROOT_SRV_DIRECT` | [jaxe-gpu/src/pipeline/host.rs](crates/jaxe-gpu/src/pipeline/host.rs) |
| `JAXE_ROOT_UAV_MB` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_ROOT_VIEW_MB` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_SAFE_COPY` | [jaxe-gpu/src/safecopy.rs](crates/jaxe-gpu/src/safecopy.rs) |
| `JAXE_SAME_RECORDS` | [jaxe-gpu/src/titlewrite.rs](crates/jaxe-gpu/src/titlewrite.rs) |
| `JAXE_SAMPLER_ORDER` | [jaxe-gpu/src/pipeline/sampler_order.rs](crates/jaxe-gpu/src/pipeline/sampler_order.rs) |
| `JAXE_SAVE_CHILD` | [jaxe-hle/src/modules/xgamesave.rs](crates/jaxe-hle/src/modules/xgamesave.rs) |
| `JAXE_SAVE_OP` | [jaxe-hle/src/modules/xgamesave.rs](crates/jaxe-hle/src/modules/xgamesave.rs) |
| `JAXE_SAVE_STOP` | [jaxe-hle/src/modules/xgamesave.rs](crates/jaxe-hle/src/modules/xgamesave.rs) |
| `JAXE_SCALAR_SPLITS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_SCISSOR_TEST` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_SCRATCH_POOL` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_SCRATCH_SPARE_MB` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_SCREEN_WAIT_MS` | [jaxe-gpu/src/pipeline/make.rs](crates/jaxe-gpu/src/pipeline/make.rs) |
| `JAXE_SECTION_WINDOW` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_SEGMENT_TIGHT` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_SEND_BAR` | [jaxe-gpu/src/host/send.rs](crates/jaxe-gpu/src/host/send.rs) |
| `JAXE_SEND_CHANGED` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_SEND_OWN` | [jaxe-gpu/src/host/send.rs](crates/jaxe-gpu/src/host/send.rs) · [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_SEND_SPARE_MB` | [jaxe-gpu/src/host/send.rs](crates/jaxe-gpu/src/host/send.rs) |
| `JAXE_SHADER_CENSUS` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) · [jaxe-shader/src/emit/bitcode/census.rs](crates/jaxe-shader/src/emit/bitcode/census.rs) |
| `JAXE_SHADER_FRESH` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) |
| `JAXE_SHADER_KEY` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) |
| `JAXE_SHADER_LOOP_LIMIT` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_SHADER_OPT` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_SHADER_SAVE` | [jaxe-gpu/src/pipeline.rs](crates/jaxe-gpu/src/pipeline.rs) |
| `JAXE_SHADER_SOURCE_HASH` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_SHADER_SWITCHES` | [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_SHARED_TALLY` | [jaxe-gpu/src/tally.rs](crates/jaxe-gpu/src/tally.rs) |
| `JAXE_SHOW_AFTER` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_SHOW_NEW_LATER` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_SIM_RAM_GB` | [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_SKIP_CPU_CHECK` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_SKIP_INTRO` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_SKIP_PIPELINES` | [jaxe-gpu/src/pipeline.rs](crates/jaxe-gpu/src/pipeline.rs) |
| `JAXE_SLOT_CHECK` | [jaxe-gpu/src/book.rs](crates/jaxe-gpu/src/book.rs) |
| `JAXE_SLOT_HOLDS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_SNAPSHOT_POOL` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_SPANS_QUICK` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_SPLIT_WAITS` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_STACKS` | [jaxe-loader/src/stacks.rs](crates/jaxe-loader/src/stacks.rs) |
| `JAXE_STAGING_BAR` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_STAGING_IDLE_MS` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_STAGING_MAX_MB` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_STALE_TEXTURES` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_STORE_BESIDE` | [jaxe-gpu/src/titlewrite.rs](crates/jaxe-gpu/src/titlewrite.rs) |
| `JAXE_STREAM_NOTICE` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_STREAM_PRIORITY` | [jaxe-hle/src/modules/xmem.rs](crates/jaxe-hle/src/modules/xmem.rs) |
| `JAXE_STRICT_JOINS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_SUBMIT_DEPTH` | [jaxe-gpu/src/queue/behind.rs](crates/jaxe-gpu/src/queue/behind.rs) |
| `JAXE_SUBMIT_FRAMES` | [jaxe-gpu/src/queue/behind.rs](crates/jaxe-gpu/src/queue/behind.rs) |
| `JAXE_SUBMIT_TRACE` | [jaxe-gpu/src/queue/behind.rs](crates/jaxe-gpu/src/queue/behind.rs) |
| `JAXE_SWAP_WHEN_FULL` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_SWEEP` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_SWEEP_ASYNC` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_SWEEP_PER_HEAP` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_SYNC_FINE` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_SYNC_IN_PLACE` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_TABLED_TEXTURES` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_TAKE_PARTS` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_TEST_D3D_DEBUG` | [jaxe-gpu/tests/replay.rs](crates/jaxe-gpu/tests/replay.rs) |
| `JAXE_TEST_ROUNDS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_TEST_TITLES` | [jaxe-core/src/config.rs](crates/jaxe-core/src/config.rs) |
| `JAXE_TEXTURE_AWAY_MS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_TEXTURE_BACK` | [jaxe-gpu/src/texback.rs](crates/jaxe-gpu/src/texback.rs) |
| `JAXE_TEXTURE_BUDGET_MB` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_TEXTURE_CATCHUP` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_TEXTURE_COPY` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_FILL` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_GUARD` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_HOT` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_KEEP` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_TEXTURE_KEEP_PERCENT` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_TEXTURE_LOOK_MS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_TEXTURE_MAX` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_TEXTURE_NO_WAIT` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_ONCE` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_POOL` | [jaxe-gpu/src/pool.rs](crates/jaxe-gpu/src/pool.rs) |
| `JAXE_TEXTURE_ROOM_PERCENT` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_TEXTURE_SAME` | [jaxe-gpu/src/texture.rs](crates/jaxe-gpu/src/texture.rs) |
| `JAXE_TEXTURE_STAGE_MB` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_TEXTURE_STAGE_MS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_TEXTURE_STORE` | [jaxe-gpu/src/texstore.rs](crates/jaxe-gpu/src/texstore.rs) |
| `JAXE_TEXTURE_SWEEP` | [jaxe-gpu/src/resource.rs](crates/jaxe-gpu/src/resource.rs) |
| `JAXE_THIN` | [jaxe-gpu/src/list/thin.rs](crates/jaxe-gpu/src/list/thin.rs) |
| `JAXE_THIN_THREADS` | [jaxe-gpu/src/list/thin.rs](crates/jaxe-gpu/src/list/thin.rs) |
| `JAXE_THREAD_DIMENSIONS` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_TILES_TEST_CARD` | [jaxe-gpu/src/tiles.rs](crates/jaxe-gpu/src/tiles.rs) |
| `JAXE_TIMELINE` | [jaxe-gpu/src/timeline/record.rs](crates/jaxe-gpu/src/timeline/record.rs) |
| `JAXE_TIMELINE_AT` | [jaxe-gpu/src/timeline/record.rs](crates/jaxe-gpu/src/timeline/record.rs) |
| `JAXE_TIMELINE_FRAMES` | [jaxe-gpu/src/timeline/record.rs](crates/jaxe-gpu/src/timeline/record.rs) |
| `JAXE_TIMER_LOG` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) · [jaxe-gpu/src/frame.rs](crates/jaxe-gpu/src/frame.rs) |
| `JAXE_TITLE_FPS` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_TITLE_PRIORITIES` | [jaxe-hle/src/modules/kernel.rs](crates/jaxe-hle/src/modules/kernel.rs) |
| `JAXE_TRAIL` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_TRANSLATE_ONLY` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_TRANSLATOR` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) |
| `JAXE_TRAP_LOG` | [jaxe-loader/src/thunks.rs](crates/jaxe-loader/src/thunks.rs) |
| `JAXE_ULTRAWIDE_DLL` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_UNDER_FUSED` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_UNDER_THREADS` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_UNDER_WIDE` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_UNDER_WORDS` | [jaxe-gpu/src/host/send.rs](crates/jaxe-gpu/src/host/send.rs) |
| `JAXE_UNWATCHED_FRAMES` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_UNWIND_CHECKS` | [jaxe-loader/src/crash.rs](crates/jaxe-loader/src/crash.rs) |
| `JAXE_UPCOPY_CHECK` | [jaxe-gpu/src/host/upcheck.rs](crates/jaxe-gpu/src/host/upcheck.rs) |
| `JAXE_UPLOAD_AHEAD` | [jaxe-gpu/src/popwatch.rs](crates/jaxe-gpu/src/popwatch.rs) · [jaxe-gpu/src/texture/ahead.rs](crates/jaxe-gpu/src/texture/ahead.rs) |
| `JAXE_UPLOAD_PRIORITY` | [jaxe-gpu/src/texture/ahead.rs](crates/jaxe-gpu/src/texture/ahead.rs) |
| `JAXE_UPLOAD_LOW` | [jaxe-gpu/src/upload.rs](crates/jaxe-gpu/src/upload.rs) |
| `JAXE_UPSCALER` | [jaxe-loader/src/resolution.rs](crates/jaxe-loader/src/resolution.rs) |
| `JAXE_UP_QUEUE` | [jaxe-gpu/src/host/upq.rs](crates/jaxe-gpu/src/host/upq.rs) |
| `JAXE_VIEW_BYTES` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_VIEW_COPY` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_VIEW_EXTENT` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_VIEW_GUARD` | [jaxe-gpu/src/watch.rs](crates/jaxe-gpu/src/watch.rs) |
| `JAXE_VIEW_HEAP_BITS` | [jaxe-gpu/src/descriptor/host.rs](crates/jaxe-gpu/src/descriptor/host.rs) |
| `JAXE_VIEW_INLINE` | [jaxe-gpu/src/descriptor.rs](crates/jaxe-gpu/src/descriptor.rs) |
| `JAXE_VIEW_LIMIT` | [jaxe/src/main.rs](apps/jaxe/src/main.rs) |
| `JAXE_VIEW_THREADS` | [jaxe-gpu/src/land.rs](crates/jaxe-gpu/src/land.rs) |
| `JAXE_VRAM_MODE` | [jaxe-gpu/src/residency.rs](crates/jaxe-gpu/src/residency.rs) |
| `JAXE_VSYNC` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WAIT_ASK` | [jaxe-gpu/src/list.rs](crates/jaxe-gpu/src/list.rs) |
| `JAXE_WAIT_FORCE` | [jaxe-gpu/src/queue.rs](crates/jaxe-gpu/src/queue.rs) |
| `JAXE_WAIT_RESIDENT` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WALLS_TRACE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-hle/src/modules/dstorage.rs](crates/jaxe-hle/src/modules/dstorage.rs) |
| `JAXE_WARM_BAD` | [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-gpu/src/pipeline/known.rs](crates/jaxe-gpu/src/pipeline/known.rs) |
| `JAXE_WARM_SECONDS` | [jaxe/src/translate.rs](apps/jaxe/src/translate.rs) |
| `JAXE_WARP` | [jaxe-shader/src/emit/diff_tests.rs](crates/jaxe-shader/src/emit/diff_tests.rs) · [jaxe-shader/src/emit/host.rs](crates/jaxe-shader/src/emit/host.rs) |
| `JAXE_WATCH` | [jaxe/src/run.rs](apps/jaxe/src/run.rs) |
| `JAXE_WATER_TILE_SLOTS` | [jaxe-shader/src/emit/water_tile_slots.rs](crates/jaxe-shader/src/emit/water_tile_slots.rs) |
| `JAXE_WAVE_DEEP_SKIPS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_WAVE_DUMP` | [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_WAVE_LOCAL` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_WAVE_OWN_BITS` | [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) |
| `JAXE_WAVE_WHY` | [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_WAVE_WIDE` | [jaxe/tests/warm_bad.rs](apps/jaxe/tests/warm_bad.rs) · [jaxe-gpu/src/shader_cache.rs](crates/jaxe-gpu/src/shader_cache.rs) · [jaxe-shader/src/emit/lower.rs](crates/jaxe-shader/src/emit/lower.rs) · [jaxe-shader/src/emit/mod.rs](crates/jaxe-shader/src/emit/mod.rs) |
| `JAXE_WC_CENSUS` | [jaxe-gpu/src/census.rs](crates/jaxe-gpu/src/census.rs) |
| `JAXE_WC_KEEP_STORES` | [jaxe-gpu/src/wc.rs](crates/jaxe-gpu/src/wc.rs) |
| `JAXE_WC_NO_BACK` | [jaxe-gpu/src/wc.rs](crates/jaxe-gpu/src/wc.rs) |
| `JAXE_WC_NO_BACK_MIN_KB` | [jaxe-gpu/src/wc.rs](crates/jaxe-gpu/src/wc.rs) |
| `JAXE_WC_STATS` | [jaxe-gpu/src/wc.rs](crates/jaxe-gpu/src/wc.rs) |
| `JAXE_WIDE_BACK` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WIDE_FILLS` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WIDE_MERGE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WIDE_REFRESH` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WIDE_SPIN` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WIDE_TEXTURES` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) |
| `JAXE_WIDE_THREADS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOWS_BAR_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOWS_BAR_PERCENT` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOWS_OWN` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOW_BUDGET_MB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOW_IDLE_MS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOW_KB` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WINDOW_MAX` | [jaxe-hle/src/modules/lifecycle.rs](crates/jaxe-hle/src/modules/lifecycle.rs) |
| `JAXE_WINDOW_MODE` | [jaxe-gpu/src/host.rs](crates/jaxe-gpu/src/host.rs) · [jaxe-hle/src/modules/lifecycle.rs](crates/jaxe-hle/src/modules/lifecycle.rs) |
| `JAXE_WINDOW_TAILS` | [jaxe-gpu/src/shadow.rs](crates/jaxe-gpu/src/shadow.rs) |
| `JAXE_WRITE_SITES` | [jaxe-gpu/src/titlewrite.rs](crates/jaxe-gpu/src/titlewrite.rs) · [jaxe-loader/src/write_sites.rs](crates/jaxe-loader/src/write_sites.rs) |
| `JAXE_WRITE_SKIP` | [jaxe-gpu/src/draw.rs](crates/jaxe-gpu/src/draw.rs) |
| `JAXE_XMA_DUMP` | [jaxe-hle/src/modules/audio.rs](crates/jaxe-hle/src/modules/audio.rs) |
| `JAXE_XMA_REFERENCE` | [jaxe-formats/src/xma.rs](crates/jaxe-formats/src/xma.rs) |
| `JAXE_XMA_REFILL` | [jaxe-hle/src/modules/audio.rs](crates/jaxe-hle/src/modules/audio.rs) |
| `JAXE_XMA_STREAMS` | [jaxe-formats/src/xma.rs](crates/jaxe-formats/src/xma.rs) |
