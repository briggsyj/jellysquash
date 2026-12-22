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

### Requirement: Preserve modified time
When the format is unchanged, the system SHALL give the replaced file the
original's last-modified time and SHALL NOT update Jellyfin's stored image
information. When the format changes, Jellyfin's stored image path SHALL be
updated.

#### Scenario: After replacement
- **WHEN** `folder.jpg` is replaced as JPEG
- **THEN** its last-modified time equals the original's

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
