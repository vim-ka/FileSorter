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
- [x] **7. Photo tags** — camera, country and city (offline, from GPS), keywords (XPKeywords/IPTC/XMP): rule fields Camera / Country (English or Russian name, ISO code) / City / Keywords and tokens `#camera`, `#country`, `#city` in folder and file-name templates
- [x] **8. Click on a donut chart segment** shows only that group (display only; click again, the center or the chip's ✕ shows all)
- [ ] **9. Localization** (at least RU/EN)
- [ ] **10. Cross-platform** — macOS/Linux UI on Avalonia on top of `FileSorter.Core`; macOS thumbnails via QuickLook; signing/notarization
- [x] **11. Rename while organizing** — "+ rename" on a rule card: a file-name template (`#name`, `#date`, `#datetaken`, `#n`, `#folder`, `#type`, `#ext`, `#year`, `#month`; extension kept, e.g. `#datetaken_#n` → `2026-10-15_001.jpg`). `#n` takes the lowest free number in the target folder, other clashes get " (2)"; files already in their folder keep their names; preview shows the new names; undo restores name and place
- [x] **12. Auto-organize block redesign** — on/off toggle switch with a one-line explanation; "Run" card (rule-card look) with "when new files appear" / "on a schedule, every N units"; status line with the last auto run and the next scheduled run, paused / nothing-ticked states; "Start with Windows" as a switch
- [ ] **13. Floating drop target** (idea from DropIt) — a small borderless `Topmost` window (lockable position, near the tray or a chosen screen corner); files/folders dropped on it from anywhere (Explorer, browser, desktop) are organized right away with a chosen folder's profile (rules, then method/template) straight into its destination:
  - progress shown on the target while running; a normal undoable run in history + toast with the result
  - profile picked from the target's context menu; the target tinted in the profile's color so the active one is visible
  - same logic via Explorer "Send to" / context menu entry and the command line (forwarded to the single instance)
  - Core: the planner works on a root folder's files today — needs an "external files → folder profile" mode
