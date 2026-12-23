# Captovix V1.79.1 — Advanced Studio & Editor Personalization

Bản source candidate nâng cấp từ V1.79.0, triển khai phạm vi đã chốt. Đã kiểm tra biên dịch đích Windows từ Linux; nghiệm thu tương tác, micro và hiệu năng trên Windows vẫn bắt buộc.

- Cài đặt → Trình chỉnh sửa → Hành vi công cụ: **Tự động chuyển đổi đối tượng**, mặc định bật. Đổi công cụ khi tắt không sửa đối tượng; định dạng công cụ vừa dùng vẫn được nhớ. Giá trị người dùng đã lưu được giữ.
- Studio: lớp ảnh/logo nhúng trong dự án, vị trí/kích thước, khóa/ẩn và thứ tự lớp; phụ đề SRT; hiệu ứng mờ dần vào/ra; Cut/Cross Dissolve/Slide Left/Wipe Left; thu/nhập thuyết minh trên track riêng.
- Xuất vùng Timeline MP4 hoặc GIF và xem bản dựng đầy đủ hiệu ứng. Đóng native decoder trước khi khôi phục bố cục; hủy thumbnail/audio nền, giữ lưu dữ liệu an toàn.
- Giữ đủ 27 bộ kiểm thử bắt buộc. Xem `docs/V1.79.1-VALIDATION.md` và `docs/V1.79.1-SCOPE.md` để biết kết quả và giới hạn thực tế.

# Captovix V1.79.0 — Advanced Video Studio (source candidate)

- Reorganized Studio with independent clip navigation, preview/transport, grouped inspector, and resizable timeline. Three panels can be resized, hidden and restored; layout is saved separately from image editor.
- Colored clip/annotation/subtitle lanes, snapping, optional bounded filmstrip, duplicate clip with independent annotation copies, trim shortcuts, editable SRT import/export and studio frame extraction.
- Exposes existing zoom/pan keyframes, cue effects, audio waveform and mixing, speed/hold/fades, crop and privacy tools in grouped inspector. MP4 export options include 1440p and session recall.
- Keeps the 27 mandatory candidate suites and recovery gates. Windows compile and runtime pending. See docs/V1.79.0-VALIDATION.md for scope and limitations.

# Captovix V1.78.4 — Smart Library & Image Workspace

- Compact new canvas, independent image duplication, persistent drag ordering, reverse ordered batch copy and region paste Fill.
- Clipboard new image, editable quick composition, anchored canvas expansion, image sizing and selection/history commands.
- Retains V1.78.3 BuildFix and existing 26 candidate suites; adds ShellLayoutChecks. Windows runtime not verified; see docs/V1.78.4-VALIDATION.md.

# Captovix V1.78.2 — Smart Object Memory & Studio Performance

- Smart Object Memory: nhớ riêng kiểu, màu, nền, viền, opacity, bóng, font và chữ của mỗi loại trên cùng một đối tượng; lần đầu kế thừa, lần sau khôi phục. Vị trí/kích thước hiện tại được giữ, bộ nhớ style chỉ trong phiên và Undo/Redo; không ghi vào preset hoặc sidecar.
- Studio Exit: khóa redraw trong chuyển trạng thái, ngăn camera/audio mở lại, bỏ seek đang chờ, tạo poster tối đa 1080p và giải mã trên STA nền; không chạy poster khi detach. Giữ bản xem trước có hiệu ứng.
- Tự lưu dự án nền một writer; thao tác đóng/chuyển dự án vẫn đợi ghi xong để bảo toàn dữ liệu. Tái sử dụng layout ảo hóa thư viện.
- Giữ 26 Candidate Regression và Publish/Recovery gates; bổ sung ca kiểm thử trong QuickVideoEditorWindowsChecks. Chưa xác nhận runtime Windows. Xem docs/V1.78.2-VALIDATION.md.

# Captovix V1.78.1 — Quick Video Editor Completion & Polish

- Không gian chỉnh nhanh có filmstrip theo vùng nhìn, khung xem trước khi rê, tự cuộn khi phát và bắt dính vạch tua với mép clip hoặc mốc.
- Phát thử vùng cắt, tua khung theo timestamp VFR, kéo crop trên preview, thêm canvas 4:3 và lật ngang.
- Lưu khung PNG, sao chép vào Clipboard hoặc thêm vào Thư viện. Khung có hiệu ứng đi qua engine dựng đoạn.
- Xuất MP4 tự chọn giữa sao chép nguyên tệp, sao chép luồng hoặc dựng lại. Có ước tính dung lượng, ETA và tốc độ xử lý.
- Morph có chuyển tiếp theo thiết lập Windows và nhớ hình học theo loại đối tượng trong tài liệu. Settings đồng bộ trường, viền focus và trạng thái tìm kiếm rỗng.
- Bản source candidate. Xem `docs/V1.78.1-VALIDATION.md` để biết kết quả kiểm tra và các bước nghiệm thu Windows còn lại.

# Captovix V1.78.0 — Quick Video Editor

- Baseline V1.77.0 (user supplied). Integrated opt-in quick workspace below viewer, shared Studio timeline and project/undo; trim handles, split/delete/reorder, file/library merge, audio, speed, crop/rotation, frame snapshot/hold, markers and export options.
- Smart object morphing inherits current object style and bounds; relative dormant callout pointers; excludes privacy, locked, linked and unsupported objects. Toggle in Hotkeys settings.
- All six existing Settings sections use scoped text/control normalization; shared hotkey grid. No automatic reset of configuration.
- 25 candidate suites plus installer contract. Source candidate; Windows compile and UI not verified. See docs/V1.78.0-VALIDATION.md.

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
