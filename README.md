<p align="center"><img src="images/logo.png" alt="Jellysquash logo: a squashed orange jellyfish" width="200"></p>

# Jellysquash

[![CI](https://github.com/briggsyj/jellysquash/actions/workflows/ci.yml/badge.svg)](https://github.com/briggsyj/jellysquash/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/briggsyj/jellysquash?sort=semver)](https://github.com/briggsyj/jellysquash/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/briggsyj/jellysquash/total)](https://github.com/briggsyj/jellysquash/releases)
[![Jellyfin 12.4](https://img.shields.io/badge/Jellyfin-12.4-555)](https://jellyfin.org)
[![Licence: MIT](https://img.shields.io/github/license/briggsyj/jellysquash)](LICENSE)

A [Jellyfin](https://jellyfin.org) server plugin that shrinks oversized artwork so pages
with many images (library grids, home rows, episode lists) load fast.

Jellyfin resizes artwork on demand, and reads each original in small chunks. When artwork
lives on a network share, every chunk is a round trip, so a 1 MB poster can take over two
seconds the first time each size is requested. Jellysquash caps artwork at sensible sizes
and re-compresses it: fewer bytes, fewer round trips, faster pages.
([Background and measurements](docs/handoff.md).)

## Features

- **Scan artwork:** lists images over the limits, their size now and the estimated
  saving. Changes nothing.
- **Optimise artwork:** resizes and re-compresses every image over the limits.
- **Optimise new artwork automatically:** as soon as Jellyfin downloads or saves artwork.
- **Safe:** files are only replaced when the result is smaller, written to a temporary file
  first and renamed into place, and keep their name, format and modified time. Images are
  never enlarged or cropped. Re-running does nothing to images already optimised.
- **Gentle:** at most 2 images at a time; cancel any time from the dashboard.

## Default limits

| Artwork | Max size | Quality |
|---|---|---|
| Posters (portrait) | 1000 × 1500 | 85 |
| Episode stills, thumbs (wide) | 1280 × 720 | 85 |
| Person photos | 800 × 1200 | 85 |
| Square (album, disc art) | 1000 × 1000 | 85 |
| Logos, clear art | 800 wide | lossless PNG |
| Backdrops | 3840 × 2160 | 80, and in-limit backdrops only if it saves over 20% |
| Banners | 1000 wide | 85 |

Primary and similar images are sorted by shape: portrait (height/width > 1.2),
square (0.8 to 1.2) or wide (< 0.8). Every value can be changed on the settings page.
JPEG output is baseline with 4:2:0 chroma and no metadata. PNG and WebP stay PNG and WebP.
Chapter images and user profile pictures are never touched, nor anything in a
Synology `#recycle` folder.

## Install

Requires Jellyfin **12.4** or later.

1. In Jellyfin, go to **Dashboard → Plugins → Repositories** and add:
   - Name: `Jellysquash`
   - URL: `https://briggsyj.github.io/jellysquash/manifest.json`
2. Go to **Catalogue**, find **Jellysquash**, install it.
3. Restart Jellyfin.

<details>
<summary>Manual install</summary>

Download `jellysquash_<version>.zip` from the
[latest release](https://github.com/briggsyj/jellysquash/releases/latest), unzip it into
`plugins/Jellysquash_<version>/` inside Jellyfin's **data** folder, and restart Jellyfin.
That is `/config/plugins/` in the official Docker image and `/var/lib/jellyfin/plugins/`
for Linux packages.
</details>

## First run

1. Back up your artwork, or try a copy of a few library folders first.
2. **Dashboard → Scheduled Tasks → Jellysquash → Scan artwork → Run.** The report appears
   on the plugin's settings page (**Dashboard → Plugins → Jellysquash**) and in the server log.
3. Adjust limits if needed, then run **Optimise artwork**.
4. New artwork is optimised automatically (switch this off on the settings page).

> **Note:** automatic optimisation is on from the moment the plugin is installed. Any
> artwork Jellyfin adds or replaces after that, including during the next library scan, is
> optimised straight away. Turn it off on the settings page first if you want to review a
> scan before anything changes.

Per-image results are logged at debug level; each run logs one summary line at info level:
`checked / resized / skipped / failed, MB before -> after`.

### Good to know

- Jellyfin keeps the old width and height it recorded for each image (modified times are
  preserved so image caches stay valid). Shapes don't change, so layouts are unaffected.
  **Refresh metadata** on an item updates them if you ever need it.
- Already-cached resized copies stay in Jellyfin's image cache until it is cleared.

## Uninstall

**Dashboard → Plugins → Jellysquash → Uninstall**, then restart. Optimised images stay
optimised; restore originals from a backup or snapshot, or re-download them with
**Refresh metadata → Replace existing images**.

## Build from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Python 3.

```bash
dotnet test
```

```bash
dotnet publish Jellyfin.Plugin.Jellysquash -c Release -o artifacts/publish
```

```bash
python3 scripts/package.py --version 0.0.0.1 --bin artifacts/publish --out artifacts/dist
```

The zip in `artifacts/dist` installs like a release (see manual install). Jellyfin and
SkiaSharp are compile-time references only: the build fails if a SkiaSharp binary would be
shipped, because Jellyfin provides its own.

## Contributing

Issues and pull requests are welcome. Planned changes are written up with
[OpenSpec](https://github.com/Fission-AI/OpenSpec) in [`openspec/`](openspec/): propose a
change there for anything bigger than a fix. CI must pass (`dotnet test` and
`python3 -m unittest discover -s scripts/tests`).

### Releasing (maintainers)

1. Push a tag `vX.Y.Z` on `main`. The release workflow builds the plugin, publishes a GitHub
   Release with the zip and its MD5, and adds the version to `manifest.json` on `gh-pages`.
2. First release only: **Settings → Pages → Deploy from a branch → `gh-pages` / root.**

## Licence

[MIT](LICENSE) © 2026 briggsyj. Jellysquash is an independent project, not affiliated with
or endorsed by the Jellyfin project.
