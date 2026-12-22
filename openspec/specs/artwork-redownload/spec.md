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
