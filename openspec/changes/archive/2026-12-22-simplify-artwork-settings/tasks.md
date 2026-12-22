# Tasks

## 1. Rules

- [x] 1.1 Add `ArtworkKind`, `KindClassifier` (D1) and per-row settings with defaults and fallback (`PluginConfiguration`); verify unit tests for classification and defaults
- [x] 1.2 Rewrite `SizePlanner` for ratio-derived boxes, the floor and shrink steps (D2, D4); verify unit tests for width-only, height-only, no-ratio, never-enlarge and the floor

## 2. Optimiser

- [x] 2.1 Target format with transparency check, lossless WebP for Art/Logo/Disc and ex-PNG (D3); verify unit tests on generated images
- [x] 2.2 Shrink-if-over loop (max 3 attempts) and universal minimum saving (D4, D5); verify unit tests for over-target, minimum saving and idempotent second run
- [x] 2.3 Format change with rename and record update, collision skip (D6); verify unit tests with a fake record updater

## 3. Library and runs

- [x] 3.1 Enumerator: item kind, item id/name, chapter images; record updater for images and chapters
- [x] 3.2 `CheckedFiles` store and settings hash (D7); verify unit tests for skip, settings change and failures not stored
- [x] 3.3 Parallelism setting (D9); verify unit test for automatic value

## 4. Tasks and reporting

- [x] 4.1 Weekly Sunday 02:00 trigger with 4-hour limit, first scan on start, task descriptions (D8)
- [x] 4.2 `ActivityStore`: totals, recent 20, needs attention (D10); Optimise refreshes the scan report; verify unit tests
- [x] 4.3 API: `Report` and `Info` endpoints, admin only; verify tests

## 5. Settings page and docs

- [x] 5.1 Rewrite `configPage.html` to the approved design (D11); verify the embedded-page test and a browser smoke test with stubbed API
- [x] 5.2 Rewrite README (install steps, formats, tasks, settings); verify build commands as written

## 6. Verify and release

- [x] 6.1 Full test suite and Release build; no SkiaSharp binaries in output
- [x] 6.2 Real Jellyfin 12.4 server: install, scan, optimise, PNG logo to WebP, upload, picked image, report endpoints
- [x]§6.3 PR, CI green, merge; tag `v0.2.0` (maintainer)
