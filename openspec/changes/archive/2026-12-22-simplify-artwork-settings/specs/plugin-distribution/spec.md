# Spec Delta

## MODIFIED Requirements

### Requirement: README
The repository SHALL have a `README.md` with badges, a short description,
simple install steps using the repository URL, a plain statement of the
output formats, how the scan and optimise tasks and automatic optimising work,
the settings, how to build from source, and how to contribute.

#### Scenario: New user installs
- **WHEN** a Jellyfin admin follows the README's install steps
- **THEN** they can add the repository, install Jellysquash and find its tasks and settings

#### Scenario: Output format
- **WHEN** a reader wants to know what format files end up in
- **THEN** the README states that JPEG stays JPEG and PNG becomes WebP by default, and that transparency is never lost
