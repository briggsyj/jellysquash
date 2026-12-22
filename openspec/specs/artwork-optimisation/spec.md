# artwork-optimisation Specification

## Purpose

Rewrites oversized artwork into smaller files without ever losing or
corrupting an image, and lets the administrator do this for the whole library
on demand.

## Requirements

### Requirement: Manual optimise task
The system SHALL provide an "Optimise artwork" task, hidden from Dashboard >
Scheduled Tasks and with no triggers, started only from the plugin page after
a confirmation that gives the last scan's count and saving and says it can't
be undone. It SHALL apply the sizing rules to the same set of images the scan
covers.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Optimise artwork" does not appear under Scheduled Tasks

#### Scenario: Start from the page
- **WHEN** the administrator presses "Optimise 312 images…" after an up-to-date scan
- **THEN** a confirmation names the 312 images and the saving, and Optimise starts only after "Optimise"

#### Scenario: Run on a library
- **WHEN** the administrator runs it
- **THEN** every image with a planned change is rewritten, and every other image is left untouched

### Requirement: Replace only when smaller
The system SHALL replace an image re-encoded at the same size and format only
when the new file is at least "Replace only if smaller by" percent (default
10) smaller than the original. A resized image, or a format change required by
transparency or the row's format, SHALL only need to be no larger than the
original.

#### Scenario: Re-encode is larger
- **WHEN** a resized image comes out larger than the original
- **THEN** the original is kept and the image is counted as skipped

#### Scenario: Re-encode saves too little
- **WHEN** a re-encoded image is 5% smaller
- **THEN** the original is kept

### Requirement: Atomic replacement
The system SHALL write the new image to a temporary file in the same folder
and then rename it over the original, so the original path always holds a
complete image. Temporary files SHALL be removed on failure or cancellation.

#### Scenario: Failure mid-write
- **WHEN** writing the new file fails (disk full, NAS dropped)
- **THEN** the original file is unchanged and no temporary file is left behind

#### Scenario: Leftover temp files
- **WHEN** a temporary file from an interrupted earlier run is found
- **THEN** it is deleted and never treated as artwork

### Requirement: Idempotent
Running the optimisation again SHALL NOT re-encode images it has already
optimised.

#### Scenario: Second run
- **WHEN** the optimise task runs twice in a row on an unchanged library
- **THEN** the second run replaces no files

### Requirement: Low impact
The system SHALL stop promptly when cancelled, leaving every image either
original or fully replaced.

#### Scenario: Cancel during a run
- **WHEN** the administrator cancels the task
- **THEN** it stops within a few seconds with no half-written image

### Requirement: Failures do not stop the run
A failure on one image SHALL be logged and counted, and processing SHALL
continue with the next image.

#### Scenario: Corrupt image
- **WHEN** an image cannot be decoded
- **THEN** it is left unchanged, counted as failed, and the run continues

### Requirement: Logging
The system SHALL log one line per image at debug level (path, category,
action, sizes) and a summary at info level when a run ends: checked, resized,
skipped, failed, and MB before and after.

#### Scenario: Summary line
- **WHEN** a run ends, completed or cancelled
- **THEN** the log has one info line with checked, resized, skipped, failed and MB before -> after

### Requirement: Skip work that is not needed
The system SHALL leave an image untouched when it is inside its box, already
in its target format and not over its "Shrink if over" size.

#### Scenario: Optimised poster
- **WHEN** a 1000 x 1500 JPEG poster of 180 KB is checked
- **THEN** it is not rewritten

### Requirement: Format change renames safely
When the format changes, the system SHALL write the new file beside the old
one, point Jellyfin's record at it, and only then delete the old file. If a
file with the new name already exists, the format SHALL be kept instead.

#### Scenario: Crash before delete
- **WHEN** the server stops after the new file is recorded but before the old file is deleted
- **THEN** both files exist, Jellyfin uses the new one, and no artwork is lost

### Requirement: Configurable parallelism
Manual runs SHALL process "Images processed at the same time" images in
parallel. Empty SHALL mean 1 per 2 CPU cores, at least 1.

#### Scenario: Automatic on 8 cores
- **WHEN** the setting is empty and Jellyfin sees 8 cores
- **THEN** 4 images are processed at the same time

### Requirement: Update Jellyfin's image record
After replacing an image, the system SHALL give the file a new last-modified
time and SHALL update Jellyfin's stored image information with that time and
the new width and height. When the format changes, the stored path SHALL also
be updated. If the record cannot be updated after an in-place replace, the
system SHALL log a warning and keep the optimised file.

#### Scenario: After replacement
- **WHEN** a 2000x3000 `folder.jpg` is replaced by a 1000x1500 JPEG
- **THEN** Jellyfin lists it as 1000x1500 with a new date, and its image tag changes

#### Scenario: Format change
- **WHEN** `logo.png` is replaced by `logo.webp`
- **THEN** Jellyfin's record points at `logo.webp` with the new date and size

### Requirement: Correct records from earlier versions
Once after updating, the system SHALL check every library image whose stored
width and height are known. When the file is smaller than the stored size, it
SHALL give the file a new last-modified time and update the stored date, width
and height. Other images SHALL be left alone.

#### Scenario: Image optimised by 0.3.0
- **WHEN** Jellyfin lists a poster as 2000x3000 but the file is 872x1308
- **THEN** after the update Jellyfin lists it as 872x1308 with a new date

#### Scenario: Runs once
- **WHEN** the correction has finished once
- **THEN** it does not run again after a restart
