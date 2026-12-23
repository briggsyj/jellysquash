# artwork-reporting Specification

## Purpose

Shows administrators what Jellysquash has done: space saved, recent work, and images that need a different picture.

## Requirements

### Requirement: Saved so far
The Overview tab SHALL show "Library is smaller by": the space the optimised
files in the library save now against their first originals, and how many
there are, counting automatic and manual work once per file. Files that are
gone SHALL not count, and a file downloaded again SHALL count against the new
download. It SHALL also show the number of images that currently need
attention. Scan figures SHALL be labelled as the scan's estimate.

#### Scenario: Automatic and manual
- **WHEN** 3 images are optimised automatically and 5 by a manual run
- **THEN** the tile shows 8 optimised images in the library

#### Scenario: Shrunk twice
- **WHEN** a 1000 KB image is shrunk to 500 KB, then to 200 KB after lower limits
- **THEN** the library is smaller by 800 KB for it, not 1100 KB

### Requirement: Recent activity
The settings page SHALL list the last 20 images processed, with file, row,
how (automatic, Optimise task, or failed with its reason), size before and
after, and time.

#### Scenario: Failure listed
- **WHEN** an image cannot be decoded
- **THEN** it appears in Recent activity as failed with the reason

### Requirement: Needs attention
The settings page SHALL list images that failed or are still over their
target, each linking to its item, in a collapsed section whose header shows
the count. An image SHALL leave the list once it is processed successfully.

#### Scenario: Replaced artwork
- **WHEN** an over-target logo is replaced with a new image that optimises within target
- **THEN** it no longer appears under Needs attention

### Requirement: Overview tab
The plugin page SHALL have an Overview tab with Saved so far, Last optimise,
Needs attention, a "Scan and optimise" panel (scan results by artwork type,
"Scan library", "Optimise…", and progress with Cancel while a run is going),
the last "Download artwork again" result, and Recent activity; and a
Configuration tab with the settings.

#### Scenario: Run in progress
- **WHEN** a scan, optimise or download is running
- **THEN** the Overview shows its progress and a Cancel button instead of the run buttons

### Requirement: Ignore an entry
Each Needs attention entry SHALL offer "Ignore". An ignored file SHALL leave
the list, SHALL not be changed by scan, optimise, automatic optimising or
download again, and SHALL be listed as ignored with "Stop ignoring", until the
file's size or date changes.

#### Scenario: Limits lowered
- **WHEN** a file is ignored and the library is later optimised with lower limits
- **THEN** the file is unchanged

#### Scenario: New picture
- **WHEN** an ignored file is replaced by another picture
- **THEN** the new picture is processed as usual

### Requirement: Recompress by hand
Each over-target entry SHALL offer "Recompress" at a chosen width (the height
keeps the shape, never larger than now) and quality (not used for PNG). Trying
SHALL not change any file. A result over the limit SHALL show its size and
SHALL not be savable. A result within the limit SHALL be shown beside the
current picture and saved, exactly as shown, only on approval, and only while
the file is the one previewed. A saved file SHALL not be offered for download
again while it is unchanged.

#### Scenario: Still too big
- **WHEN** the result is over the limit
- **THEN** nothing is saved and the size reached is shown

#### Scenario: Approved
- **WHEN** the result is within the limit and the administrator saves it
- **THEN** the file is replaced with it and leaves Needs attention
