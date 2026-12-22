## Decisions

**D1. Presets.** Width and KB per row for Mobile, 1080p, 1440p and 4K, all at
quality 70 (John). Sizes allow for clients that show art large, such as Kodi:
a poster about fills the screen height, a backdrop fills the screen. Presets
cover the artwork table only; formats are not changed. 4K is the default
because it removes the least detail (John). 0.2's defaults equal 1440p
exactly, so a settings file at version 0 whose rows all match 1440p moves to
4K once; `ConfigVersion` records that it ran.

**D2. Runs from the page only.** The three tasks implement
`IConfigurableScheduledTask.IsHidden`, so Jellyfin leaves them out of
Scheduled Tasks (tested on 12.4) while `ITaskManager` can still queue and
cancel them. The page calls `POST Jellysquash/Run/{Scan|Optimise|Redownload}`
(409 while one runs) and `DELETE Jellysquash/Run`, and polls
`GET Jellysquash/Report` for progress. At startup any saved trigger on these
tasks is removed.

**D3. Out-of-date scan.** A scan report stores a hash of every rule. The
report says `ScanUpToDate` only when it matches the current settings; the
Optimise button asks for a new scan otherwise.

**D4. Shrunk records.** `jellysquash-shrunk.json` maps each shrunk file to
its original and current size. Files shrunk by 0.1 or 0.2 have no record: a
scan records an *estimated* entry for an image sitting exactly at a known
preset limit. An image is a candidate when the current limits allow at least
5% more width than it has (from the original size, or the limit when
unknown), its file is in Jellyfin's metadata folder, and no earlier download
for the same or a larger limit found nothing new.

**D5. Download again.** For each item, one at a time, Jellyfin refreshes the
chosen image types with `MetadataRefreshMode.None` and
`ImageRefreshMode.FullRefresh` plus `ReplaceImages`. A file that changed or
left the item counts as replaced and its new images are optimised at once; an
unchanged one counts as kept and is not offered again for those limits.
Artwork next to the media files is left alone, because Jellyfin reads it back
from there and it may be the user's own. Jellyfin doesn't record where an
image came from, so hand-picked or uploaded art in the metadata folder may be
replaced; the confirmation says so.
