## ADDED Requirements

### Requirement: Ignore an entry
Each Needs attention entry SHALL offer "Ignore". An ignored file SHALL leave
the list, SHALL not be changed by scan, optimise, automatic optimising or
download again, and SHALL be listed as ignored with "Stop ignoring", until the
file's size or date changes.

#### Scenario: Limits lowered
- **WHEN** a file is ignored and the library is later optimised with lower limits
- **THEN** the file is unchanged

#### Scenario: New picture
- **WHEN** an ignored file is replaced by another picture
- **THEN** the new picture is processed as usual

### Requirement: Recompress by hand
Each over-target entry SHALL offer "Recompress" at a chosen width (the height
keeps the shape, never larger than now) and quality (not used for PNG). Trying
SHALL not change any file. A result over the limit SHALL show its size and
SHALL not be savable. A result within the limit SHALL be shown beside the
current picture and saved, exactly as shown, only on approval, and only while
the file is the one previewed. A saved file SHALL not be offered for download
again while it is unchanged.

#### Scenario: Still too big
- **WHEN** the result is over the limit
- **THEN** nothing is saved and the size reached is shown

#### Scenario: Approved
- **WHEN** the result is within the limit and the administrator saves it
- **THEN** the file is replaced with it and leaves Needs attention
