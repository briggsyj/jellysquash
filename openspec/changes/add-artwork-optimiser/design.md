# Design

## Context

See `proposal.md` (Why) and `docs/handoff.md` (diagnosis). The constraints that
shape the design, checked against the Jellyfin `v12.4` source:

- Jellyfin 12.4 targets `net10.0` and ships SkiaSharp 3.119.4
  (`Directory.Packages.props`).
- `ILibraryManager.ItemUpdated` (`EventHandler<ItemChangeEventArgs>`) is raised
  in `LibraryManager.UpdateItemsAsync`, after `RunMetadataSavers` ->
  `UpdateImagesAsync`. By then the new image file is on disk and its
  `ItemImageInfo` (Path, Type, DateModified, Width, Height, BlurHash) is
  recorded. `ItemChangeEventArgs.UpdateReason` is a flags enum;
  `ItemUpdateType.ImageUpdate = 4`. The handler runs synchronously on
  Jellyfin's thread.
- `LibraryManager` refreshes an image's stored info only when Width/Height
  are 0, BlurHash is empty, or the file's mtime differs from DateModified by
  more than 1 s (`LibraryManager.cs` ~L2536-2543).
- Plugins register services via `IPluginServiceRegistrator`; scheduled tasks
  are `IScheduledTask` (Name, Key, Description, Category, ExecuteAsync,
  GetDefaultTriggers).

## Goals / Non-Goals

**Goals:**
- Logic that decides what to do with an image is pure and unit-testable with
  no Jellyfin runtime.
- A single optimisation pipeline shared by the manual task and the automatic
  hook.

**Non-Goals:**
- Replacing or wrapping Jellyfin's `IImageEncoder`.
- Clearing Jellyfin's resized-image cache.
- Changing image formats or file names (for example PNG poster to JPEG).

## Decisions

### D1. Project layout
- `Jellyfin.Plugin.Jellysquash/` (net10.0 class library) with:
  - `Configuration/PluginConfiguration.cs` + `Configuration/configPage.html`
    (embedded resource).
  - `Rules/`: `ImageCategory`, `CategoryClassifier`, `SizingRule`,
    `SizePlanner`. Pure logic, no Jellyfin types except `ImageType`.
  - `Imaging/ArtworkOptimiser.cs`: decode, resize, encode, safe replace
    (SkiaSharp + file system).
  - `Library/ArtworkEnumerator.cs`: yields `(BaseItem, ItemImageInfo)` from
    `ILibraryManager`.
  - `Tasks/ScanArtworkTask.cs`, `Tasks/OptimiseArtworkTask.cs`.
  - `AutoOptimise/AutoOptimiseService.cs` (`IHostedService`) +
    `AutoOptimise/OptimiseQueue.cs`.
  - `Plugin.cs`, `PluginServiceRegistrator.cs`.
- `Jellyfin.Plugin.Jellysquash.Tests/` (xUnit).
- `build.yaml` (plugin metadata: name, GUID, owner, overview, category,
  targetAbi), `README.md`, `LICENSE`, `images/logo.png`.
- `.github/workflows/ci.yml`, `.github/workflows/release.yml`.
- `scripts/package.py` (build zip + meta.json + MD5),
  `scripts/update_manifest.py` (merge a version into manifest.json), with
  tests in `scripts/tests/`.

### D2. Dependencies are compile-time only
`Jellyfin.Controller` and `Jellyfin.Model` 12.4.0 with
`ExcludeAssets="runtime"`; `SkiaSharp` 3.119.4 with `ExcludeAssets="runtime"`
and no native assets package. The build output is a single
`Jellyfin.Plugin.Jellysquash.dll`; a post-build check fails the build if any
`SkiaSharp*.dll` or `libSkiaSharp*` lands in the output.
*Alternative:* bundling SkiaSharp. Rejected: it would clash with the copy
Jellyfin has loaded.

### D3. Preserve mtime, do not update image info
After replacement the file gets the original's mtime. Jellyfin's stored
DateModified then still matches the file (within 1 s), so it does not
re-read the image, image tags do not change, browser and Souin caches stay
valid, and no item update is raised (which also rules out a feedback loop).
*Trade-off:* stored Width/Height keep the original dimensions (D9).
*Alternative:* call `UpdateToRepositoryAsync` with new dims. Rejected by the
user; it also changes tags and raises `ItemUpdated` again.

### D4. Always read real dimensions from the file
Because of D3, stored Width/Height can be stale, so every decision uses the
file's real dimensions from `SKCodec` (header only, a few small reads).
Stored dims are never trusted. This is also what makes re-runs idempotent.

### D5. Classification (pure)
`CategoryClassifier.Classify(ImageType type, bool isPerson, int w, int h)`:

