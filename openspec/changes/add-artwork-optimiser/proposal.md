# Proposal

## Why

Pages with many images (library grids, home rows, episode lists) load slowly on
the puddle server. Artwork lives on a NAS mounted over SMB via Tailscale. Each
small read costs about 2.7 ms, and Jellyfin's Skia decoder reads in 1 KB chunks.
So the first resize of a 1 MB poster takes about 2.2 s. Smaller files mean fewer
round trips. See `docs/handoff.md` for the full diagnosis and measurements.

## What Changes

- New Jellyfin server plugin, **Jellysquash**, built against Jellyfin **12.4**
  (latest stable, .NET 10).
- **Scan** scheduled task (manual only): reports images over the limits, their
  total size and the estimated saving. Changes nothing.
- **Optimise existing** scheduled task (manual only): resizes and re-compresses
  every image over the limits.
- **Optimise on fetch**: optimises artwork automatically as soon as Jellyfin
  downloads or saves it.
- Per-type size limits, qualities and the backdrop saving threshold, editable
  on the plugin's settings page.
- Rewrites are safe: only replaced when smaller, written atomically, original
  modified time kept, idempotent.
- Open source under the MIT licence, with a README (badges, install, settings,
  build from source).
- GitHub Actions: CI on every push and PR; pushing a `vX.Y.Z` tag publishes a
  GitHub Release with the plugin zip and updates a Jellyfin plugin repository
  manifest on GitHub Pages, so users install from Dashboard > Plugins >
  Repositories.

## Capabilities

### New Capabilities
- `artwork-sizing-rules`: classifying each image (type and shape) and deciding
  its target size, quality and format, from configurable settings.
- `artwork-scan`: the read-only report of oversized artwork.
- `artwork-optimisation`: rewriting oversized images safely, as a manual bulk
  task.
- `artwork-auto-optimise`: optimising new or changed artwork automatically.
- `plugin-distribution`: licensing, documentation, CI, releases and the
  Jellyfin plugin repository manifest.

### Modified Capabilities

None (new project).

## Impact

- New repository content: .NET 10 plugin project, unit-test project, settings
  page, build and install docs.
- Dependencies (compile-time only, not bundled): `Jellyfin.Controller` 12.4.0,
  `Jellyfin.Model` 12.4.0, `SkiaSharp` 3.119.4 (the version Jellyfin 12.4 ships).
- Runtime: rewrites artwork files on the NAS and in `/config/metadata`.
  Jellyfin's stored image dimensions are not refreshed (see design.md).
- Requires the puddle server to run Jellyfin 12.4.x.
- GitHub: Actions workflows, Releases, a `gh-pages` branch served by GitHub
  Pages (enabled once by the owner after the first release).
