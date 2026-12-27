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
- [x] **9. Localization** — EN/RU UI (follows Windows or set in Settings); folder names on disk in each folder's own language (Documents / Документы), chosen per folder, default = UI language when added; old folders stay English
- [x] **16. Windows release** — version 1.0.0 (csproj, shown in Settings), single-file self-contained publish, Inno Setup per-user installer with uninstall cleanup
- [x] **17. Shared options + auto-organize window** — the main screen's method, rules, filters and destination apply to every checked folder; auto-organize has its own window (title-bar button, tray, a folder's auto dot): per folder on/off, triggers, method (date/batch options), template, file types, own rules, destination, copy/move. Turning auto on runs the first time 30 s after the last settings edit
- [ ] **10. Cross-platform** — macOS/Linux UI on Avalonia on top of `FileSorter.Core`; macOS thumbnails via QuickLook; signing/notarization
- [x] **11. Rename while organizing** — "+ rename" on a rule card: a file-name template (`#name`, `#date`, `#datetaken`, `#n`, `#folder`, `#type`, `#ext`, `#year`, `#month`; extension kept, e.g. `#datetaken_#n` → `2026-10-15_001.jpg`). `#n` takes the lowest free number in the target folder, other clashes get " (2)"; files already in their folder keep their names; preview shows the new names; undo restores name and place
- [x] **12. Auto-organize block redesign** — on/off toggle switch with a one-line explanation; "Run" card (rule-card look) with "when new files appear" / "on a schedule, every N units"; status line with the last auto run and the next scheduled run, paused / nothing-ticked states
- [x] **13. Floating drop target** (idea from DropIt) — a small `Topmost` window (draggable, lockable, bottom right by default) framed in the drop folder's color; files/folders dropped on it are organized right away with that folder's profile into its destination: progress on the zone, an undoable "Drop" run in history, a toast with Undo. Folder chosen in Settings or its right-click menu; on/off in Settings and the tray menu. Same via Explorer "Send to" and `--drop` / `--drop-to <folder>` (forwarded to the running copy). also "Organize with FileSorter" in Explorer's right-click menu (classic menu; on Windows 11 under "Show more options"). Not done: browser drags that don't offer real files
- [x] **14. Settings window** — gear in the title bar: language (like Windows / EN / RU), theme, Start with Windows, pause all, drop zone (show, folder, lock, a hint on where dropped files go); changes apply at once
- [x] **15. Template vs. method buttons** — while a subfolder template with tokens applies, no method button is lit and a badge says so; clicking a method asks whether to clear the template. Questions and errors use a themed `MessageDialog`
