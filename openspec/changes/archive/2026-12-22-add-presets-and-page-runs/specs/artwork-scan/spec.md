## MODIFIED Requirements

### Requirement: Manual scan task
The system SHALL provide a "Scan artwork" task, hidden from Dashboard >
Scheduled Tasks and with no triggers, that the administrator starts with
"Scan library" on the plugin page's Overview tab, with progress and Cancel
shown there.

#### Scenario: Task listed
- **WHEN** the plugin is installed
- **THEN** "Scan artwork" does not appear under Scheduled Tasks, and "Scan library" on the plugin page starts it

### Requirement: Default schedule
Neither "Scan artwork" nor "Optimise artwork" SHALL have a schedule. Any
schedule saved for them, such as 0.2's weekly scan, SHALL be removed at
startup. A scan SHALL run once after install when no scan report exists.

#### Scenario: Fresh install
- **WHEN** the plugin starts for the first time
- **THEN** a scan is queued and no Jellysquash task has a trigger

#### Scenario: Update from 0.2
- **WHEN** a server that had the weekly scan trigger starts with this version
- **THEN** the trigger is removed

## ADDED Requirements

### Requirement: Out-of-date report
The scan report SHALL record the settings it was made with, and the page
SHALL mark it out of date when the limits change.

#### Scenario: Limits changed after a scan
- **WHEN** the administrator saves new limits after a scan
- **THEN** the Overview says the scan is out of date and Optimise asks for a new scan first
