# Captovix V1.77.0 — Recording Experience

- Baseline V1.76.0 BuildFix2, pinned FFmpeg retry/cache and Editor file-sharing fix retained.
- Library filter card with equal 36 DIP fields, responsive wrapping, reset header and separate OCR actions. Bulk expand/collapse date groups (including unloaded dates on collapse); preserve existing sorting and selection.
- Frameless two-triangle ±10-second seek icons in normal/fullscreen viewer. Settings navigation/search and scoped control sizes; original per-section save behavior retained.
- Compact recording bar with expandable detail, live mute for initially enabled audio sources, MP4 bytes and free-space estimates, existing safe-stop and audio clock. Manual verified copy/import for playable pending MP4 in current media root; original and sidecars retained.
- 24 candidate suites plus installer contract. See docs/V1.77.0-VALIDATION.md for exact limits; Windows build and runtime not verified here.

# Captovix V1.75.0 — Smart Annotation Studio

- Cross-volume private trash: verified copy with transaction journal, rollback, free-space check, cancel and byte progress.
- Smart Mini Map: auto-hide, fade, pin, drag and safe reduced preview.
- Smart Library: time tree and day groups, compact toolbar and incremental loading.
- Format painter and editable vector templates via context menu / Command Palette. Reuse existing annotation engines.
- See docs/V1.75.0-VALIDATION.md for limitations and mandatory Windows acceptance.

# Captovix V1.73.0 — Quick Capture Experience

- Optional inline Quick Capture toolbar for frozen region capture; default OFF. Editable annotations, rendered copy/export/pin, OCR, HEX, measure, undo/redo, adaptive toolbar and configurable tool order.
- Region history and repeat, tray session collections, scroll source-folder access; settings toggle style and display label fix. See docs/V1.73.0-VALIDATION.md for remaining scope and Windows acceptance.
- Candidate gate adds QuickCaptureExperienceWindowsChecks (16 suites + installer contract). No actual Windows build or regression verified here.

# Captovix V1.72.0 — Safe Storage & Recovery

- Persistent Captovix trash browser from Smart Library and Storage settings; restore committed deletion batches with journal, duplicate ID and destination checks. Explicit optional transfer to Windows Recycle Bin (Windows policies apply).
- Verified independent folder backup of active library metadata, source media, image edits, hybrid sidecars and saved internal video projects, including referenced input, camera and music files and recording sidecars. SHA256 verification before publication and after copying on recovery. No license/KEY, app settings, cache, or trash contents in this snapshot.
- Recovery creates a new folder with remapped library and project paths; does not replace the live library. Existing .cvlibrary import/export and pre-update backup remain available.
- Optional idle scheduled backup (1–365 days, default off); no automatic backup deletion. Storage health, exact duplicate reporting and missing-file/project/JSON checks are read-only; cache cleanup remains allowlisted.
- Retention can optionally use Captovix trash; existing Windows Recycle Bin default and protections preserved. Same-volume journal moves only; refuse cross-drive or junction moves rather than risk data loss.
- Candidate gate adds SafeStorageWindowsChecks (15 required suites plus installer contract). Windows build and runtime not yet verified. See docs/V1.72.0-VALIDATION.md.

# Captovix V1.70.1 — Core Reliability & Data Safety

- Manual deletion/restore uses a durable pending journal; incomplete transactions roll back files and metadata on startup. Conflicts stop further deletion.
- Protect saved library video project inputs (including backup-only projects), camera, audio and related recording files. If the project cannot be read, deletion is blocked. External project copies are not indexed.
- Metadata keeps three valid revisions, mirrors the latest commit, and preserves corrupt metadata. Older/no valid backup causes fail-closed library writes until recovery is reviewed.
- Retention skips favorites by default, protected items, active items and project sources; existing schedule and Windows Recycle Bin behavior remain intact.
- Regression processes named *Checks use their own data root, do not initialize the real license ledger or call the licensing API, and suppress automatic update checks / shortcut writes / hotkey registration. Production license rules unchanged.
- Blur/Crop keeps the existing privacy boundary; the regression now checks interior grid alignment and exclusion of cropped-out pixels. Connector keeps two Arrow endpoints and three handles for curved Line; both contracts are tested.
- Candidate builds run focused regression suites; full regression reports every suite separately. Package verification validates current feed, hashes, identities and CRC.

Source changes only. Windows runtime, upgrade and full regression acceptance remain pending. See docs/V1.70.1-VALIDATION.md.
