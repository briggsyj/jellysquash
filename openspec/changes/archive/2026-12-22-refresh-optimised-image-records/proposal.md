## Why

Optimised images kept the original's date and Jellyfin's record kept the
original size (design D3 of add-artwork-optimiser). So Jellyfin's artwork
screen showed the original size, and the image tag did not change, so
browsers, apps and proxy caches kept the old, larger copy. John asked for
optimised images to get a new date so they are recognised as new.

## What Changes

- A replaced file gets a new date. Jellyfin's record gets that date and the
  new width and height, so the image tag changes and clients fetch the smaller
  file once. This replaces D3.
- Jellysquash's own record updates are marked, so the automatic optimiser
  does not queue the item again.
- Once, after updating, a hidden task corrects images optimised by earlier
  versions: any image whose file is smaller than Jellyfin's record gets its
  real size and a new date.
- The release requirement now describes the CI release from PR 10.

## Impact

ArtworkOptimiser, IArtworkRecordUpdater, LibraryRecordUpdater, SelfUpdate,
AutoOptimiseService, ImageRecordFixer, FixImageRecordsTask, StartupScan.
Every optimised image is downloaded again once by clients after the update.
