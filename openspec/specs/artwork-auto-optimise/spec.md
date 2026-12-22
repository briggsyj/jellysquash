# artwork-auto-optimise Specification

## Purpose

Keeps the library optimised without manual runs, by optimising artwork as soon
as Jellyfin downloads or saves it.

## Requirements

### Requirement: Optimise new artwork automatically
When Jellyfin saves an image to an item, from a metadata refresh, an image
picked under Edit images, or an upload, the system SHALL queue that item's
images and optimise them in the background with the same rules as the manual
task, and SHALL record the results in the activity report.

#### Scenario: New poster downloaded
- **WHEN** a metadata refresh saves a new 2000x3000 `folder.jpg` for a movie
- **THEN** shortly afterwards the file is 1000x1500 and appears in Recent activity

#### Scenario: Uploaded backdrop
- **WHEN** an administrator uploads a 5120x2880 backdrop
- **THEN** shortly afterwards it is 2560x1440 or smaller

#### Scenario: Unchanged images on the same item
- **WHEN** an item's image update includes images that need no work
- **THEN** those images are not rewritten

### Requirement: Setting to turn it off
The settings page SHALL have an "Optimise new artwork automatically" switch,
on by default. When off, image changes SHALL be ignored.

#### Scenario: Switched off
- **WHEN** the switch is off and a new poster is downloaded
- **THEN** the poster is left as downloaded

### Requirement: No feedback loop
The system SHALL NOT queue images because of item updates it makes itself,
and SHALL NOT re-process an image it has just written.

#### Scenario: Own write
- **WHEN** the system replaces an image and updates Jellyfin's record of it
- **THEN** the item update it raises is ignored, and the image is not queued again

### Requirement: Does not block Jellyfin
Queuing SHALL return immediately, so library scans and metadata refreshes are
not slowed. The queue SHALL drop duplicate entries for the same image and be
processed one image at a time.

#### Scenario: Bulk refresh
- **WHEN** a full library refresh changes images on 5,000 items
- **THEN** the refresh is not delayed and each image is processed once, in order

#### Scenario: Server shutdown
- **WHEN** Jellyfin shuts down with images still queued
- **THEN** the worker stops without leaving half-written images, and unprocessed images remain for the next manual run
