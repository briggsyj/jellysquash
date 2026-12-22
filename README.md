<p align="center"><img src="images/logo.png" alt="Jellysquash logo: an orange jellyfish" width="200"></p>

# Jellysquash

[![CI](https://github.com/briggsyj/jellysquash/actions/workflows/ci.yml/badge.svg)](https://github.com/briggsyj/jellysquash/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/briggsyj/jellysquash?sort=semver)](https://github.com/briggsyj/jellysquash/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/briggsyj/jellysquash/total)](https://github.com/briggsyj/jellysquash/releases)
[![Jellyfin 12.4](https://img.shields.io/badge/Jellyfin-12.4-555)](https://jellyfin.org)
[![Licence: MIT](https://img.shields.io/github/license/briggsyj/jellysquash)](LICENSE)

A [Jellyfin](https://jellyfin.org) plugin that makes artwork smaller so pages load faster.

Big artwork makes library grids, home rows and episode lists slow, most of all when it sits
on a network share. Jellysquash resizes posters, backdrops, logos and other artwork to
sensible sizes and saves them compactly. ([Background and measurements](docs/handoff.md).)

## Install

Needs Jellyfin **12.4** or later.

1. Go to **Dashboard → Plugins → Repositories → +** and add
   `https://briggsyj.github.io/jellysquash/manifest.json` (any name).
2. Go to **Catalogue**, open **Jellysquash** and install it.
3. Restart Jellyfin.

That's it. New artwork is now optimised as Jellyfin saves it, and a first scan runs on its
own to show how much existing artwork can be saved.

To optimise existing artwork, run **Dashboard → Scheduled tasks → Optimise artwork**.
Back up your artwork first if you want to be able to go back.

<details>
<summary>Manual install</summary>

Download `jellysquash_<version>.zip` from the
[latest release](https://github.com/briggsyj/jellysquash/releases/latest), unzip it into
`plugins/Jellysquash_<version>/` in Jellyfin's data folder (`/config/plugins/` in the
official Docker image, `/var/lib/jellyfin/plugins/` for Linux packages) and restart.
</details>

## Output formats

- **JPEG stays JPEG.** Photos and other non-transparent artwork are saved as JPEG
  (baseline, no metadata).
- **PNG becomes WebP.** Logos, clear art and disc art are saved as lossless WebP by default,
  so transparency is kept. You can pick PNG instead.
- **Transparent images are never saved as JPEG.** A transparent image in a JPEG row is saved
  as WebP.

When the format changes, the file is renamed (for example `logo.png` → `logo.webp`) and
Jellyfin is updated to use the new file before the old one is deleted. Every row's format
can be changed on the settings page.

## How it works

Every image goes through the same three steps:

1. **Resize.** The image is resized to fit its max width and height. Its shape is kept and it
   is never enlarged.
2. **Compress.** It is saved in its row's format and quality (70 by default).
3. **Shrink further.** If the file is still over its "Shrink if over" size, it is resized
   smaller, up to 3 times, but never below 75% of its max size. Quality is never lowered.

The original is only replaced when the new file is smaller. An image already within its
limits, in its format and under its size is left alone.

## Tasks

Both are under **Dashboard → Scheduled tasks → Jellysquash**.

- **Scan artwork:** lists artwork over the limits and the space it would save. Changes
  nothing. Runs weekly on Sunday at 02:00 and stops after 4 hours.
- **Optimise artwork:** finds and fixes artwork over the limits in one pass. No scan needed
  first. Has no schedule; run it when you like.

Both skip files that have not changed since they were last checked, so later runs are quick.
Changing a setting makes the next run check the affected artwork again.

## Settings

**Dashboard → Plugins → Jellysquash** shows the last scan, images that need attention (with
a link to the item so you can pick a different image), space saved so far and recent
activity. Below that:

- **Optimise new artwork automatically** (on). Covers images from metadata downloads, images
  picked under **Edit images**, and uploads.
- **Images processed at the same time.** Empty means 1 image per 2 CPU cores.
- **Artwork limits**, one row per Jellyfin image type. An empty width or height follows the
  image's shape.

| Artwork | Format | Max size | Shrink if over |
|---|---|---|---|
| Primary · Movies, series | JPEG | 1000 × 1500 | 200 KB |
| Primary · Episodes | JPEG | 1280 × 720 | 150 KB |
| Primary · People | JPEG | 600 × 900 | 80 KB |
| Primary · Music | JPEG | 1000 × 1000 | 200 KB |
| Art | WebP | 800 wide | 150 KB |
| Backdrop | JPEG | 2560 × 1440 | 500 KB |
| Banner | JPEG | 1000 wide | 150 KB |
| Logo | WebP | 800 wide | 150 KB |
| Thumb | JPEG | 1280 × 720 | 150 KB |
| Disc | WebP | 800 × 800 | 250 KB |
| Box, BoxRear | JPEG | 1000 wide | 300 KB |
| Screenshot, Menu | JPEG | 1280 wide | 200 KB |
| Chapter | JPEG | 640 wide | 150 KB |

Quality is 70 for every row. User profile pictures and anything in a `#recycle` folder are
never touched. Chapter images keep their format.

**Advanced:** "Never shrink below (%)" (75) and "Replace only if smaller by (%)" (10).

Each run logs one summary line in the Jellyfin log; per-file results are logged at debug level.

## Upgrading from 0.1

Settings from 0.1 are not carried over: 0.2 starts with the defaults above.

## Uninstall

**Dashboard → Plugins → Jellysquash → Uninstall**, then restart. Optimised images stay
optimised; restore originals from a backup, or re-download them with **Refresh metadata →
Replace existing images**.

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

Releases start when a **GitHub Release is published**. Don't push tags with git.

1. Merge the release commit to `main` and wait for CI to pass.
2. Publish a release, either in the GitHub UI (**Releases → Draft a new release**) or with the API:
   ```bash
   gh api repos/briggsyj/jellysquash/releases \
     -f tag_name=0.3.0.0 -f target_commitish=main \
     -f name=0.3.0.0 -f body="- What changed" -F prerelease=false
   ```
   This creates the tag on GitHub's side. The tag can be `X.Y.Z.W` or `vX.Y.Z`. An `-rc.N`
   suffix is dropped from the plugin version.
3. The **Release Plugin** workflow attaches the zip, its `.md5sum` and `meta.json` to the
   release. For a non-pre-release, it then adds the version to `manifest.json` on `gh-pages`.
   The release notes become the changelog. If the notes are empty, the commit subjects since
   the previous tag are used.

Running the workflow by hand only builds the zip and publishes nothing. Never move or reuse a
tag, and never edit `gh-pages` by hand. If a release fails, fix it and release a new patch version.

## Licence

[MIT](LICENSE) © 2026 briggsyj. Jellysquash is an independent project, not affiliated with
or endorsed by the Jellyfin project.
