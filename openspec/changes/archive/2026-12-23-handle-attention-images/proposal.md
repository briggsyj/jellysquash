## Why

A picture still over its size limit at the smallest size stayed under Needs
attention, and the only way out was to choose a different image.

## What Changes

- **Ignore** an entry (failed or over target): it leaves the list and
  Jellysquash leaves the file alone until it changes. It can be undone.
- **Recompress** an over-target entry at a chosen width and quality. The result
  is shown beside the current picture when it is within the limit, and saved
  only when approved.
- Ignored and hand-recompressed files are not offered for download again.

## Impact

New admin-only endpoints under `Jellysquash/Attention`, which act only on files
listed there; decisions are kept in `jellysquash-choices.json`.
