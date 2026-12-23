<p align="center"><img src="images/banner.jpg" alt="Jellysquash banner: an orange jellyfish, sharp on the left half and low resolution on the right" width="100%"></p>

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

To optimise existing artwork, press **Optimise** on **Dashboard → Plugins → Jellysquash**.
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

A replaced image gets a new date, and Jellyfin's record of it gets that date and the new size.
Its address changes, so browsers, apps and caching proxies fetch the smaller file once.

## Scan, optimise and download again

Everything runs from **Dashboard → Plugins → Jellysquash → Overview**, with progress and a
Cancel button there. Nothing is listed under Scheduled tasks and nothing runs on a schedule.

- **Scan library:** shows how much artwork is over the limits and the space you would save,
  by artwork type. Changes nothing. It runs once after install.
- **Optimise:** replaces artwork over the limits with smaller copies, after a confirmation
  with the scan's numbers. This can't be undone. If the limits changed since the last scan,
  it asks you to scan first.
- **Download again:** after you move to larger limits, Jellysquash scans the library and
  offers to download artwork it shrank below them again. Text metadata is not changed. Only
  artwork in Jellyfin's metadata folder is downloaded again; artwork stored next to your media
  files is left alone.
  - **The exact original** is downloaded when Jellysquash knows its address. From 0.4,
    Jellysquash notes the address of every image Jellyfin downloads and saves it for that
    file in `jellysquash-sources.json` in the plugin's data folder (next to its other
    records, under Jellyfin's `plugins` folder).
  - **Otherwise the metadata providers are asked**, which may give a different image. This
    covers artwork from before 0.4, artwork whose address no longer works, and uploads. Artwork shrunk before 0.3 has no record of its original size, so
  images sitting exactly at an old limit are counted as an estimate.

Runs skip files that have not changed since they were last checked, so later runs are quick.

**Needs attention** lists artwork that could not be read, or is still over its size limit at
the smallest size allowed. For an oversized picture you can:

- **Recompress:** choose a width and quality and try it. If the result is within the limit you
  see it beside the current picture, and it is saved only when you approve it. It can't be
  undone. The new copy is made from the file now in use.
- **Ignore:** Jellysquash stops listing it and leaves it alone until the picture changes.
  **Stop ignoring** brings it back.

A picture you ignored or recompressed by hand is never downloaded again over your choice.

## Profile pictures

**Overview** lists users whose profile picture is over 100 KB, or is not a JPEG, PNG or WebP.
A JPEG or WebP of about 300 × 300 is plenty. Jellysquash only tells you: it never changes a
profile picture.

## Settings

**Configuration** tab:

- **Preset:** Low-end, Mobile, 1080p, 1440p or 4K sets every row's size, quality and "Shrink if over".
  **4K is the default**, because it removes the least detail. Sizes allow for apps that show
  artwork large, such as Kodi. Change any value and the preset shows **Custom**. Picking a
  preset or resetting asks first when you have custom values. **Low-end** is for old, slow
  devices: much smaller images at quality 60.
- **Artwork limits**, one row per Jellyfin image type. An empty width or height follows the
  image's shape. Saving lower limits asks whether to optimise the library now or only use
  them for new artwork.
- **Automatic** (on): optimises new artwork as Jellyfin saves it, including images picked
  under **Edit images** and uploads.
- **Images at once.** Empty means 1 image per 2 CPU cores.

Preset values (width and "Shrink if over"; quality 60 for Low-end, 70 for the rest):

| Artwork | Low-end | Mobile | 1080p | 1440p | 4K (default) |
|---|---|---|---|---|---|
| Primary · Movies, series | 240 · 20 KB | 600 · 100 KB | 800 · 150 KB | 1000 · 200 KB | 1400 · 390 KB |
| Primary · Episodes | 480 · 35 KB | 960 · 100 KB | 1280 · 150 KB | 1280 · 150 KB | 1920 · 340 KB |
| Primary · People | 200 · 15 KB | 400 · 50 KB | 500 · 60 KB | 600 · 80 KB | 800 · 140 KB |
| Primary · Music | 300 · 30 KB | 600 · 100 KB | 800 · 150 KB | 1000 · 200 KB | 1400 · 390 KB |
| Art (WebP) | 300 · 30 KB | 500 · 80 KB | 600 · 100 KB | 800 · 150 KB | 1000 · 230 KB |
| Backdrop | 720 · 55 KB | 1280 · 200 KB | 1920 · 350 KB | 2560 · 500 KB | 3840 · 1100 KB |
| Banner | 400 · 35 KB | 760 · 80 KB | 1000 · 150 KB | 1000 · 150 KB | 1500 · 340 KB |
| Logo (WebP) | 300 · 35 KB | 500 · 80 KB | 600 · 100 KB | 800 · 150 KB | 1200 · 340 KB |
| Thumb | 480 · 35 KB | 960 · 100 KB | 1280 · 150 KB | 1280 · 150 KB | 1920 · 340 KB |
| Disc (WebP) | 300 · 35 KB | 500 · 120 KB | 600 · 180 KB | 800 · 250 KB | 1000 · 390 KB |
| Box, BoxRear | 240 · 25 KB | 600 · 150 KB | 800 · 220 KB | 1000 · 300 KB | 1400 · 590 KB |
| Screenshot, Menu | 480 · 40 KB | 960 · 120 KB | 1280 · 200 KB | 1280 · 200 KB | 1920 · 450 KB |
| Chapter | 320 · 25 KB | 480 · 80 KB | 640 · 150 KB | 640 · 150 KB | 960 · 280 KB |

JPEG is used unless a row says otherwise. Profile pictures and anything in a `#recycle` folder are
never touched. Chapter images keep their format.

**Advanced:** "Never shrink below (%)" (75) and "Replace only if smaller by (%)" (10).

Each run logs one summary line in the Jellyfin log; per-file results are logged at debug level.

## Upgrading to 0.3.2

Earlier versions kept the original date, so Jellyfin still listed the original size and
clients kept the larger copy. Once after updating, Jellysquash gives those images their real
size and a new date. Clients then download each one again, once.

## Upgrading from 0.2

0.2's default limits are exactly the 1440p preset. If you never changed them, they move to
4K on update; custom values are kept. The weekly scan schedule is removed.

## Upgrading from 0.1

Settings from 0.1 are not carried over: you start with the defaults above.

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

**From CI (also how Claude releases).** Start the **Release Plugin** workflow on `main` with a
version. It builds and tests first, then publishes the release at that commit and carries on
as in step 3. It refuses a tag that already exists:
```bash
gh api -X POST repos/briggsyj/jellysquash/actions/workflows/release.yml/dispatches \
  -f ref=main -f 'inputs[version]=0.3.1' -f 'inputs[notes]=- What changed'
```

Running the workflow without a version only builds the zip and publishes nothing. Never move or reuse a
tag, and never edit `gh-pages` by hand. If a release fails, fix it and release a new patch version.

## Licence

[MIT](LICENSE) © 2026 briggsyj. Jellysquash is an independent project, not affiliated with
or endorsed by the Jellyfin project.
