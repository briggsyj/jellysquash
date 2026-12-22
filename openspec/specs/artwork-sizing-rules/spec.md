# artwork-sizing-rules Specification

## Purpose

Decides, for each piece of artwork, whether it needs optimising and what size,
quality and format the optimised version should have, using limits the
administrator can edit.

## Requirements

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
over" size. The defaults SHALL be the 4K preset, with quality 70.

#### Scenario: Fresh install
- **WHEN** the plugin is installed
- **THEN** Backdrop is JPEG, 3840 wide, height empty (2160 from 16:9), quality 70, shrink if over 1100 KB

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

### Requirement: Presets
The Configuration tab SHALL offer presets Low-end, Mobile, 1080p, 1440p and 4K
that set every row's max width, max height (empty), quality and "Shrink if
over", leaving formats as they are. Low-end SHALL use quality 60 and the others
70. It SHALL show "Custom" when the values match no preset, and SHALL ask
before a preset or "Reset to defaults" replaces custom values.

#### Scenario: Custom values
- **WHEN** the administrator changes one row's value
- **THEN** the preset shows Custom

#### Scenario: Custom to a preset
- **WHEN** the values are Custom and the administrator picks 1080p
- **THEN** a confirmation asks before the values are replaced

#### Scenario: Low-end
- **WHEN** the administrator picks Low-end
- **THEN** posters are limited to 240 wide (360 tall) and backdrops to 720 wide, at quality 60

### Requirement: Moving 0.2 defaults to 4K
Settings saved by 0.2 or earlier whose rows all equal the 1440p preset SHALL
move to the 4K preset once. Any other values SHALL be kept.

#### Scenario: Untouched defaults
- **WHEN** a 0.2 server with default limits updates
- **THEN** its limits become the 4K preset and stay as chosen afterwards

### Requirement: Saving lower limits
When saved limits are lower than before, the page SHALL ask "Save and
optimise library", "Save only" or "Cancel", and say that optimising can't be
undone.

#### Scenario: Lower preset
- **WHEN** the administrator moves from 4K to 1080p and presses Save
- **THEN** the three choices appear, and only "Save and optimise library" starts Optimise
