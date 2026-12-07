# RhinoSceneFlow macOS Implementation Plan

> Superpowers writing plans and parallel delegation coordinate the implementation and independent verification.

**Goal:** Ship the existing SceneFlow workflow as a native Apple Silicon Rhino 8 plug-in, including M5 hosts.

**Architecture:** Share the existing Core, Rhino commands, material/plant formats and Web Studio. Select platform-specific host services, workers and packaging at build time. Run geometry and image preparation locally and keep GPT Image generation on the existing cloud runner.

**Tech Stack:** RhinoCommon, Eto, .NET 8, C++17/xatlas, Python, the existing React Studio.

- [x] Build: compile the existing plugin against the installed macOS Rhino SDK with a macOS-specific project configuration, including Apple Silicon dependencies.
- [ ] Host: preserve Eto pages and commands, adapt WPF-only presentation, and exercise native panel lifecycle on Mac.
- [ ] Imaging: preserve alpha, blend modes and export pixel semantics on macOS. Verify a layered PSD with an independent decoder.
- [x] Workers: build xatlas and texture worker for arm64 and verify actual request/response fixtures.
- [ ] AI: stage macOS Python dependencies, validate loopback ChatKit and Studio, and resolve the user's existing Codex executable. Confirm model job preparation without raw credentials in logs.
- [x] Package: produce a Mac Rhino package with repeatable build and installation instructions, separating the Windows installer/update route.
- [ ] Validate: run portable regressions, then validate save/open, material/UV, plant placement, layered PSD and Web Studio in an isolated Rhino session. Exercise a cloud image job if account access is available. Report the actual host chip and Rhino version tested.

Exercise missing runtimes, paths containing spaces, alpha edges, cancellation, and Rhino document lifecycle. Native arm64 is the M5 compatibility target. Hardware acceleration requires a measured bottleneck before adding a second implementation.


## Verification on Apple M5

- macOS 27.2.1, Rhino SDK 8.21.25188.17002 and .NET SDK 8.0.428.
- The managed plug-in compiled with zero warnings and errors. Yak built a Mac-only preview and preserved both workers' execute bits. Yak emitted a package-name advisory because the package uses the product name and the assembly retains its existing name.
- Native xatlas passed the metric quad and 23,040-triangle trefoil tests. The packaged texture worker passed all four bake modes with cache, normal, dimension and digest checks.
- The complete Core suite and 574 UI text checks passed. Independent PSD decoding verified both merged and grouped emission with Hard Light. Mac raster fixtures verified straight RGBA, RGB PNG, crop origin, JPEG and input limits.
- The isolated arm64 CPython runtime passed dependency checks. Authenticated Studio HTTP and layered PSD import, board persistence and rollback, task input/restore, raster composition and ChatKit protocol fixtures passed.
- The installed Rhino application has no configured B test instance on this machine. In-process plug-in loading, Eto layout and lifecycle, actual display capture and full-scene exports remain open. The AI fixtures did not generate an image with the cloud model. The earlier Hillside Retreat raster fixture is absent from this checkout.

## Live Rhino acceptance

On the M5 test machine, Rhino 8.21 loaded the installed SceneFlow 0.23.4 preview through McNeel MCP Platform 0.4.0. The official listener accepted MCP requests on localhost. Verified 1 m/unit planar UV preparation, opening the export panel, Named View creation, two 512 × 320 layer-color PSDs, and a 512 × 320 Workbench PSD containing a native Shaded capture. Independent decoding checked layer assignment, occlusion, composite pixels and output size. Live test files are under `artifacts/macos-live`. A full interactive workflow and cloud generation remain pending.

On this machine, the standalone Rhino 8.21 Yak CLI selected the Documents library while Rhino's Package Manager used the user Library. MCP was installed through Rhino's Package Manager and the SceneFlow package was staged in the same directory. Rhino's native load-by-path returned Success.
