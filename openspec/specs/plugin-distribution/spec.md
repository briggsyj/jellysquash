# plugin-distribution Specification

## Purpose

Makes Jellysquash an open-source project that anyone can install from a
Jellyfin plugin repository, with releases built and published automatically
from GitHub.

## Requirements

### Requirement: MIT licence
The repository SHALL contain a `LICENSE` file with the MIT licence text and the
line "Copyright (c) 2026 briggsyj".

#### Scenario: Licence present
- **WHEN** someone views the repository
- **THEN** GitHub detects and shows the licence as MIT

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

### Requirement: Continuous integration
Every push and pull request SHALL build the plugin in Release mode and run the
tests, and SHALL fail if the package contains any SkiaSharp binary.

#### Scenario: Failing test
- **WHEN** a pull request breaks a unit test
- **THEN** the CI check fails on the pull request

### Requirement: Tagged releases
Publishing a GitHub Release for tag `vX.Y.Z`, or starting the Release Plugin
workflow on `main` with version `X.Y.Z`, SHALL build the plugin zip and attach
it, its MD5 checksum and meta.json to the release. Version `X.Y.Z.0` SHALL be
built into the plugin. A workflow start SHALL build and test before it
publishes the release, and SHALL refuse a tag that already exists. Tags are
never pushed with git.

#### Scenario: Release tag
- **WHEN** the maintainer publishes release `v1.0.0`
- **THEN** the release has `jellysquash_1.0.0.0.zip`, and the plugin inside reports version 1.0.0.0

#### Scenario: Invalid tag
- **WHEN** a release is published for a tag that is not `vX.Y.Z` or `X.Y.Z.W`
- **THEN** nothing is built or attached

#### Scenario: Release from CI
- **WHEN** the workflow is started on `main` with version `0.3.2`
- **THEN** after the build and tests pass, release `v0.3.2` is published at that commit with its zip

#### Scenario: Existing tag
- **WHEN** the workflow is started with a version whose tag already exists
- **THEN** it stops before building and publishes nothing

### Requirement: Plugin repository manifest
Each release SHALL add its version to `manifest.json`, served at
`https://briggsyj.github.io/jellysquash/manifest.json` in Jellyfin's plugin
repository format: download URL, MD5 checksum, changelog, timestamp and
`targetAbi` `12.4.0.0`. Earlier versions SHALL be kept.

#### Scenario: Install from repository
- **WHEN** an admin adds the manifest URL under Dashboard > Plugins > Repositories
- **THEN** Jellysquash appears in the catalogue and installs, with Jellyfin's checksum check passing

#### Scenario: Second release
- **WHEN** `v1.1.0` is released after `v1.0.0`
- **THEN** the manifest lists both versions, newest first

#### Scenario: Re-run of a release
- **WHEN** the release workflow runs again for the same tag
- **THEN** the manifest has one entry for that version, not two
