# Spec Delta

## ADDED Requirements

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

## MODIFIED Requirements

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

### Requirement: Preserve modified time
When the format is unchanged, the system SHALL give the replaced file the
original's last-modified time and SHALL NOT update Jellyfin's stored image
information. When the format changes, Jellyfin's stored image path SHALL be
updated.

#### Scenario: After replacement
- **WHEN** `folder.jpg` is replaced as JPEG
- **THEN** its last-modified time equals the original's

### Requirement: Low impact
The system SHALL stop promptly when cancelled, leaving every image either
original or fully replaced.

#### Scenario: Cancel during a run
- **WHEN** the administrator cancels the task
- **THEN** it stops within a few seconds with no half-written image
