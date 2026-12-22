# artwork-redownload Specification

## Purpose

Lets a move to larger limits bring back artwork Jellysquash shrank, by downloading it again from the metadata providers.

## Requirements

### Requirement: Remember shrunk images
The system SHALL record each image's original size when it shrinks it. For
images shrunk before this version, a scan SHALL record an estimate for any
image sitting exactly at a known preset limit.

#### Scenario: Shrunk at 1080p
- **WHEN** a 3840 x 2160 backdrop is shrunk to 1920 x 1080
- **THEN** its original size 3840 x 2160 is recorded

### Requirement: Offer to download again
After larger limits are saved, the page SHALL scan the library and, when
images in Jellyfin's metadata folder are smaller than the new limits allow,
offer to download them again, with the count per artwork type, how many are
estimates, and a warning that hand-picked or uploaded art may be replaced.
"Not now" SHALL leave a reminder on the Overview tab.

#### Scenario: 1080p to 4K
- **WHEN** the administrator saves 4K after 1080p
- **THEN** a scan runs and a dialog offers to download the shrunk images again

### Requirement: Download artwork again
"Download artwork again" SHALL be hidden from Scheduled Tasks, run one item at
a time, refresh only the affected image types without changing text metadata,
optimise the new copies to the current limits, and report how many were
replaced, kept (nothing new from the provider) and failed. Artwork stored next
to the media files SHALL be left alone. An image kept for given limits SHALL
not be offered again for the same limits.

#### Scenario: Provider has nothing new
- **WHEN** the provider returns no other image
- **THEN** the image is kept, counted as kept, and not offered again

### Requirement: Record where artwork came from
The system SHALL note the web address of each image Jellyfin downloads, and
SHALL save it for the image file whose bytes match, in the plugin's data
folder. The address SHALL stay with the file through optimising and format
changes, and SHALL no longer be used once the file is replaced by anything
else. Existing artwork SHALL not be matched.

#### Scenario: New poster
- **WHEN** Jellyfin downloads a poster from TMDB and saves it
- **THEN** its address is saved for that file

#### Scenario: Replaced by an upload
- **WHEN** the administrator uploads a different image over a recorded one
- **THEN** the recorded address is no longer used for it

### Requirement: Exact original first
"Download artwork again" SHALL download each image from its recorded address
first, and ask the providers only for images with no address or whose download
fails. Its report SHALL say how many replaced images were the exact original.

#### Scenario: Exact original
- **WHEN** a shrunk backdrop has a recorded address
- **THEN** it is downloaded from that address, the providers are not asked for it, and it counts as the exact original

#### Scenario: Address gone
- **WHEN** the recorded address no longer works
- **THEN** the providers are asked instead
