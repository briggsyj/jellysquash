## MODIFIED Requirements

### Requirement: Saved so far
The Overview tab SHALL show "Library is smaller by": the space the optimised
files in the library save now against their first originals, and how many
there are, counting automatic and manual work once per file. Files that are
gone SHALL not count, and a file downloaded again SHALL count against the new
download. It SHALL also show the number of images that currently need
attention. Scan figures SHALL be labelled as the scan's estimate.

#### Scenario: Automatic and manual
- **WHEN** 3 images are optimised automatically and 5 by a manual run
- **THEN** the tile shows 8 optimised images in the library

#### Scenario: Shrunk twice
- **WHEN** a 1000 KB image is shrunk to 500 KB, then to 200 KB after lower limits
- **THEN** the library is smaller by 800 KB for it, not 1100 KB
