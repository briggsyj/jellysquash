# artwork-scan Specification

## Purpose

Gives the administrator a read-only report of which artwork is over the limits
and how much space and load time optimising it would save, before any file is
changed.

## Requirements

### Requirement: Manual scan task
The system SHALL provide a "Scan artwork" task, hidden from Dashboard >
Scheduled Tasks and with no triggers, that the administrator starts with
"Scan library" on the plugin page's Overview tab, with progress and Cancel
shown there.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Scan artwork" does not appear under Scheduled Tasks, and "Scan library" on the plugin page starts it

### Requirement: Artwork covered
The system SHALL examine every local image attached to a library item or
person, and the chapter images of videos, wherever they are stored. It SHALL
ignore remote image URLs and any file under a folder named `#recycle`.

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
The system SHALL report the number of images checked and needing work, their
total size and the estimated size after optimising. The report SHALL go to the
server log and be shown on the settings page. "Optimise artwork" SHALL refresh
the same report when it finishes.

#### Scenario: Report after a scan
- **WHEN** the scan finishes
- **THEN** the settings page shows images to optimise, size now and estimated saving

#### Scenario: Estimate basis
- **WHEN** an image needing a resize is reported
- **THEN** its estimated size comes from scaling its current size by the pixel ratio of target to original, capped at its current size and its "Shrink if over" size

#### Scenario: In-limit backdrops
- **WHEN** a backdrop is within its box, in its target format and under its "Shrink if over" size
- **THEN** it is not counted as needing work

#### Scenario: Dimensions read from the file
- **WHEN** Jellyfin's stored dimensions for an image differ from the file's real dimensions
- **THEN** the scan uses the file's real dimensions

### Requirement: Progress and cancellation
The scan SHALL report progress and SHALL stop promptly when cancelled,
keeping a partial report marked as cancelled.

#### Scenario: Cancelled scan
- **WHEN** the administrator cancels the scan halfway
- **THEN** it stops within a few seconds and the report is marked cancelled

### Requirement: Skip unchanged files
Scans and optimise runs SHALL skip, without opening it, a file whose size and
modified time are unchanged since it was last found fine or replaced under the
same settings. Changing any setting that affects results SHALL make the next
run check every file. Failed files SHALL be checked again.

#### Scenario: Second weekly scan
- **WHEN** a scan runs and no artwork changed since the last one
- **THEN** no image file is opened

#### Scenario: Settings changed
- **WHEN** the poster width is changed and a scan runs
- **THEN** every poster is checked again

### Requirement: Default schedule
Neither "Scan artwork" nor "Optimise artwork" SHALL have a schedule. Any
schedule saved for them, such as 0.2's weekly scan, SHALL be removed at
startup. A scan SHALL run once after install when no scan report exists.

#### Scenario: Fresh install
- **WHEN** the plugin starts for the first time
- **THEN** a scan is queued and no Jellysquash task has a trigger

#### Scenario: Update from 0.2
- **WHEN** a server that had the weekly scan trigger starts with this version
- **THEN** the trigger is removed

### Requirement: Out-of-date report
The scan report SHALL record the settings it was made with, and the page
SHALL mark it out of date when the limits change.

#### Scenario: Limits changed after a scan
- **WHEN** the administrator saves new limits after a scan
- **THEN** the Overview says the scan is out of date and Optimise asks for a new scan first
