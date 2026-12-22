## Why

John couldn't tell whether "Saved so far" meant the current library, the last
scan or the last optimise. It was a running total of every replacement, so an
image shrunk twice, or shrunk, downloaded again and shrunk again, counted more
than once.

## What Changes

- The Overview tile becomes "Library is smaller by": what the optimised files
  in the library save now against their first originals. Each file counts
  once; deleted files drop out; a file downloaded again counts against the new
  download. Totals from 0.3 and earlier are kept as they are.
- The scan tiles say "Over the limits now" and "Optimise would save", marked
  as the scan's estimate.

## Impact

ActivityStore keeps a per-file saving; the report's ImagesOptimised and
BytesSaved now describe the library; page labels.
