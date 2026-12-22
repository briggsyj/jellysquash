## MODIFIED Requirements

### Requirement: No feedback loop
The system SHALL NOT queue images because of item updates it makes itself,
and SHALL NOT re-process an image it has just written.

#### Scenario: Own write
- **WHEN** the system replaces an image and updates Jellyfin's record of it
- **THEN** the item update it raises is ignored, and the image is not queued again
