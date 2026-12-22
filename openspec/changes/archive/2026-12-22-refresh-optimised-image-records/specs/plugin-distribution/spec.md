## MODIFIED Requirements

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