| Type | Category |
|---|---|
| Primary (person item) | Person |
| Primary, Box, BoxRear, Menu, Screenshot | by aspect h/w: > 1.2 Poster, 0.8 to 1.2 Square, < 0.8 Wide |
| Thumb | Wide |
| Disc | Square |
| Logo, Art | Logo |
| Backdrop | Backdrop |
| Banner | Banner |
| Chapter, Profile | Excluded |

`isPerson` means the item is a `MediaBrowser.Controller.Entities.Person`.

### D6. Sizing (pure)
`SizePlanner.Plan(rule, w, h)` -> `Skip | Resize(tw, th) | Recompress`.
Scale = min(maxW / w, maxH / h, 1), with a missing max height meaning no
height limit. Target = round(w * scale), round(h * scale), each at least 1.
Scale = 1 gives `Skip`, or `Recompress` for Backdrop. A `Recompress` is kept
only if the saving is over the threshold (checked after encoding).

### D7. Encoding and format
- Format is sniffed from the file's content (`SKCodec.EncodedFormat`), not its
  extension. JPEG -> JPEG, PNG -> PNG, WebP -> WebP. Anything else is
  skipped.
- JPEG: `SKJpegEncoderOptions(quality, SKJpegEncoderDownsample.Downsample420,
  SKJpegEncoderAlphaOption.Ignore)`. Skia's encoder writes baseline JPEG and
  copies no EXIF or ICC metadata from the source.
- PNG: `SKPngEncoderOptions` default (lossless), keeps alpha.
- WebP: lossy at the category quality.
- Resample with `SKSamplingOptions(SKCubicResampler.Mitchell)`.
- A JPEG logo or clear art uses the Logo quality setting (default 85).
- EXIF orientation: decode with `SKCodec` and apply its origin, so the
  rewritten file, which has no orientation tag, displays the same way.

### D8. Safe replace
1. Read the whole original into memory with one large read (cheap over SMB:
   48 ms per MB in the handoff), then decode from memory.
2. Encode to memory and compare sizes. Not smaller (or under the backdrop
   threshold) gives skip, with nothing written.
3. Write to `.<name>.jellysquash.tmp` in the same folder, flush to disk.
4. Set the temp file's mtime to the original's, then `File.Move(tmp, path,
   overwrite: true)` (a rename on the same SMB share).
5. On any exception or cancellation, delete the temp file.

Enumeration ignores `*.jellysquash.tmp` and deletes stale ones it finds next
to an image it processes. Files under any path segment `#recycle` are
skipped.

### D9. Stale stored dimensions
Jellyfin keeps the pre-optimisation Width/Height. The aspect ratio is
unchanged (we never crop), so grid layout (`PrimaryImageAspectRatio`) stays
correct. The only effect is when a client asks for a size between the new and
old dimensions: Jellyfin then upscales slightly instead of serving the
original. Client grid sizes are well below the limits, so this is accepted.
Running Jellyfin's "Refresh metadata" on an item refreshes them if ever
needed.

### D10. Manual tasks
Both tasks use `ArtworkEnumerator`, which queries
`ILibraryManager.GetItemList(new InternalItemsQuery { Recursive = true,
IsVirtualItem = false })`, plus people (`IncludeItemTypes = Person`). It pages
in batches of 500 by `StartIndex`/`Limit` to bound memory, and yields each
local `ItemImageInfo`, de-duplicated by path (shared artwork, such as a
series poster reused by seasons, is processed once). Work runs through
`Parallel.ForEachAsync` with `MaxDegreeOfParallelism = 2` and the task's
cancellation token. Progress = items done / total item count. Category
`Jellysquash`. `GetDefaultTriggers()` returns an empty list.

Scan report: kept in memory as `ScanReport` (time, cancelled flag, totals,
per-category totals, list capped at 2,000 entries, largest first) and saved
as `jellysquash-scan.json` in the plugin's data folder. The settings page
fetches it through a small authenticated controller
(`GET /Jellysquash/ScanReport`, admin only).

### D11. Automatic hook
`AutoOptimiseService : IHostedService` subscribes to
`ILibraryManager.ItemUpdated` on start and unsubscribes on stop. Handler:
if the switch is on and `UpdateReason.HasFlag(ImageUpdate)`, enqueue the
item's local image paths (with type and person flag) into an unbounded
`Channel<T>`, de-duplicated by a `ConcurrentDictionary<string, byte>` of
pending paths, and return. A single background loop processes the queue
through the same `ArtworkOptimiser`. On stop it cancels the loop and awaits
it; the current image finishes or rolls back per D8.
Loop safety: D3 means our writes raise no event; D4/D6 mean a re-queued,
already-optimised image is skipped without being re-encoded.
*Alternative:* hooking image savers/providers. Rejected: not a public
extension point in 12.4, and `ItemUpdated` already covers download, manual
upload and refresh.

