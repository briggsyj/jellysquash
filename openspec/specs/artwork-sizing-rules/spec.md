# artwork-sizing-rules Specification

## Purpose

Decides, for each piece of artwork, whether it needs optimising and what size,
quality and format the optimised version should have, using limits the
administrator can edit.

## Requirements

### Requirement: Classify images by type and shape
The system SHALL assign each image a rule category from its Jellyfin image type,
using the image's aspect ratio (height / width) where the type alone does not
decide it. Aspect > 1.2 is portrait, 0.8 to 1.2 is square, < 0.8 is wide.

#### Scenario: Portrait primary
- **WHEN** a Primary image of a non-person item is 2000x3000
- **THEN** it is classified as Poster

#### Scenario: Wide primary
- **WHEN** a Primary image is 1920x1080
- **THEN** it is classified as Wide

#### Scenario: Square primary
- **WHEN** a Primary image is 1400x1400
- **THEN** it is classified as Square

#### Scenario: Person photo
- **WHEN** a Primary image belongs to a person item
- **THEN** it is classified as Person, whatever its shape

#### Scenario: Fixed-type images
- **WHEN** an image's type is Thumb, Disc, Logo, Art, Backdrop or Banner
- **THEN** it is classified as Wide, Square, Logo, Logo, Backdrop or Banner respectively

#### Scenario: Other types
- **WHEN** an image's type is Box, BoxRear, Menu or Screenshot
- **THEN** it is classified by shape, as for Primary

#### Scenario: Excluded types
- **WHEN** an image's type is Chapter or Profile
- **THEN** it is never optimised

### Requirement: Default limits
The system SHALL use these defaults until changed: Poster 1000x1500 q85;
Wide 1280x720 q85; Person 800x1200 q85; Square 1000x1000 q85; Logo 800 wide,
lossless; Backdrop 3840x2160 q80 with a 20% minimum saving; Banner 1000 wide q85.

#### Scenario: Fresh install
- **WHEN** the plugin is installed and no settings have been saved
- **THEN** the limits above apply

### Requirement: Fit inside the limit box without upscaling
The system SHALL compute the target size as the largest size that fits inside
the category's box while keeping the aspect ratio, and SHALL never make an
image larger than it is.

#### Scenario: Oversized poster
- **WHEN** a Poster is 2000x3000
- **THEN** the target size is 1000x1500

#### Scenario: Width-only limit
- **WHEN** a Logo is 1600x620
- **THEN** the target size is 800x310

#### Scenario: Small image
- **WHEN** a Poster is 680x1000
- **THEN** it is within limits and no resize is planned

### Requirement: Skip images within limits
The system SHALL plan no change for an image already within its category's
limits, except a Backdrop, which is re-compressed only if that saves more than
the backdrop saving threshold.

#### Scenario: In-limit poster
- **WHEN** a Poster is 1000x1500
- **THEN** it is skipped, without being re-encoded

#### Scenario: In-limit backdrop with a large saving
- **WHEN** a Backdrop is 3840x2160 and re-compressing at its quality makes it 30% smaller
- **THEN** it is replaced

#### Scenario: In-limit backdrop with a small saving
- **WHEN** a Backdrop is 3840x2160 and re-compressing makes it 10% smaller
- **THEN** it is left unchanged

### Requirement: Keep the file's format
The system SHALL write the optimised image in the same format as the original
file, so its file name and extension never change. JPEG output SHALL be
baseline, 4:2:0 chroma, with metadata stripped. PNG output SHALL be lossless
and keep transparency.

#### Scenario: JPEG poster
- **WHEN** an oversized `folder.jpg` is optimised
- **THEN** the result is a baseline JPEG at the category's quality, with no EXIF or other metadata

#### Scenario: PNG logo with transparency
- **WHEN** an oversized `logo.png` with an alpha channel is optimised
- **THEN** the result is a PNG at the target size and keeps its transparency

#### Scenario: Unsupported format
- **WHEN** an image is in a format the system cannot both read and write (for example GIF or SVG)
- **THEN** it is skipped and counted as skipped

### Requirement: Editable settings
The system SHALL let an administrator edit every category's limits, every
quality and the backdrop saving threshold on the plugin's settings page, and
SHALL apply saved values to the next image processed.

#### Scenario: Change poster limit
- **WHEN** the administrator sets the Poster box to 800x1200 and saves
- **THEN** the next scan and optimisation use 800x1200 for posters

#### Scenario: Invalid value
- **WHEN** the administrator enters a quality outside 1 to 100, or a size below 1
- **THEN** the settings page rejects the value and keeps the previous one
