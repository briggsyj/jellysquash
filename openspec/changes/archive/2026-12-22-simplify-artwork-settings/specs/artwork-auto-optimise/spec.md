# Spec Delta

## MODIFIED Requirements

### Requirement: Optimise new artwork automatically
When Jellyfin saves an image to an item, from a metadata refresh, an image
picked under Edit images, or an upload, the system SHALL queue that item's
images and optimise them in the background with the same rules as the manual
task, and SHALL record the results in the activity report.

#### Scenario: New poster downloaded
- **WHEN** a metadata refresh saves a new 2000x3000 `folder.jpg` for a movie
- **THEN** shortly afterwards the file is 1000x1500 and appears in Recent activity

#### Scenario: Uploaded backdrop
- **WHEN** an administrator uploads a 5120x2880 backdrop
- **THEN** shortly afterwards it is 2560x1440 or smaller

#### Scenario: Unchanged images on the same item
- **WHEN** an item's image update includes images that need no work
- **THEN** those images are not rewritten
