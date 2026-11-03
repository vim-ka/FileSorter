# TODO

Gap analysis vs. Easy File Organizer (Qiplex). New logic goes into `FileSorter.Core`.

## In progress

- [x] **0. Extract `FileSorter.Core`** (`net10.0`, no WPF) — models, services, view models; platform services behind interfaces
- [x] **1. Auto-organize** — `FileSystemWatcher` + schedule (minutes/hours/days), tray icon, start with Windows, per-folder settings and on/off indicator
- [x] **2. Multiple folders at once** — select several folders, organize in one click
- [x] **3. Rules with a destination** — each rule: conditions + source folder + destination folder (instead of filter-only rules); rules/templates can be toggled per folder. Design together with #1: per-folder settings hold rules, template and schedule
- [x] **4. Group by common name part** — `hello-world-1.jpg`, `hello-world-2.jpg` → `hello-world` (e.g. `#prefix` template token)

## Backlog

- [x] **5. Batch method** — split into chunks of 10/100/1000 (`1-100`, `101-200`, …); folders are named by their full range and existing ones are filled up first
- [x] **6. Organize by file content** — rule field `Content` ("contains" only) searches text inside plain-text files, docx/xlsx/pptx/odt and PDF text layers (PdfPig); no OCR
- [ ] **7. Photo tags** — beyond date taken: camera, location/country, keywords
- [x] **8. Click on a donut chart segment** shows only that group (display only; click again, the center or the chip's ✕ shows all)
- [ ] **9. Localization** (at least RU/EN)
- [ ] **10. Cross-platform** — macOS/Linux UI on Avalonia on top of `FileSorter.Core`; macOS thumbnails via QuickLook; signing/notarization
- [ ] **11. Rename while organizing** — not in Easy File Organizer (Qiplex sells renaming as a separate Smart File Renamer). A "File name" template on each rule card (per rule):
  - tokens: `#name` (original name), `#date` / `#datetaken`, `#n` (counter within the target folder), `#folder` (source folder name), plus `#type` `#ext` `#year` `#month`; e.g. `#datetaken_#n` → `2026-10-15_001.jpg`
  - empty = keep the name; the preview shows the new names; undo restores place and name (history already stores full old/new paths)
  - name clashes: append an index only when the name is taken (`2026-10-15.jpg`, `2026-10-15 (2).jpg`, …)
  - the template belongs to the rule: files matched by a rule with a template are renamed; files of rules without one and unmatched files keep their names
- [ ] **12. Redesign the Auto-organize block** — today it's a bare header with an unlabeled checkbox on the right plus "Start with Windows"; looks unfinished. Study how Easy File Organizer lays out its auto-organize/schedule settings (toggle switch, labeled mode "on new files / on schedule", interval, status) and rework ours to match the new Rules/Destination card style
- [ ] **13. Floating drop target** (idea from DropIt) — a small borderless `Topmost` window (lockable position, near the tray or a chosen screen corner); files/folders dropped on it from anywhere (Explorer, browser, desktop) are organized right away with a chosen folder's profile (rules, then method/template) straight into its destination:
  - progress shown on the target while running; a normal undoable run in history + toast with the result
  - profile picked from the target's context menu; the target tinted in the profile's color so the active one is visible
  - same logic via Explorer "Send to" / context menu entry and the command line (forwarded to the single instance)
  - Core: the planner works on a root folder's files today — needs an "external files → folder profile" mode
