# Tasks

## 1. Project setup

- [ ] 1.1 Create `Jellysquash.sln`, `Jellyfin.Plugin.Jellysquash` (net10.0) and `Jellyfin.Plugin.Jellysquash.Tests` (xUnit), `.gitignore`, `.editorconfig`, `build.yaml`; verify `dotnet build` succeeds
- [ ] 1.2 Reference `Jellyfin.Controller` / `Jellyfin.Model` 12.4.0 and `SkiaSharp` 3.119.4 as compile-time only, add the post-build check that fails if any SkiaSharp binary is in the output (D2); verify `dotnet publish` output contains only `Jellyfin.Plugin.Jellysquash.dll` (plus `.pdb`/`.deps.json`)
- [ ] 1.3 Add `Plugin.cs` (GUID, name "Jellysquash", `IHasWebPages`) and `PluginServiceRegistrator.cs`; verify the build succeeds

## 2. Sizing rules

- [ ] 2.1 Implement `PluginConfiguration` with the default limits, qualities, backdrop threshold, `AutoOptimise` and `MaxParallelism`, plus range validation (D12); verify unit tests for defaults and out-of-range fallback pass
- [ ] 2.2 Implement `CategoryClassifier` (D5); verify unit tests cover every `artwork-sizing-rules` classification scenario, including the 1.2 and 0.8 boundaries
- [ ] 2.3 Implement `SizePlanner` (D6); verify unit tests for oversized poster, width-only logo, small image (never upscale), in-limit poster skip and in-limit backdrop recompress pass

## 3. Optimisation pipeline

- [ ] 3.1 Implement `ArtworkOptimiser` decode/resize/encode (D7: format sniffing, baseline 4:2:0 JPEG, lossless PNG with alpha, WebP, EXIF orientation, unsupported format skip); verify unit tests on generated images assert output format, dimensions, SOF0 marker, no APP1 segment and kept alpha
- [ ] 3.2 Implement safe replace (D8: only if smaller, backdrop threshold, temp file, flush, mtime copy, rename, cleanup on failure or cancellation, stale temp removal, `#recycle` skip); verify unit tests for larger-output skip, below-threshold skip, preserved mtime, cancelled write leaving no temp file, and second run replacing nothing
- [ ] 3.3 Add per-file debug logging and a `RunSummary` (checked / resized / skipped / failed / MB before -> after) with one info line per run; verify a unit test checks the summary text

## 4. Manual tasks

- [ ] 4.1 Implement `ArtworkEnumerator` over `ILibraryManager` (items and people, batches of 500, local images only, de-duplicated by path) (D10); verify unit tests with a mocked `ILibraryManager` cover remote URLs, `#recycle`, duplicates and the person flag
- [ ] 4.2 Implement `ScanArtworkTask` with the report (estimate by pixel ratio, real dimensions from the file, per-category totals, capped list, cancelled flag, saved JSON) (D4, D10); verify unit tests on a temp folder confirm totals, estimates, untouched files and a partial report on cancel
- [ ] 4.3 Implement `OptimiseArtworkTask` (parallelism from settings, progress, cancellation, no default triggers); verify a unit test over a temp folder of mixed images gives the expected resized, skipped and failed counts
- [ ] 4.4 Add the admin-only `GET /Jellysquash/ScanReport` controller; verify it compiles and a unit test returns the saved report

## 5. Automatic hook

- [ ] 5.1 Implement `OptimiseQueue` (de-duplicating channel, single worker) and `AutoOptimiseService` (`ItemUpdated` subscription, `ImageUpdate` flag and switch check, graceful stop) (D11); verify unit tests: an image event enqueues once, a non-image event and the switch off enqueue nothing, the handler returns immediately, and stop completes without a temp file left

## 6. Settings page and docs

- [ ] 6.1 Build `configPage.html` (all limits, qualities, threshold, auto switch, parallelism, input validation, scan report view); verify it is an embedded resource in the built DLL and the HTML has every config field
- [ ] 6.2 Write `README.md`: what it does, build commands (`dotnet publish -c Release`), install into the `jellyfin-config` volume's `plugins/Jellysquash_<version>/`, restart, first-run steps, rollback; verify the documented build command runs as written

## 7. Integration checks

- [ ] 7.1 Run the full test suite and a Release build; verify all tests pass and the output contains no SkiaSharp binaries
- [ ] 7.2 On puddle (user): install, run "Scan artwork" on a test library copy, then "Optimise artwork", then the Ray Gunn benchmark from `docs/handoff.md`; verify new-size loads are well under 1 s

## Workflow follow-up

- Archive the change once 7.2 is confirmed on puddle.
