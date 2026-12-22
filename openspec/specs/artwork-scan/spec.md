# artwork-scan Specification

## Purpose

Gives the administrator a read-only report of which artwork is over the limits
and how much space and load time optimising it would save, before any file is
changed.

## Requirements

### Requirement: Manual scan task
The system SHALL provide a "Scan artwork" task under Dashboard > Scheduled
Tasks, with no default triggers, that the administrator runs on demand.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Scan artwork" appears under Scheduled Tasks with a Run button and no triggers

### Requirement: Artwork covered
The system SHALL examine every local image attached to a library item or
person, wherever it is stored (next to the media or in Jellyfin's metadata
folder). It SHALL ignore remote image URLs and any file under a folder named
`#recycle`.

#### Scenario: Images in both locations
- **WHEN** a movie has `folder.jpg` next to its media and a person has a photo in `/config/metadata`
- **THEN** both are examined

#### Scenario: Recycle bin
- **WHEN** an image path contains a `#recycle` folder
- **THEN** it is not examined

#### Scenario: Missing file
- **WHEN** an item lists an image whose file no longer exists
- **THEN** it is counted as failed and the scan continues

### Requirement: Scan makes no changes
The scan SHALL NOT modify, create or delete any image file or library data.

#### Scenario: Scan run
- **WHEN** the scan completes
- **THEN** every image file has the same content and modified time as before

### Requirement: Scan report
The system SHALL report the number of images checked and over the limits,
their total size, and the estimated size after optimisation, both overall and
per category, plus the list of images over the limits with their current size
and dimensions. The report SHALL go to the server log and be viewable on the
plugin's settings page.

#### Scenario: Report after a scan
- **WHEN** the scan finishes
- **THEN** the settings page shows the time of the scan, the counts, MB now and estimated MB after, and the list of oversized images

#### Scenario: Estimate basis
- **WHEN** an oversized image is reported
- **THEN** its estimated size comes from scaling its current size by the pixel ratio of target to original, capped at its current size

#### Scenario: In-limit backdrops
- **WHEN** a backdrop is within its limits
- **THEN** it is not counted as oversized, because its saving is only known after re-encoding

#### Scenario: Dimensions read from the file
- **WHEN** Jellyfin's stored dimensions for an image differ from the file's real dimensions
- **THEN** the scan uses the file's real dimensions

### Requirement: Progress and cancellation
The scan SHALL report progress and SHALL stop promptly when cancelled,
keeping a partial report marked as cancelled.

#### Scenario: Cancelled scan
- **WHEN** the administrator cancels the scan halfway
- **THEN** it stops within a few seconds and the report is marked cancelled
