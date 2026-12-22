## MODIFIED Requirements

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
