# Handoff: Jellyfin Artwork Optimiser plugin

> Original handoff, kept for reference. Decisions made since:
> - Target: latest stable Jellyfin (12.4, .NET 10, SkiaSharp 3.119.4).
> - Preserve original file modified time (not update image info).
> - Project uses OpenSpec; see `openspec/`.

## 1. Goal

Build a Jellyfin server plugin that shrinks oversized artwork so pages with many
images (library grids, home rows, episode lists) load fast. Three features:

1. **Scan** (manual trigger): count and list images that exceed the limits, with
   total size and estimated saving. No changes made.
2. **Optimise existing** (manual trigger): resize/re-compress all images that
   exceed the limits.
3. **Optimise on fetch** (automatic): when Jellyfin downloads or saves new
   artwork, optimise it straight away.

## 2. Why: the diagnosed problem

Environment:
- Jellyfin runs in Docker on an Intel NUC ("puddle", Ubuntu, 500 GB disk, too
  small to keep artwork locally long term).
- Media lives on a Synology NAS, mounted over SMB 3.1.1 **via Tailscale** at
  `/mnt/FilmAndTV` (host) -> `/FilmAndTV` (container).
- Jellyfin's "Save artwork into media folders" is on, so artwork sits next to the
  media on the NAS (`folder.jpg`, `backdrop.jpg`, `landscape.jpg`, `logo.png`).
- Caddy + Souin cache in front of Jellyfin (cache hits ~40 ms; not the problem).

Measurements (same 2000x3000, 962 KB baseline JPEG poster, Jellyfin idle):

| Test | Result |
|---|---|
| Serve original, no resize | 0.28 s |
| Resize poster stored on NAS (new size each time) | ~2.2-2.4 s, every time |
| Resize poster stored in Jellyfin's local metadata folder | ~0.16-0.21 s |
| `dd` read of the NAS file, 4 KB blocks, direct I/O | 635 ms |
| `dd` read of the NAS file, 1 MB blocks, direct I/O | 48 ms |
| `ls` folder / `stat` / `cat` file from inside container | 67 / 5 / 53 ms |

Conclusion: small reads over the SMB/Tailscale mount cost ~2.7 ms each
(round trip). Jellyfin's decoder reads the file in tiny chunks, so a ~1 MB
image = ~1000 round trips = ~2.5 s per new resized size.

### Confirmed in Jellyfin source (`jellyfin/jellyfin` master)

- `src/Jellyfin.Drawing.Skia/SkiaEncoder.cs`
  - `Decode(...)` calls `SKBitmap.Decode(NormalizePath(path))`, i.e. Skia opens
    and reads the file by path itself.
  - Image dimensions use `SKCodec.Create(path)` (a second open/read).
- Skia's JPEG source manager defaults to a **1024-byte read buffer**
  (`SkJpegSourceMgr::Make(SkStream*, size_t bufferSize = 1024)`).
- `src/Jellyfin.Drawing/ImageProcessor.cs` caches each resized output in
  `cache/images/resized-images`, keyed by image path + DateModified + options.
  So the cost is paid once per new requested size, which is why it shows up as
  "the odd slow load".

**Fix strategy:** fewer bytes = fewer round trips. Cap dimensions and
re-compress; a 2000x3000 poster -> 1000x1500 is roughly 4x fewer bytes.

## 3. Rules per image type

Fit inside a max box, keep aspect ratio, **never upscale**. Images already within
limits are skipped.

**Grid images** (speed matters most):

| Jellyfin image type | Max box | Quality | Format |
|---|---|---|---|
| Primary, portrait (movie/series poster) | 1000x1500 | 85 | JPEG |
| Primary, 16:9 (episode still) / Thumb / Landscape | 1280x720 | 85 | JPEG |
| Primary for people (person photos) | 800x1200 | 85 | JPEG |
| Square (album art, disc art) | 1000x1000 | 85 | keep original format |
| Logo / Clearart (PNG, transparency) | 800 wide | n/a | **stay PNG** (lossless) |

**Backdrops** (shown one at a time, full screen):

| Type | Max box | Quality | Notes |
|---|---|---|---|
| Backdrop / Fanart | 3840x2160 | 80 | If already within 4K, only rewrite when saving is > 20% |
| Banner | 1000 wide | 85 | |

Shape detection: use Jellyfin's `ImageType` first; for types that vary
(e.g. Primary), classify by actual aspect ratio: portrait (h/w > 1.2), square
(0.8-1.2), wide (< 0.8).

All limits, qualities and the backdrop saving threshold must be **editable on
the plugin's settings page**, with the defaults above.

