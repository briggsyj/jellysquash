# profile-picture-warning Specification

## Purpose
Tells the administrator about profile pictures that slow pages down.

## Requirements

### Requirement: Profile picture warning
The settings page SHALL list each user whose profile picture is over 100 KB,
or whose file contents are not JPEG, PNG or WebP, with the format and size.
The plugin SHALL NOT change a profile picture.

#### Scenario: Large picture
- **WHEN** a user's profile picture is a 1.4 MB PNG
- **THEN** the Overview tab lists that user with "PNG" and "1.4 MB"

#### Scenario: Poor format
- **WHEN** a user's profile picture is a 30 KB BMP
- **THEN** the user is listed

#### Scenario: Nothing to report
- **WHEN** every profile picture is a JPEG, PNG or WebP of 100 KB or less
- **THEN** the Overview tab shows no profile picture list
