## Why

- John wants a preset for old, low-end clients: much lower resolution and
  stronger compression, at a reasonable quality, below Mobile.
- "Download again" asks the metadata providers for an image type, so it may get
  a different image from the one the library had. Jellyfin records no source
  address for artwork. John asked to record where new artwork comes from, so
  the exact image can be downloaded again.

## What Changes

- New preset **Low-end**, first in the list, quality 60: posters 240 wide
  (360 tall), episodes and thumbs 480, people 200, backdrops 720, logos 300.
- Jellysquash adds a handler to Jellyfin's HTTP clients that notes the address
  of each image downloaded, by a SHA-256 of its bytes, in memory for 24 hours.
  When Jellysquash reads an image, a matching hash gives its address. The
  address is saved per file in `jellysquash-sources.json` in the plugin's data
  folder, and kept while the file is the one Jellysquash recorded.
- "Download again" first downloads each image from its recorded address, and
  asks the providers only for the rest or when that download fails. The last
  run's line says how many were the exact original.
- Existing artwork has no recorded address and is not matched.

## Impact

Presets, ArtworkOptimiser, ShrunkFiles, RedownloadArtworkTask, IImageRefresher,
new Sources folder (RecentDownloads, DownloadWatcher, ArtworkSources), page text.