## 4. Scope (assumed; user didn't object)

- All artwork: next to media on the NAS **and** Jellyfin's own metadata folder
  (`/config/metadata`).
- Skip Synology `#recycle` folders.

## 5. Behaviour requirements

- **Output:** baseline (non-progressive) JPEG, metadata stripped, 4:2:0 chroma.
  PNGs with alpha stay PNG.
- **Only replace if smaller** than the original (and for in-limit backdrops,
  smaller by more than the threshold).
- **Atomic write:** write to a temp file in the same folder, then rename over the
  original. Never leave a half-written image.
- **Preserve the original modified time** (so Jellyfin's DateModified/image tags
  don't change and caches stay valid). Decide during design whether instead to
  update the item's image info (DateModified/Width/Height) via the library
  manager; document the choice.
- **Idempotent:** re-running must not re-encode already-optimised images
  (within-limits check makes this natural). Must not trigger itself in a loop
  (the auto-optimise hook must ignore changes it caused).
- **Low impact:** process sequentially or with small parallelism (1-2) and
  honour cancellation, so scans don't starve playback.
- **Logging:** per-file result at debug level; summary at info level
  (checked / resized / skipped / failed / MB before -> after).

## 6. Suggested technical design (verify against the target version)

- **Image library:** use SkiaSharp, which Jellyfin already ships. Reference it
  as a compile-time dependency only; do **not** bundle a different SkiaSharp
  version in the plugin output.
- **Features 1 & 2:** implement as two `IScheduledTask`s (they appear under
  Dashboard -> Scheduled Tasks with "Run" buttons and progress bars), with no
  default triggers. Scan writes a report (count, MB, estimated saving, list) to
  the log and/or the plugin settings page.
- **Feature 3:** subscribe to the library manager's item-updated event and act on
  image updates (e.g. `ILibraryManager.ItemUpdated` with an
  `ItemUpdateType.ImageUpdate` reason; confirm the exact API in the target
  version). Queue affected images to a background worker. Alternative hook
  points to evaluate: image provider/saver events.
- **Config:** `BasePluginConfiguration` subclass + embedded HTML settings page.
- **Do not** override `IImageEncoder`. It's possible (plugins register DI services
  after core in `ApplicationHost`), but it's unofficial and fragile across
  upgrades. Not needed for this approach.
- Use `ItemImageInfo` (Type, Path, Width, Height, DateModified) to enumerate
  images per item via the library manager, rather than walking the filesystem
  blindly, so the image type is known.

## 7. Open items for the new session

1. **Jellyfin server version on puddle is still unknown.** Ask the user
   (Dashboard -> About). Build against that exact version's NuGet packages
   (`Jellyfin.Controller`, `Jellyfin.Model`) and target framework.
   Note: Jellyfin master is 13.0.0-dev with SkiaSharp 3.119.4; a 10.11.x server
   will differ.
2. Confirm the auto-optimise event hook in that version's source.
3. Decide preserve-mtime vs update-image-info (section 5).

## 8. Test plan

- Unit-test the sizing rules (portrait / wide / square / PNG-alpha / backdrop
  thresholds / never upscale).
- Integration test on a copy of a few NAS folders first.
- Benchmark before/after with Ray Gunn (item `662bfdcb7b3f581f7b4633837e3c6ad7`,
  folder `/FilmAndTV/Movies/Ray Gunn (2026)`), using a fresh size each run:

  ```bash
  ID='662bfdcb7b3f581f7b4633837e3c6ad7'
  for r in 1 2 3; do
    H=$((300 + RANDOM % 300))
    docker exec jellyfin curl -s -o /dev/null -w "round $r: %{time_total}s\n" \
      "http://localhost:8096/Items/$ID/Images/Primary?fillHeight=$H&fillWidth=200&quality=96"
  done
  ```
  Before: ~2.2 s per new size. Target: well under 1 s.

## 9. Delivery

- Build on the user's machine (puddle or Mac) with the .NET SDK; provide exact
  build commands and install steps (copy to Jellyfin's `plugins/` folder in the
  `jellyfin-config` volume, restart).
- Optionally publish as a plugin repository manifest later.

## 10. Reference: existing stop-gap script

`optimise-artwork.sh` (ImageMagick, run on the host against `/mnt/FilmAndTV`)
already implements a simpler version of features 1-2: dry run by default,
portrait cap 1500 tall, landscape cap 1920 wide, quality 85, only replace if
smaller, keeps mtime via `touch -r`, skips `#recycle`. Use its logic as a
reference; the plugin adds per-type rules, PNG handling, settings and the
automatic hook.
