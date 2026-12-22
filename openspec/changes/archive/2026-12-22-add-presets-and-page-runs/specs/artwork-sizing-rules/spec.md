## MODIFIED Requirements

### Requirement: Row settings and defaults
Each row SHALL have a format, max width, max height, quality and "Shrink if
over" size. The defaults SHALL be the 4K preset, with quality 70.

#### Scenario: Fresh install
- **WHEN** the plugin is installed
- **THEN** Backdrop is JPEG, 3840 wide, height empty (2160 from 16:9), quality 70, shrink if over 1100 KB

## ADDED Requirements

### Requirement: Presets
The Configuration tab SHALL offer presets Mobile, 1080p, 1440p and 4K that
set every row's max width, max height (empty), quality and "Shrink if over",
leaving formats as they are. It SHALL show "Custom" when the values match no
preset, and SHALL ask before a preset or "Reset to defaults" replaces custom
values.

#### Scenario: Custom values
- **WHEN** the administrator changes one row's value
- **THEN** the preset shows Custom

#### Scenario: Custom to a preset
- **WHEN** the values are Custom and the administrator picks 1080p
- **THEN** a confirmation asks before the values are replaced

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
