## REMOVED Requirements

### Requirement: Preserve modified time
**Reason**: John wants optimised images recognised as new, so that Jellyfin shows their real size and caches fetch the smaller file.
**Migration**: Replaced by "Update Jellyfin's image record". Images optimised before 0.3.2 are corrected once by "Correct records from earlier versions".

## ADDED Requirements

### Requirement: Update Jellyfin's image record
After replacing an image, the system SHALL give the file a new last-modified
time and SHALL update Jellyfin's stored image information with that time and
the new width and height. When the format changes, the stored path SHALL also
be updated. If the record cannot be updated after an in-place replace, the
system SHALL log a warning and keep the optimised file.

#### Scenario: After replacement
- **WHEN** a 2000x3000 `folder.jpg` is replaced by a 1000x1500 JPEG
- **THEN** Jellyfin lists it as 1000x1500 with a new date, and its image tag changes

#### Scenario: Format change
- **WHEN** `logo.png` is replaced by `logo.webp`
- **THEN** Jellyfin's record points at `logo.webp` with the new date and size

### Requirement: Correct records from earlier versions
Once after updating, the system SHALL check every library image whose stored
width and height are known. When the file is smaller than the stored size, it
SHALL give the file a new last-modified time and update the stored date, width
and height. Other images SHALL be left alone.

#### Scenario: Image optimised by 0.3.0
- **WHEN** Jellyfin lists a poster as 2000x3000 but the file is 872x1308
- **THEN** after the update Jellyfin lists it as 872x1308 with a new date

#### Scenario: Runs once
- **WHEN** the correction has finished once
- **THEN** it does not run again after a restart
