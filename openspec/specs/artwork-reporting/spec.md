# artwork-reporting Specification

## Purpose

Shows administrators what Jellysquash has done: space saved, recent work, and images that need a different picture.

## Requirements

### Requirement: Saved so far
The settings page SHALL show running totals since install of images
optimised and space saved, counting automatic and manual work, and the number
of images that currently need attention.

#### Scenario: Automatic and manual
- **WHEN** 3 images are optimised automatically and 5 by a manual run
- **THEN** "Images optimised" shows 8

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
