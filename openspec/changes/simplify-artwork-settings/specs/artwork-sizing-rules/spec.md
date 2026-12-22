# Spec Delta

## ADDED Requirements

### Requirement: One row per image type
The system SHALL apply settings by row, one row per Jellyfin image type, with
Primary split into Movies and series, Episodes, People and Music by the item
it belongs to. Profile images SHALL NOT be covered.

#### Scenario: Episode still
- **WHEN** an Episode has a Primary image
- **THEN** the "Primary · Episodes" row applies

#### Scenario: Person photo
- **WHEN** a Person has a Primary image
- **THEN** the "Primary · People" row applies

#### Scenario: Clear art
- **WHEN** an item has an Art image
- **THEN** the "Art" row applies

### Requirement: Row settings and defaults
Each row SHALL have a format, max width, max height, quality and "Shrink if
over" size, with defaults from design D1 and quality 70.

#### Scenario: Fresh install
- **WHEN** the plugin is installed
- **THEN** Backdrop is JPEG, 2560 wide, height empty (1440 from 16:9), quality 70, shrink if over 500 KB

### Requirement: Sizes from the ratio
An empty width or height SHALL be derived from the row's ratio, or have no
limit when the row has no fixed ratio. Images SHALL be fitted inside the box
with their own shape kept and SHALL never be enlarged.

#### Scenario: Width only, known ratio
- **WHEN** Primary · Movies, series has width 1000 and an empty height
- **THEN** the box is 1000 x 1500 and a 2000 x 3000 poster becomes 1000 x 1500

#### Scenario: Width only, no ratio
- **WHEN** Logo has width 800 and an empty height
- **THEN** a 1600 x 1200 logo becomes 800 x 600

#### Scenario: Smaller image
- **WHEN** an image is already inside its box
- **THEN** it is not enlarged

### Requirement: Output format
The image SHALL be saved in its row's format. A JPEG target SHALL become WebP
when the image has any pixel that is not fully opaque. Art, Logo and Disc
SHALL allow only WebP (lossless) or PNG.

#### Scenario: PNG logo
- **WHEN** a transparent `logo.png` is optimised with the Logo row at WebP
- **THEN** it becomes a lossless `logo.webp` with its transparency kept

#### Scenario: Transparent poster
- **WHEN** a poster PNG with transparent corners is optimised with the row at JPEG
- **THEN** it is saved as WebP, not JPEG

### Requirement: Shrink if over
When the saved file is larger than the row's "Shrink if over" size, the
system SHALL resize it smaller, at most 3 times, never below "Never shrink
below" percent (default 75) of the box. Quality SHALL NOT be lowered. The
smallest result is kept and, if still over, reported as over target.

#### Scenario: Large backdrop
- **WHEN** a 2560 x 1440 backdrop saves at 900 KB with a 500 KB target
- **THEN** it is resized to fit under 500 KB, but not below 1920 x 1080

## MODIFIED Requirements

### Requirement: Editable settings
The system SHALL let an administrator edit every row's format, size, quality
and "Shrink if over" size, and the shared settings, on the plugin's settings
page, and SHALL apply saved values to the next image processed. A stored
value out of range SHALL fall back to the row default.

#### Scenario: Change poster limit
- **WHEN** the administrator sets Primary · Movies, series to 800 wide and saves
- **THEN** the next scan and optimisation use 800 x 1200 for posters

#### Scenario: Invalid value
- **WHEN** the administrator enters a quality outside 1 to 100, or a size below 1
- **THEN** the settings page rejects the value and keeps the previous one

## REMOVED Requirements

### Requirement: Classify images by type and shape
**Reason**: Rows now follow Jellyfin image types instead of shape categories.
**Migration**: Settings are per row; see "One row per image type".

### Requirement: Default limits
**Reason**: Replaced by per-row defaults.
**Migration**: See "Row settings and defaults".

### Requirement: Fit inside the limit box without upscaling
**Reason**: Replaced by "Sizes from the ratio".
**Migration**: Same behaviour, with ratio-derived sides.

### Requirement: Skip images within limits
**Reason**: Replaced by the single process in artwork-optimisation.
**Migration**: See "Skip work that is not needed".

### Requirement: Keep the file's format
**Reason**: Each row now has an output format.
**Migration**: Set a row's format to keep files as they are.
