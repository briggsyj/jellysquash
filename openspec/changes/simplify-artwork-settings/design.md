# Design: Simplify artwork settings

## Context

v0.1.0 classifies images into shape categories (Poster, Wide, Square...) and
re-encodes in-limit backdrops only. The maintainer wants rows that match
Jellyfin's image types, a visible output format, and reporting.

## Goals / Non-Goals

Goals: one consistent process for every type; predictable, idempotent runs;
visible results. Non-goals: lowering quality to hit a size; migrating v0.1.0
settings; optimising user profile pictures.

## Decisions

### D1 Rows (`ArtworkKind`)
PrimaryVideo, PrimaryEpisode, PrimaryPerson, PrimaryMusic, Art, Backdrop,
Banner, Logo, Thumb, Disc, Box, BoxRear, Screenshot, Menu, Chapter.
Primary is split by item: Person -> PrimaryPerson; Episode -> PrimaryEpisode;
Audio, MusicAlbum, MusicArtist, MusicVideo -> PrimaryMusic; everything else ->
PrimaryVideo. Profile images are not library artwork and are not covered.

| Row | Format | Max W | Max H | Ratio | Shrink if over |
|---|---|---|---|---|---|
| PrimaryVideo | JPEG | 1000 | – | 2:3 | 200 KB |
| PrimaryEpisode | JPEG | 1280 | – | 16:9 | 150 KB |
| PrimaryPerson | JPEG | 600 | – | 2:3 | 80 KB |
| PrimaryMusic | JPEG | 1000 | – | 1:1 | 200 KB |
| Art | WebP | 800 | – | none | 150 KB |
| Backdrop | JPEG | 2560 | – | 16:9 | 500 KB |
| Banner | JPEG | 1000 | – | none | 150 KB |
| Logo | WebP | 800 | – | none | 150 KB |
| Thumb | JPEG | 1280 | – | 16:9 | 150 KB |
| Disc | WebP | 800 | – | 1:1 | 250 KB |
| Box, BoxRear | JPEG | 1000 | – | none | 300 KB |
| Screenshot, Menu | JPEG | 1280 | – | none | 200 KB |
| Chapter | JPEG | 640 | – | none | 150 KB |

Quality 70 for all. Settings are stored as an array of row objects in the
plugin XML; a missing or invalid value falls back to the row default.

### D2 Box
Both sides set: that box. One side set and a ratio: the other side is derived
(e.g. 1000 wide at 2:3 -> 1500 high). One side set and no ratio: the other has
no limit. Neither set: no size limit. Images are fitted inside, never enlarged.

### D3 Format
Target format is the row's format, except that a JPEG target becomes WebP
when the image has any pixel that is not fully opaque. WebP is lossless for
Art, Logo and Disc (and for any image that was PNG), lossy at the row quality
otherwise. PNG is lossless. Quality is never lowered.

### D4 One process
1. Fit to the box. 2. Encode in the target format at the row quality.
3. While the file is over "Shrink if over" and fewer than 3 shrink attempts
were made, scale by `sqrt(target / size) * 0.95`, never below the floor
(`Never shrink below` % of the box). The third attempt uses the floor.
The smallest result is kept; if it is still over, the outcome is OverTarget.
Work is skipped entirely when the image is within the box, already in the
target format and not over "Shrink if over".

### D5 Replace
A result replaces the original only when it is at least `Replace only if
smaller by` % smaller (default 10%), except a format change forced by a
transparency or format setting, which only needs to be no larger. Same-format
replacement is atomic and keeps the modified time (unchanged from v0.1.0).

### D6 Format change (rename)
Write `name.<newext>` through a temp file. If that name already exists, keep
the current format instead. Update every `ItemImageInfo` (or chapter
`ImagePath`) that points at the old path, save the item with
`ItemUpdateType.ImageUpdate`, then delete the old file. A crash before the
delete leaves both files; the next run sees the item points at the new file
and removes nothing else. The auto-optimise hook sees the new file is already
optimal and does nothing, so there is no loop.

### D7 Skip unchanged
`CheckedFiles` store (JSON in the plugin data folder): path -> (length,
mtime ticks, settings hash). A file whose length, mtime and the current
settings hash match is skipped without being opened. Entries are written for
files that are fine or were replaced, never for failures. Changing any row or
the floors changes the hash, so the next run checks everything.

### D8 Scheduling
"Scan artwork" default trigger: weekly, Sunday 02:00, max runtime 4 hours.
"Optimise artwork" has no trigger. If no scan report exists when the server
starts, a scan is queued once. Task descriptions state that Scan changes
nothing and that Optimise needs no scan first.

### D9 Parallelism
`ImagesAtOnce` 0 = automatic: `max(1, ProcessorCount / 2)`. Otherwise the
value, at least 1. Auto-optimise stays one image at a time.

### D10 Reporting
`ActivityStore` (JSON): totals (images optimised, bytes saved), the last 20
results, and the needs-attention map (path -> item id, item name, row,
problem) for Failed and OverTarget. A later success for the path removes it.
Both tasks and the hook record into it. Optimise also refreshes the last-scan
report from its own results. API: `GET Jellysquash/Report` (scan, totals,
recent, attention) and `GET Jellysquash/Info` (CPU cores, automatic
parallelism), admin only.

### D11 Settings page
Built with Jellyfin's own form elements so it follows the active theme.
Order: Last scan, Saved so far (with Recent activity), Needs attention
(accordion with a count), Automatic, the three steps, Performance, Artwork
limits, Advanced (accordion). Empty size boxes show the derived value or
"No limit" as a placeholder. Art, Logo and Disc show only WebP and PNG.

## Risks / Trade-offs

- Renaming files can surprise other tools that read the media folders.
  Mitigation: JPEG stays JPEG; only rows set to another format, or images with
  transparency, are renamed.
- v0.1.0 settings are lost on upgrade. Acceptable for a 0.x release; noted in
  the release notes.

## Notes from implementation

- D5: a resized image is replaced whenever it is no larger; the 10% minimum applies to same-size, same-format re-encodes.
- D6: chapter images always keep their format, so they are never renamed.
- D10: Needs attention entries whose file no longer exists are dropped when the report is read.
- New library items raise an image update in Jellyfin 12.4, so artwork found by the first library scan is optimised automatically.