### D12. Configuration
`PluginConfiguration : BasePluginConfiguration` with, per category, `MaxWidth`,
`MaxHeight` (0 = no limit, used for Logo and Banner), `Quality`; plus
`BackdropMinSavingPercent` (20), `AutoOptimise` (true),
`MaxParallelism` (2, range 1-2). Values are validated on load (out of range
gives default) and on the page (HTML `min`/`max` and a JS check before
save). The page uses Jellyfin's standard `ApiClient.getPluginConfiguration` /
`updatePluginConfiguration` pattern.

### D13. Versioning and ABI
The git tag is the only source of the version: `v1.2.3` is passed to
`dotnet publish -p:Version=1.2.3.0`. Local builds default to `0.0.0.1`.
`targetAbi` is `12.4.0.0` (Jellyfin accepts a plugin when targetAbi <= the
server version), kept in `build.yaml` and bumped when moving to a new
Jellyfin minor.

### D14. Packaging
`scripts/package.py` zips `Jellyfin.Plugin.Jellysquash.dll` and a
`meta.json` (guid, name, version, targetAbi, owner, overview, category,
changelog, timestamp, imageUrl) into `jellysquash_<version>.zip`, and prints
its MD5. Jellyfin's installer checks the MD5 against the manifest's
`checksum`.

### D15. Workflows
- `ci.yml`: on push and pull_request; `actions/setup-dotnet` 10.0.x,
  `dotnet build -c Release`, `dotnet test`, script tests, package step and the
  no-SkiaSharp check. Uploads the zip as a build artefact.
- `release.yml`: on tags matching `v*`; validates `^v\d+\.\d+\.\d+$`
  (else fails before publishing), runs the CI steps, creates the GitHub
  Release with `gh release create` (zip attached, MD5 in notes, notes
  generated from commits), then checks out `gh-pages` (creating it as an
  orphan branch on first run), runs `update_manifest.py`, and commits and
  pushes `manifest.json`. Permissions: `contents: write` only.
- Third-party actions are limited to official `actions/*`.

### D16. Manifest on `gh-pages`
`gh-pages` holds only `manifest.json` and a small `index.html` pointing at the
README. Pages serves it with "Deploy from a branch", `gh-pages`, `/ (root)`.
`update_manifest.py` (Python stdlib only) loads the manifest (or starts one
plugin entry from `build.yaml`), replaces any existing entry with the same
version, inserts the new one, sorts newest first and writes it out.
*Alternatives:* `jprm` (may not support net10.0 yet, extra dependency);
Pages deployed from Actions (each deploy replaces the site, so the full
manifest must be rebuilt every time).

## Risks / Trade-offs

- [SkiaSharp API differences between 2.x and 3.x] -> Build against 3.119.4
  only; compile and run the unit tests against the same version.
- [Skia's JPEG encoder may write progressive or keep metadata in some build]
  -> A unit test encodes a JPEG with EXIF and asserts the output has an SOF0
  marker (baseline) and no APP1 segment.
- [A rename over SMB is not guaranteed atomic on every NAS] -> The temp file
  is complete and flushed before the rename, so the worst case is the
  original or the new file, never a partial one.
- [NAS goes away mid-run] -> Each image is independent; failures are counted
  and the run continues or is cancelled; the temp file is cleaned up.
- [Jellyfin holds an open handle on the image while resizing it] -> On Linux,
  a rename replaces the directory entry; open readers keep the old content.
  Failures are retried on the next run.
- [CPU load during big runs] -> Parallelism capped at 2; runs are manual.
- [Stale stored dimensions] -> See D9.
- [Pages not yet enabled on first release] -> The release still succeeds;
  the README and release notes say to enable Pages once.
- [Bad manifest breaks installs for everyone] -> The script validates the JSON
  shape and the workflow fails before pushing if validation fails; old
  versions are kept, so a fix is a re-run.
- [Users with PNG posters gain less] -> Accepted; changing format would mean
  renaming files and updating Jellyfin's image info (non-goal).

## Migration Plan

1. In Jellyfin, add `https://briggsyj.github.io/jellysquash/manifest.json`
   under Dashboard > Plugins > Repositories, install Jellysquash from the
   catalogue, restart. (Manual alternative: unzip the release into
   `<jellyfin-config>/plugins/Jellysquash_<version>/`.)
2. Run "Scan artwork" and check the report.
3. Back up a few NAS folders, or run on a test library first.
4. Run "Optimise artwork".
5. Benchmark with the Ray Gunn script in the handoff (target well under 1 s).

Rollback: uninstall from Dashboard > Plugins (or delete the plugin folder),
restart. Optimised images
stay optimised; restore originals from the NAS snapshot or re-download them
with "Replace existing images".

## Open Questions

None.
