## Why

Jellyfin serves a profile picture at its full size, whatever size a client asks for (checked on
12.4), so one large upload slows every page that shows it. Jellysquash leaves profile pictures
alone, so the administrator needs to hear about them.

## What Changes

- The Overview tab lists users whose profile picture is over 100 KB or is not JPEG, PNG or WebP,
  each linking to the user's dashboard page. Hidden when there is nothing to list.
- New admin-only endpoint `Jellysquash/ProfilePictures`. Read only; no settings.

## Capabilities

### New Capabilities
- `profile-picture-warning`
