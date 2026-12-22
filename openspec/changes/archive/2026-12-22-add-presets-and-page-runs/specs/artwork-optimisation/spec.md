## MODIFIED Requirements

### Requirement: Manual optimise task
The system SHALL provide an "Optimise artwork" task, hidden from Dashboard >
Scheduled Tasks and with no triggers, started only from the plugin page after
a confirmation that gives the last scan's count and saving and says it can't
be undone. It SHALL apply the sizing rules to the same set of images the scan
covers.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Optimise artwork" does not appear under Scheduled Tasks

#### Scenario: Start from the page
- **WHEN** the administrator presses "Optimise 312 images…" after an up-to-date scan
- **THEN** a confirmation names the 312 images and the saving, and Optimise starts only after "Optimise"

#### Scenario: Run on a library
- **WHEN** the administrator runs it
- **THEN** every image with a planned change is rewritten, and every other image is left untouched
