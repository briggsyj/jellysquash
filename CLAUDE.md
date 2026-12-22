# Notes for Claude

## Releasing

- Ask John before publishing a release. Releases are public and install on users' servers.
- Release by starting the Release Plugin workflow on `main` with a version (see
  "Releasing" in README.md):
  `gh api -X POST repos/briggsyj/jellysquash/actions/workflows/release.yml/dispatches -f ref=main -f 'inputs[version]=X.Y.Z' -f 'inputs[notes]=...'`
  Then watch the run under Actions and check the release assets and `manifest.json` on `gh-pages`.
- Merge the release's changes to `main` and wait for CI first.
- Never push tags with git, and never re-use or move a tag. If a release fails, fix it and
  release a new patch version.
- Never edit `gh-pages` by hand. The workflow owns the manifest.
