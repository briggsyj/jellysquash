## Why

The settings page was one long column, Optimise could be started from
Scheduled Tasks without any warning, and there was no quick way to match the
limits to the screens people watch on. Moving to larger limits could not bring
back detail that had already been removed.

## What Changes

- The settings page gets two tabs: **Overview** (what has happened, scan and
  optimise, progress, needs attention, recent activity) and **Configuration**
  (presets, artwork limits, automatic, images at once, advanced).
- Presets Mobile, 1080p, 1440p and 4K set every row's size, quality and
  "Shrink if over". 4K is the new default. "Custom" shows once any value
  differs. Untouched 0.2 defaults (the 1440p preset) move to 4K once.
- Scan, Optimise and the new "Download artwork again" are hidden from
  Scheduled Tasks and run only from the plugin page, with progress and Cancel
  there. The weekly scan schedule is removed, including saved schedules.
- Confirmations at every destructive step: custom values to a preset, reset,
  saving lower limits (Save and optimise library / Save only / Cancel), and
  Optimise (with the scan's numbers). The scan is marked out of date when the
  limits change.
- Jellysquash records each image's original size when it shrinks it. After a
  move to larger limits it offers to download shrunk artwork again from the
  metadata providers (images in Jellyfin's metadata folder only), then
  optimises the new copies.

## Impact

- Code: Rules/Presets, PluginConfiguration (ConfigVersion, Migrate, Matches,
  SettingsHash), Reporting/ShrunkFiles, Reporting/RedownloadReport,
  Library/IImageRefresher, Library/RedownloadScope, Tasks/RedownloadArtworkTask,
  hidden tasks, StartupScan, JellysquashController (Run, Stop, report fields),
  configPage.html.
- Defaults change to the 4K preset.
