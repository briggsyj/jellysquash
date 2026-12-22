# artwork-optimisation Specification

## Purpose

Rewrites oversized artwork into smaller files without ever losing or
corrupting an image, and lets the administrator do this for the whole library
on demand.

## Requirements

### Requirement: Manual optimise task
The system SHALL provide an "Optimise artwork" task under Dashboard >
Scheduled Tasks, with no default triggers. It SHALL apply the sizing rules to
the same set of images the scan covers.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Optimise artwork" appears under Scheduled Tasks with a Run button and no triggers

#### Scenario: Run on a library
- **WHEN** the administrator runs it
- **THEN** every image with a planned change is rewritten, and every other image is left untouched

### Requirement: Replace only when smaller
The system SHALL replace an image only if the new file is smaller than the
original. For an in-limit backdrop it SHALL also require the saving to exceed
the backdrop threshold.

#### Scenario: Re-encode is larger
- **WHEN** a resized image comes out larger than the original
- **THEN** the original is kept and the image is counted as skipped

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
The system SHALL give the replaced file the original's last-modified time and
SHALL NOT update Jellyfin's stored image information, so image tags and
caches stay valid.

#### Scenario: After replacement
- **WHEN** `folder.jpg` is replaced
- **THEN** its last-modified time equals the original's

### Requirement: Idempotent
Running the optimisation again SHALL NOT re-encode images it has already
optimised.

#### Scenario: Second run
- **WHEN** the optimise task runs twice in a row on an unchanged library
- **THEN** the second run replaces no files

### Requirement: Low impact
The system SHALL process at most 2 images at a time and SHALL stop promptly
when cancelled, leaving every image either original or fully replaced.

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
