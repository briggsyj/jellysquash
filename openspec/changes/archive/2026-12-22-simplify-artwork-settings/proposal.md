# Proposal: Simplify artwork settings

## Why

The maintainer found v0.1.0 convoluted: the settings mix shape-based categories
with a backdrop-only rule, the output format is unclear, and there is no way to
see what automatic optimising did or which images need attention. Defaults
were also chosen for the web client only, while TV clients show artwork larger.

## What Changes

- **BREAKING** Settings are one row per Jellyfin image type. Primary is split by
  item kind (movies and series, episodes, people, music). Settings saved by
  v0.1.0 are not migrated; the new defaults apply.
- Each row has an output format (JPEG, WebP or PNG). Art, Logo and Disc keep
  transparency and allow only WebP (lossless) or PNG. Any other image with
  transparency is saved as WebP instead of JPEG. A format change renames the
  file and updates Jellyfin's record of it.
- Width and height may each be left empty. An empty side is worked out from the
  type's usual ratio, or has no limit when the ratio varies.
- Default quality is 70 for every row. Backdrops are capped at 2560 x 1440.
- Each row has a "Shrink if over" file size. A file over it is resized smaller,
  at most 3 times, never below "Never shrink below" (default 75%) of the max
  size. Quality is never lowered.
- The backdrop-only 20% rule is removed. One "Replace only if smaller by"
  setting (default 10%) applies to every image.
- "Images processed at the same time" is a number; empty means 1 per 2 CPU cores.
- Scans and optimise runs skip files unchanged since they were last checked
  under the same settings.
- "Scan artwork" gets a default weekly trigger: Sunday 02:00, stopping after
  4 hours. A first scan runs once after install.
- New reporting: "Saved so far" totals, "Recent activity" (last 20 images) and
  "Needs attention" (failed or over target, with a link to the item).
- The settings page is redesigned in Jellyfin's default theme, with plain,
  short descriptions. The README is rewritten with simple install steps and the
  output formats stated plainly.

## Capabilities

### New Capabilities
- `artwork-reporting`: totals, recent activity and the needs-attention list.

### Modified Capabilities
- `artwork-sizing-rules`: per-type rows, formats, ratio-derived sizes, shrink-if-over.
- `artwork-optimisation`: format conversion, shrink attempts, universal minimum saving, parallelism.
- `artwork-scan`: skip unchanged files, weekly default trigger, first scan.
- `artwork-auto-optimise`: covers picked and uploaded images; records activity.
- `plugin-distribution`: README content.

## Impact

Plugin configuration format, settings page, optimiser, enumerator (chapter
images), scheduled tasks, API (report endpoints), README. Release v0.2.0.
