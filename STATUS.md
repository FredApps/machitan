# Machitan status

The resume note. Read it first, then `CHANGELOG.md` (what each version changed) and `README.md`. Sam (the owner) builds and runs; Claude writes the code. Updated 2026-11-29: 0.9.3 shipped (2026-11-27); 0.9.4 in progress. Sam's build and run, 2026-11-29: every check done except the calendar widget's midnight move (to check tonight).

## Numbering

Work is numbered by version: this is v0.9.4. The old batch, part and line numbers are retired; do not use them in new work. `CHANGELOG-old.md` stays as it is: the detailed working history up to v0.9.1 and the first v0.9.2 changes (its "Part" numbers are history).

## Versions

| Version | Date | State | What |
|---|---|---|---|
| 0.9.0 | 2026-11-21 | Released (GitHub tag `v0.9.0`) | First public beta: the bar (bubbles, joined or full width, pins, Show Desktop with peek, auto-hide, previews, drag and drop, groups, custom mode, tray with its ^ box, own Start button pictures, wallpaper accent, animations), Machitan's Start (search, pins, All apps, app menus, file previews, folders, power menu), the keyboard (Win, Win+1..9, Win+N, Win+A, Win+`, Win+X, optionally while an admin app runs), the info line and status ring, Dynaland (music, volume, camera and mic dots, tray icons), Settings, English and Indonesian, run at startup, two installers (Full, Trimmed). |
| 0.9.1 | 2026-11-23 | Released (commit "v0.9.1"; Sam made its installers) | Windows' notifications in Dynaland (with their pictures), Start's new layout (greeting, pinned categories, Most used, letters, drag and drop), Lock in the power menu, ring and Dynaland options (low-battery level, transparency, trapezoid notch), Win+N and Win+A by their widgets, bar fixes. |
| 0.9.2 | 2026-11-25 | Changelog written (Sam, 2026-11-25 12:18: "write me 0.9.2 changelog, the timestamp, today. i will check this when 0.9.3 is ready to ship."); not all of it has run yet, see "0.9.2 checklist" | File shelf in Dynaland, in-app update (with pre-releases), calculator and actions in search, Settings' search box, volume in Dynaland's player, action center in Win+A, split taskbar, Windows on Arm, admin shortcuts set up by the installer, new apps found at once, search icon fix. |
| 0.9.3 | 2026-11-27 | Released (GitHub tag `v0.9.3`) | Dynaland instead of Windows' flyouts (volume and brightness, new notifications, charger, copy and cut), the widget sidebar and desktop widgets (Clock and calendar, Clock, Weather, Now playing, Note), synced lyrics in Dynaland, Wi-Fi networks in quick settings, quick settings in Windows 11's own look, the status ring on a desktop PC and on a network cable, x64 installers marked x64. |
| 0.9.4 | - | In progress (no date yet) | The 8x3 review fixes, Start folders (Pinned and All apps, kept apart), the Settings revamp (cards with drawn previews, "Automatic"), widgets batch 2 (Focus timer, System usage, Photo gallery, RSS news) and its fixes, the Focus timer's chime (bundled, then a sound you pick), the full-screen sidebar and Win+W, the first-run setup, the to-do list widget, the Dynaland preview redraw, and the chime and full-screen fixes. `Machitan.csproj` says 0.9.4 (Sam, 2026-11-29). |

## The project

Machitan is an alternative shell for Windows 11: its own taskbar ("the bar", an AppBar at the bottom by default), Start menu, flyouts (Win+N calendar, Win+A quick settings, Win+Tab switcher, Win+X menu), corner widgets (info line, status ring), Dynaland (a notch-style pill at the top), tray icons received straight from apps (Machitan has its own `Shell_TrayWnd` window), custom mode, Settings window, English and Bahasa Indonesia.

- Folder: `C:\mujairkitten\projects\machitan` (Sam's PC). Sam opens `Machitan.csproj` in Visual Studio 2026 and uses GitHub Desktop. Public on GitHub: github.com/mujairkitten/machitan.
- Stack: .NET 10 (`net10.0-windows10.0.19041.0`), WinUI 3, Windows App SDK 2.7.0 (only `Microsoft.WindowsAppSDK.WinUI` and `.Runtime`, not the all-in-one package; do not downgrade), System.Management 10.0.14, x64 and ARM64 (ARM64 since v0.9.2, not built yet), unpackaged, self-contained (the Trimmed installers are the same without .NET).
- Version: `<Version>` in `Machitan.csproj` (0.9.4 now) is the installed version's source of truth; the installers take it from Machitan.exe.
- PC: Windows 11 26H2 build 26300.10066, 1920 x 1200 at 150%, laptop (battery).
- Machitan's data and log: `C:\Users\Sammy\AppData\Roaming\Machitan` (`settings.json`, `bar-layout.json`, `pins.json`, `start-pins.json`, `app-usage.json`, `diagnostics.log`). The log is the main evidence: ask Sam for it.

## Hard limits (Sam's, not negotiable)

- WinUI 3 + native Win32 interop only. No WebView/WebView2, no Rust, no web tech.
- No fake content anywhere: every number, icon and list item comes from real data or is honestly empty.
- No notification history (Machitan shows Windows' own current list and keeps no copy).
- No git commands: Sam uses GitHub Desktop. Git's state can be read from the `.git` files (`logs/HEAD`, objects) without running git.
- No new NuGet packages unless a part truly needs one; say so first.
- Never call `SHGetFileInfo`. `IShellLinkW.GetPath` gets `IntPtr.Zero` for its find-data argument.
- `MoveWindow` never restores a minimised window (`SW_RESTORE` first). `RegisterHotKey` error 1409 means Windows owns the chord: log it and skip.
- No `DesktopAcrylicBackdrop` for the status ring or Dynaland.
- New optional options are off by default (unless Sam agrees otherwise). New settings go in the existing settings model with fresh-install defaults; never wipe an existing settings.json.
- Failures go in diagnostics.log, never fatal.
- 0 compiler warnings.
- Talk to Sam in easy, short words; technical terms only when needed.
- Complete files with exact paths, no placeholders, no truncation. Fix what Sam reports before moving on.
- If a part fails and cannot be fixed in a reasonable attempt, leave it out, say so plainly, and move on.
- Stale bin/obj: Sam deletes bin/, obj/ (and .vs/) and rebuilds; don't "fix" a CS1061 about a deleted symbol by adding deleted code back.

## Code rules that keep the build clean

- All text people see is in `Translations/Strings.resx` (English) and `Translations/Strings.id.resx` (Indonesian), used as `Strings.Name`; values through `Fmt.F(Strings.Name, value)`. `Strings.X` are properties, not constants (no `const`, `case`, default parameters). Log messages stay English. VS regenerates `Strings.Designer.cs`; if you add strings by hand, add the Designer properties too (sorted case-insensitively; resx entries sorted ordinally). See `TRANSLATING.md`. Win+X labels mark their key with `&`.
- Files: ASCII, CRLF. `.resx` and `Strings.Designer.cs` are UTF-8 with BOM. XAML keeps its BOM state. Sam's `MachitanLogo.xaml(.cs)` are his (UTF-8, LF): touch minimally.
- Use `LibraryImport`, not `DllImport`. No `await` inside `unsafe` classes or methods (CS4004). Don't name a type `Com` or a member `Windows`. Raw COM goes through `ComCall` vtable slots; known COM interfaces may use `[ComImport]`.
- Watch WinUI name clashes: `Microsoft.UI.Xaml.Automation.ToggleState`, `Microsoft.UI.Xaml.Controls.Primitives` types, `System.IO.Path` vs `Microsoft.UI.Xaml.Shapes.Path` (use aliases).
- antislop ("during" mode): each UI part ends with an antislop Delivery Gate block in this file's v0.9.2 log; R-35 is always "NOT RUN" (Claude cannot run the app).

## How the work runs

- Claude writes complete files into Sam's folder through the device bridge: first it re-reads each file and checks its modification time (Sam may have changed it; merge, never overwrite his change), then writes, reads back and compares hashes. Claude keeps a copy of every delivered file.
- After each part: report (what was built, what to check), then wait for Sam's go-ahead. Sam builds, runs, reports build errors verbatim and what he sees.
- When a part is green: a short `CHANGELOG.md` entry under its version (what was built, what was checked, what was left out and why) and this file updated.
- Claude cannot delete files on Sam's PC: list them for him.
- 2026-11-23: a Discard all changes in GitHub Desktop took two days of uncommitted work (put back from Claude's copies). Remind Sam to commit after each tested part.

## v0.9.2

### 0.9.2 checklist (Sam checks it before 0.9.3 ships)

What Sam has run so far, and what not. Each item's own "To check" below (or in `CHANGELOG-old.md` for the first five) says how.

Checked by Sam:
- Volume in Dynaland's player (1).
- Calculator and actions in search, Machitan's pages in search, Settings' search box (2, 2b).

Go-ahead given, worth a full pass:
- File shelf (3): drop, restart, open, drag out (copy and move), X, "Not found", Settings > Privacy row.
- Shelf, several at once (3b): Ctrl and Shift + click, drag of picked ones, select all, take off.

Not built or run yet (as far as Claude knows):
- Shelf "Clear all" (3c).
- Installer's admin-shortcuts box (3b): ticked; on after installing; stays off after being turned off; shelf drops still work.
- In-app update (4, 4b, 4c): check (newest, failed without network), an offer (with a lower `<Version>` for a moment), "(pre-release)", the switch off gives "No release to offer", Start's "Update: x.y.z", download, SHA-256, Setup closing and restarting Machitan.
- Action center in Win+A, split taskbar (both shapes), new apps found at once, the search icon closing Start (the first five, `CHANGELOG-old.md`).
- ARM64: the four installers from build-installer.cmd; a run on an Arm PC (none tried).

### Done first (2026-11-24; builds since 2026-11-25, not run yet)

Sam (2026-11-23 23:08) asked for five things; asked back, he chose quick switches for the action center, both split shapes, and a pinned open app in both rows.

1. The bar's search icon closes Machitan's Start, then opens Windows' search (`Bar/BarWindow.Layout.cs`).
2. Action center in Win+A (`Shell/QuickToggles.cs`, `Interop/RadioManager.cs`, `Flyouts/QuickSettingsFlyout.cs`): Wi-Fi and Bluetooth (`Windows.Devices.Radios`), airplane mode (Windows' undocumented `IRadioManager`; its first reading is logged next to Windows' registry record so its meaning can be checked), mobile hotspot (`NetworkOperatorTetheringManager`, only while Windows says the connection can be shared), live captions (LiveCaptions.exe), Project and Cast (Win+P, Win+K). Tiles show Windows' state; after a click they wait, greyed, until Windows reports the new state (up to 6 s); one-second follow while open. Left out: night light, energy saver, do not disturb (no public way to switch them).
3. ARM64 (`Machitan.csproj`, `Machitan.slnx`, `build-installer.cmd`, `installer/Machitan.iss`): platforms x64;ARM64, the runtime follows the platform, four installers (x64 names unchanged, plus `-ARM64-Full` and `-ARM64-Trimmed`, `/DArch=ARM64`). No x64-only code found. Not run on an Arm PC.
4. New apps found at once (`Shell/AppWatcher.cs`, `Shell/AppCatalog.cs` `RefreshNow`, `Shell/ShellHost.cs`): the Start menu's Programs folders and Windows' package catalog; the app list is built again 2 s after the last change.
5. Split taskbar (Settings > Taskbar > Pinned and open apps: Together (default), Two rows in one bar, Two stacked bars; `TaskbarSplit`; `Bar/BarWindow.*`): pinned apps on top, open apps below; `AppBubble.PinnedPanel`, `_builtTopIds`/`_shownIds`, `SegmentHeightDip`/`BarHeightDip`; drags stay within the row's kind (`BubbleSnap.Full`).

To check (with the first v0.9.2 build): see `CHANGELOG-old.md`, the last entry, "To check".

### Most wanted (Sam's inspiration ranking, 2026-11-24)

From five Indonesian-made shell and island apps (Abra, Nusa, Layzee, Rav, ReyLand). Built smallest first, each reported and checked before the next:

1. Volume on Dynaland's music page (from Nusa): **green (Sam's go-ahead, 2026-11-25 07:13).**
2. Search actions (from Abra): a calculator (the result is copied on Enter or click) and actions for things Machitan already does (Settings pages, power actions); ranked by `Start/SearchRank.cs`; no `web:` scope. **Green (Sam, 2026-11-25 09:34: "everything works").** Then Sam asked "how about machitan settings?": Machitan's Settings pages in search, **green (Sam, 2026-11-25 10:11: "next.").**
3. File shelf in Dynaland: park files by dropping them on the pill, drag them out, click to open, remove; paths stored (not copies) in a new file next to `pins.json`, kept across restarts; an honest empty state. **Go-ahead (Sam, 2026-11-25 11:30: "add 'clear all' button while continue to the next step.").** "Clear all" delivered with it; waiting for its build.
4. In-app update: Settings > About "Check for updates" and a check at start (setting, on by default unless there is a reason not to), from github.com/mujairkitten/machitan's releases; download and install only after the user says yes, closing Machitan cleanly first and offering to start it again; an honest "the check failed" when it could not run. **Delivered 2026-11-25, waiting for build.**
5. Explorer's own flyouts replaced by Dynaland's (from Rav): spike first (volume and brightness keys handled in Machitan's keyboard hook; battery, charging and copy/paste may not be possible from an unpackaged app). Only what the spike proves ships; the rest is left out and said so. **Test 1 done (Sam, 13:35: "everything works as intended"): volume ships. Sam (13:35-13:39) widened the item: volume keys on by default; Dynaland also shows brightness, charging and copy; Windows' brightness flyout and Windows' notification popups hidden. Part 5a (volume keys for real) and test 2 green (Sam, 14:14: "everything works. just, the brightness slider and notifications doesn't showed up in dynaland yet."). Part 5b built (after Sam deleted FlyoutSpike.cs, 14:33). Sam (14:45): "sometimes the notification showed inside dynaland, sometimes still system's. also, add pictures in the notification." Part 5c built; Sam (15:03): "it works. however, the system's notifier tends to resend the same notification shortly after dynaland successfully sends them". Part 5d (that second showing left hidden) delivered, waiting for build; see "v0.9.3" below.**
6. Multi-monitor (from Abra): the bar, Dynaland and the corner widgets on a chosen screen, mixed scaling, everything back to the main screen when a screen goes. The widget side may come first if per-monitor bars do not fit in v0.9.2; say so plainly.

#### 1. Volume on Dynaland's music page (2026-11-25)

**Status: green.** Built (Sam, 2026-11-25 00:57: one error, a local named `volumeBar` twice in the constructor; renamed `playerVolumeBar`). Sam (01:03): "remove the volume number, move to directly below the media controls, and match the overall width of volume icon + slider to the width of the media controls." Done; Sam's go-ahead (07:13). No new packages, settings or strings.

- `Widgets/DynalandWindow.cs`: the player gets a volume line right below the music controls (previous, play, next), as wide as they are (the controls and the line share a column; the line stretches to the controls' width): the mute button (24 DIP; its icon shows the level, or muted) and a bar like the position bar (a click or drag sets the level at once, the thumb shows on hover; the mouse wheel moves it 2% a notch). No number on screen (screen readers get the level as the bar's status). It is Windows' default speakers through the same `VolumeService` Dynaland already reads four times a second, so it matches Windows on open and follows changes from anywhere (keyboard keys, Win+A, Windows' own). Like Windows' own slider, moving it while muted turns mute off. Changes made here do not also pop the volume level on the closed pill. Without speakers or headphones the line is hidden. The player keeps its height (152 DIP): the controls and the line fit beside the cover.
- The player shows while an app has a media session, playing or paused; with no media session there is no player (volume stays in Win+A).

To check:
1. Build: 0 errors, 0 warnings.
2. Play music, hover Dynaland: the volume line right below the controls, as wide as them, no number; it matches Windows' volume.
3. Drag the bar: the sound changes while dragging; click a spot: it jumps there. Mouse wheel over the line: up and down 2% a notch.
4. The mute button: mutes (the muted icon, the bar empties); again: unmutes. Mute, then drag: mute turns off.
5. Pause the music: the line still works. Change the volume with the keyboard keys while the player is open: the line follows.
6. After closing the player, the pill does not flash the volume level for changes made in the player.

antislop Delivery Gate (during mode), UI: Design read: the volume line sits under the controls at their exact width, built like the position bar (same 4 DIP bar in the cover's colour, same white thumb on hover) with a small round button like the controls, so it reads as part of them; no number, as Sam asked. Real data only (Windows' own volume). Dials unchanged (no new motion). Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS (no em dashes). R-03 N/A. R-17, R-18, R-28, R-36, R-38 PASS (nothing invented). R-23, R-24, R-25 N/A. R-26 PASS (the button mutes, the bar sets the level). R-27 PASS (no speakers: the line is hidden; Windows refusing a change is logged by VolumeService). R-32 PARTIAL (Dynaland opens on hover and takes no keyboard focus, like its position bar; the keyboard way is Win+A's slider). R-33, R-34 N/A (no text). R-35 NOT RUN (Claude cannot run on this PC; bracket and text checks and code inspection, no compiler in this workspace; Sam's build is the run check). R-37 N/A (no new motion). R-39 PASS (the button and the bar are named: Mute, Volume). R-40 N/A.
- Block 2: nothing decorative added (PASS). Block 3: dials kept. Block 4: C-1 to C-5 PASS (C-4: the line is read by the existing 250 ms poll, which runs only while Dynaland is on screen).

#### 2. Search actions (2026-11-25)

**Status: green (Sam, 2026-11-25 09:34: "everything works").** No new packages or settings; 17 new strings.

- `Start/Calculator.cs` (new): an expression typed in search (numbers with a decimal point, or a decimal comma where Windows' number format uses one; + - * / and the multiplication and division signs; ^; % after a number for percent, between numbers for the remainder; brackets) gives its answer, in Windows' number format, up to ten decimals. Only a whole expression with at least one operation counts: a plain number or a name is left alone, nothing is guessed; division by zero gives no answer.
- `Start/SearchActions.cs` (new): the actions, matched with `SearchRank` (whole name, its start, or a word's start, from two letters; also a few English words, such as "volume" for Sound) and left out when an app has the same name (the app is listed): Machitan settings; Windows Settings pages (Settings, Display, Sound, Bluetooth & devices, Wi-Fi, Network connections, Personalization, Installed apps, Default apps, Notifications, Power options, Storage, Date & time, Windows Update, System); Windows tools from the Win+X menu (Task Manager, Device Manager, Event Viewer, Disk Management, Computer Management, Run); Show desktop; Lock; Start's power menu choices as the PC offers them now, with their questions; Sign out (asks); Exit Machitan. The calculator's answer goes on top, then apps and actions by fit (apps first on equal fits). `apps:` lists apps only; `files:` is unchanged. No web scope.
- `Start/StartMenuWindow.xaml.cs`: the actions among All apps' results (two-line rows: icon, name, kind); Enter does the first result; an action that asks uses the strip at the top, as the power menu does.
- `Flyouts/SearchResultsFlyout.cs`: the same in the bar's search box results (up to 8 rows); an action that asks asks in its row (its own button, or Cancel; Enter again is its button, Esc closes). `Start/ResultActions.cs`: that question row (`Question`).
- Copying uses Windows' clipboard (as "Copy as path" does).

To check:
1. Build: 0 errors, 0 warnings.
2. Start: type `2+2`: "4" on top ("Calculator: Enter or a click copies it"); Enter: Start closes, paste gives 4. Also `(3*4)/2` (6), `2^10` (1024), `50%` (0,5 or 0.5, by Windows' number format), `10 % 3` (1). `2026` alone: no calculator row.
3. Start: type `sound`, `display`, `update`, `task`, `lock`, `machitan`: the actions show with their kind; Enter or a click does them. `restart` or `shut down`: the strip at the top asks first.
4. The bar's search box: the same; `shut down`: the row asks; Cancel puts it back.
5. `apps:sound`: apps only. `files:report`: files as before.

antislop Delivery Gate (during mode), UI: Design read: actions use the file rows' look (icon, name, a dim second line saying what kind it is), so they sit with the apps as results, not as a new panel; the answer's number is semibold. Questions reuse the power menu's strip (Start) and the uninstall question's row (bar). Real data only: the power choices are what the PC offers now; the answer is computed, never guessed. Dials unchanged (no new motion). Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-03 N/A. R-17, R-18, R-28, R-36, R-38 PASS (nothing invented). R-23, R-24, R-25 N/A. R-26 PASS (each row does what it says; the irreversible ones ask). R-27 PASS (a failed start or copy is logged; a bad expression shows no answer). R-32 PASS (Enter does the first result; rows are buttons; the question's buttons take Tab). R-33, R-34 PASS (names trim with "..."; the question has a tooltip with its whole text). R-35 NOT RUN (Claude cannot run on this PC; bracket and text checks, the calculator's logic checked with a copy in Python, code inspection; Sam's build is the run check). R-37 N/A. R-39 PASS (rows named by their action). R-40 N/A.
- Block 2: nothing decorative added (PASS). Block 3: dials kept. Block 4: C-1 to C-5 PASS (C-4: the actions list is built per keystroke from fixed entries and the power capabilities, which are cheap reads).

#### 2b. Machitan's settings pages in search (2026-11-25)

Sam (09:34): "how about machitan settings?" Asked where and how much; Sam chose **both** (Start and the bar's search, and a box in Settings itself) and **pages only** (no single options).

**Status: built with one error (Sam, 2026-11-25 09:54: CS0117, `AutoSuggestionBoxTextChangeReason` has no `UserInputChange`; the value is `UserInput`); fixed. Then built and ran (09:59): Sam typed `bar` in Start's search and got "No app matches." (Start matched actions only at a word's start, while the Settings box matches anywhere). Changed: Machitan's pages now match anywhere in their names in Start and the bar's search too (`IsMachitanPage`, up to SearchRank's "inside"; the other actions keep "a word's start"), and the empty note says "Nothing matches." when actions were searched ("No app matches." stays for `apps:`). Then green (Sam, 10:11: "next.").** No new packages or settings; 3 new strings (`SetSearchSettings`, `SetSearchNoPage`, `SearchNothingMatches`).

- `SettingsUi/SettingsPages.cs` (new): the 9 pages (key, name, icon) in the sidebar's order, one list for the sidebar, the Settings search box and Start's and the bar's search; `Find` ranks page names with `SearchRank` (anywhere in the name).
- `SettingsUi/SettingsWindow.xaml.cs`: the sidebar comes from that list (the page constants and the `Pages` array moved there); a search box at the top of the sidebar (NavigationView's own AutoSuggestBox: "Search settings"; it lists the pages that fit, or "No page matches"; a click or Enter opens the page, from the top, and empties the box); `GoToPage(key)` opens a page from outside the sidebar.
- `Shell/ShellHost.cs`: `OpenSettings(string page)` opens Settings at a page (`OpenSettings()` unchanged).
- `Start/SearchActions.cs`: the 9 pages, right after "Machitan settings" (second line "Machitan settings"; from two letters, anywhere in the name, as the Settings box); they are never hidden for an app with the same name (`IsMachitanPage`).
- `Start/StartMenuWindow.xaml.cs`, `Flyouts/SearchResultsFlyout.cs`: "Nothing matches." when nothing fits and actions were searched.

To check:
1. Build: 0 errors, 0 warnings.
2. Start: type `taskbar`, then `bar`: "Taskbar, Machitan settings"; Enter: Settings opens on Taskbar, at the top. Also `dyna` (Dynaland), `widgets` (Corner widgets), `edge` (Edge strip). `zzz`: "Nothing matches."; `apps:zzz`: "No app matches."
3. With Settings already open on another page: Start, type `privacy`, Enter: Settings comes forward on Privacy.
4. The bar's search box: the same.
5. Settings: the search box above the pages; type `bar`: Taskbar listed; click it: the Taskbar page, the box empties. Type `zz`: "No page matches", which opens nothing. Type `sh`, Enter: Shortcuts.
6. The sidebar still works as before (pages, their icons, the selected one).

antislop Delivery Gate (during mode), UI: Design read: the Settings box is NavigationView's own search box (the place Windows Settings has it), not a new panel; Start's and the bar's rows reuse the action rows. Real data only: the list is the sidebar's own pages and names. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-03 N/A. R-17, R-18, R-28, R-36, R-38 PASS (nothing invented). R-23, R-24, R-25 N/A. R-26 PASS (each result opens the page it names). R-27 PASS (an unknown page key is logged and ignored; nothing that fits says so). R-32 PASS (the box takes Tab, arrows and Enter as every AutoSuggestBox does). R-33, R-34 PASS (page names are short; rows trim with "..."). R-35 NOT RUN (Claude cannot run on this PC; bracket and text checks, code inspection; Sam's build is the run check). R-37 N/A. R-39 PASS (the box is named "Search settings"). R-40 N/A.
- Block 2: nothing decorative added (PASS). Block 3: dials kept. Block 4: C-1 to C-5 PASS.

#### 3. File shelf in Dynaland (2026-11-25)

Sam's go-ahead: "next." (10:11).

**Status: delivered, waiting for build and run report.** No new packages or settings; 13 new strings (11 `DynShelf*`/`DynToShelf`/`DynBackToGeneral`, `SetShelf`, `SetPrivacyShelf`).

- `Shell/ShelfStore.cs` (new): the shelf, newest first, at most 50 paths, in `%AppData%\Machitan\shelf.json` (`AppPaths.ShelfFile`): `{"Shelf": [{"Path": ...}]}`. The pins' rules: written with `AtomicFile`; an unreadable file is never overwritten (changes are not saved that run, the shelf says so, and a copy is kept as `shelf.unreadable-<time>.json`). `Add` (the first dropped on top; one already there moves to the top; past 50 turned away and counted), `Remove`. Loaded at start with the pins (`ShellHost.Shelf`).
- `Widgets/DynalandWindow.cs`: a fourth open page, the shelf (`PillShape.Shelf`), as wide as the others and as tall as its rows (up to 300 DIP of rows, then they scroll; never smaller than the other pages). Reached from a shelf button on the general page (its back arrow returns there), and by dragging files or folders over the pill: it opens on the shelf with "Drop to add to the shelf" while they are over it, and closes 150 ms after the drag leaves without a drop. The drop takes the dragged items' paths (Windows' storage items; nothing copied, nothing moved: Copy, else Link, is what the drop tells the app); items without a path on this PC (inside an archive) and those past a full shelf are said in a note. After a drop the shelf stays open as when hovered. Each row: Windows' own icon or thumbnail (`GetThumbnailAsync`, never SHGetFileInfo), the name, the folder; a click opens it (`FileActions.Open`, then Dynaland closes); a drag takes it out with Copy or Move allowed, so the target follows Windows' rules (same drive moves, another copies; Ctrl, Shift); after a drag out the path is looked at for 10 s, and a file that moved away leaves the shelf; the X takes it off. Which items still exist is looked at off the UI thread each time the shelf opens (a gone network drive cannot stall Dynaland); one gone says "Not found: moved or deleted" and can only be taken off. Empty: "Drop files or folders on Dynaland to keep them here. Only where they are is remembered: nothing is copied." No drops in custom mode.
- `Shell/ShellHost.cs`, `Core/AppPaths.cs`: the store and its file.
- `SettingsUi/SettingsWindow.xaml.cs`: Settings > Privacy has a "File shelf" row saying what is kept and where.

Note: Windows does not let File Explorer drop files on an app that runs as administrator. If Visual Studio runs as administrator, Machitan started from it is too, and drops will not arrive; start Machitan normally to try the shelf.

To check:
1. Build: 0 errors, 0 warnings.
2. Drag a file from File Explorer over Dynaland: it opens on the shelf with "Drop to add to the shelf"; drag away without letting go: it closes. Let go over it: the file is on the shelf, with its icon, name and folder.
3. Quit and start Machitan again: the file is still on the shelf (Dynaland, camera and notifications page, the shelf button).
4. Click it: it opens, Dynaland closes. Drag it out to a folder on another drive (or with Ctrl): copied, still on the shelf. Drag it to a folder on the same drive: moved, and it leaves the shelf. Drag it into a chat app: the app gets the file.
5. The X: off the shelf, the file untouched. Rename or delete a parked file in File Explorer, open the shelf: "Not found: moved or deleted".
6. Empty shelf: the text about dropping files. Several files at once: all parked, the first on top. A folder: parked, opens in File Explorer.
7. Settings > Privacy: the "File shelf" row.

antislop Delivery Gate (during mode), UI: Design read: the shelf is a page like the general page (same title row, back arrow, row look of the notification tray, dim second lines), not a new surface; the drop hint is a quiet outlined box with one glyph and one line, shown only while files are over the pill. Real data only: names, folders and icons come from Windows for real files; gone files say so; nothing is invented or kept beyond the paths. Dials unchanged (the pill's existing open and close motion). Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-03 N/A. R-17, R-18, R-28, R-36, R-38 PASS (nothing invented; the empty state says how to fill it). R-23, R-24, R-25 N/A. R-26 PASS (each control does what it says; taking off never touches the file). R-27 PASS (unreadable file, failed drag out, failed icon, failed drop: logged, never fatal; a full shelf and pathless items are said). R-32 PARTIAL (Dynaland never takes the keyboard, as before; the X buttons and the shelf button are buttons; rows are drag sources, opened by a click). R-33, R-34 PASS (names and folders trim with "..."). R-35 NOT RUN (Claude cannot run on this PC; bracket and text checks, name checks against the project, code inspection; Sam's build and run is the check). R-37 N/A. R-39 PASS (rows named by file and folder; buttons named). R-40 N/A.
- Block 2: nothing decorative added (PASS). Block 3: dials kept. Block 4: C-1 to C-5 PASS (C-4: existence checks run off the UI thread; icons are cached while parked).

#### 4. In-app update (2026-11-25)

Sam's go-ahead (11:30, with "Clear all").

**Status: delivered, waiting for build and run report.** No new packages; one new setting (`CheckForUpdates`, on by default as the handoff asks: it is only a question to GitHub, nothing is fetched or installed without a click); 40 new strings.

- `Shell/UpdateService.cs` (new), `ShellHost.Updates`:
  - The check: `GET api.github.com/repos/mujairkitten/machitan/releases/latest` (GitHub leaves out drafts and pre-releases), version from the tag (the first "1.2.3" in it), compared with the assembly's (the csproj's `<Version>`), both as four numbers. 30 s after start, then every 24 h, while the setting is on (read at each tick), and at About's button. Failures are named, never "newest": no connection or no answer in 30 s, GitHub turning it away (403/429: 60 checks an hour per network), no release, an answer that cannot be read.
  - The installer for this PC: `Machitan-Setup-<version>` + `-Full`, `-Trimmed`, `-ARM64-Full` or `-ARM64-Trimmed` + `.exe` (build-installer.cmd's names), as this copy is (ARM64 when the process is; Full when coreclr.dll is beside Machitan.exe). Only from `github.com/mujairkitten/machitan/releases/download/`. Its `digest` (the SHA-256 GitHub computes for every uploaded release file) is required: without one, or without an installer for this PC, About offers only the release page.
  - "Download and install" (the yes): into `%TEMP%\Machitan\Update` (emptied first, and at every start), off the UI thread, SHA-256 worked out as it comes, progress in About, Cancel; 60 s without data counts as no connection; a different SHA-256 deletes it. Checked once more just before Setup starts. Setup starts with its own pages (no silent install, no switches): Windows asks for administrator rights; Setup's Ready page says it closes Machitan, which it does cleanly (`--exit` signal), and its last page offers to start Machitan again. "Windows' question was answered no" and other failures are said, with "Try again"; "Start Setup again" while Setup was started.
  - Setup's folder is read from Windows' installed apps (Setup's AppId); About says so when this copy is not that one (a build from Visual Studio): the update goes to Setup's folder.
- `SettingsUi/SettingsWindow.xaml.cs`: About > Updates: the update row (state in words, This is Machitan x (x64, Full), when checked, a progress bar, the buttons for now), the setting's switch, and the note above; Privacy > Updates: what GitHub sees.
- `Start/StartMenuWindow.xaml.cs`: "Update: x.y.z" (accent, small) first in the top row's folder buttons while a newer Machitan is known; it opens Settings > About.
- `Config/ShellSettings.cs`, `Config/SettingsStore.cs`: `CheckForUpdates`, saved and read (missing in an older file: on).

For releases from now on: a GitHub release (not a pre-release, not a draft), tag like `v0.9.2`, with the four installers from build-installer.cmd under their own names. GitHub adds the SHA-256s itself.

Note: the releases page could not be read from here (GitHub rate-limited it), so the names of v0.9.1's files are not checked; v0.9.1 had x64 installers only.

To check:
1. Build: 0 errors, 0 warnings.
2. Settings > About > Updates: "Check for updates": "Machitan 0.9.2 is the newest version" (v0.9.1 is the newest release), "Checked at ...". With the network off: "The check failed: GitHub could not be reached...".
3. To see an offer before 0.9.2 is released: set `<Version>0.9.0</Version>` in Machitan.csproj for a moment and build: About offers 0.9.1 (or says its release has no installer for this PC / no SHA-256), and Start's top row shows "Update: 0.9.1". "What's new" opens the release. Only click "Download and install" if installing 0.9.1 is fine; then: progress, Setup opens, it closes Machitan, installs, and can start it again. Set the version back after.
4. Settings > Privacy: the Updates row. The switch off: no check at start (diagnostics.log has no "Update:" line after 30 s).

antislop Delivery Gate (during mode), UI: About's update row is one Settings row like the others (title, dim second line, buttons on the right; the accent button is the one to press next); Start's button is a small accent pill, shown only while there is something to install. Real data only: versions, names, sizes and SHA-256s come from GitHub and the app itself; a check that did not run never says "newest". Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (nothing installs without "Download and install"; Setup's own pages and Windows' question follow). R-27 PASS (every failure named and logged; never fatal). R-32 PASS (Settings rows and buttons take Tab; Start's button is a button). R-33, R-34 PASS (texts wrap). R-35 NOT RUN (Claude cannot run on this PC; text and name checks, the name match and version compare checked with a copy in Python; Sam's build and a release are the check). R-37 N/A. R-39 PASS (the row is named by its state; buttons named). R-40 N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS (the download and the SHA-256 run off the UI thread).

#### 4b. Pre-releases in the update (2026-11-25)

Sam (11:52): "wait, how about pre-release auto-update then?" Before this, pre-releases were never offered (GitHub's "latest" leaves them out). Asked; Sam: **an opt-in switch, "on for now until i say ready for 1.0"**; numbering: "current number progression adds +0.0.1, but that's now for beta test releases. i will decide later after 1.0."

Sam (12:09): "anything below 1.0 are naturally pre-release." So a pre-release is every version before 1.0, one with a label, and one GitHub marks as such (`UpdateService.IsPreRelease`); the check always reads the release list and leaves pre-releases out while the switch is off (before, a 0.9.x release not marked on GitHub would have counted as a normal one). The switch's note says so.

**Status: delivered, waiting for build and run report.** Two new settings; 5 new strings.

- `Config/ShellSettings.cs`, `Config/SettingsStore.cs`: `OfferPreReleases` and `OfferPreReleasesChosen` (set when the switch is used), and `OfferPreReleasesNow`: the choice, or `ShellSettings.PreReleasesByDefault` (true now) while there is none. **At 1.0: set `PreReleasesByDefault` to false**; everyone who never used the switch then gets only normal releases.
- `Shell/UpdateService.cs`: the check reads GitHub's 20 latest releases (`/releases?per_page=20`) and takes the highest version (drafts skipped; pre-releases only with the switch on); off with only pre-releases on GitHub (all of 0.x): "No release to offer" (the check worked; not called a failure). Versions: four numbers first (the +0.0.1 steps), then a label if a tag or the csproj's `<Version>` ever has one ("0.9.3-beta.1" comes before "0.9.3"; "beta.2" before "beta.10"); this copy's label comes from its informational version. A pre-release found says "(pre-release)" in About.
- `SettingsUi/SettingsWindow.xaml.cs`: About > Updates: "Also offer pre-releases" (Test versions, marked as pre-release on GitHub).
- `Shell/ShellHost.cs`: passes the setting to the check.

To check:
1. Build: 0 errors, 0 warnings.
2. About > Updates shows "Also offer pre-releases", on. "Check for updates": the result names a pre-release as "(pre-release)" if the newest release is one.
3. Turn it off and check again: "No release to offer" (every release so far is before 1.0). Turn it back on.

#### 3c. Shelf: Clear all (2026-11-25)

Sam (11:30): "add 'clear all' button while continue to the next step." **Status: delivered, waiting for build** (the go-ahead covers 3 and 3b; 4 started at once).

- `Widgets/DynalandWindow.cs`: "Clear all" in the shelf's title row, as the notifications' one (a dim text button, the same string), while the shelf has something; it takes everything off at once (`RemoveMany`), the files untouched; named "Take everything off the shelf (the files stay where they are)" for screen readers. 1 new string (`DynShelfClearAll`).

To check: build; park two files, "Clear all": the shelf is empty (its empty text), the files are where they were.

#### 3b. Shelf: several at once; admin shortcuts on by default (2026-11-25)

Sam (10:52), on Settings > Shortcuts > "Shortcuts in apps running as administrator": "is it possible to turn on this permanently, by default, without breaking shelf functionality? also, add ability to drop multiple files from the shelf." Answer: it already stays on once turned on (saved, and its task needs no new prompt); the shelf is not affected (only the helper runs as administrator; drops reach Machitan itself, which keeps normal rights). Asked how to make it the default; Sam chose **the installer sets it up**.

**Status: delivered, waiting for build and run report.** No new packages; one new setting (`AdminAppShortcutsChosen`, false in a new file); 5 new strings.

- `Widgets/DynalandWindow.cs`, `Shell/ShelfStore.cs`: picking several rows, as in File Explorer (the keys read with GetAsyncKeyState, since Dynaland never takes the keyboard): Ctrl + click picks or lets go, Shift + click picks from the last picked to this one (Ctrl + Shift adds), a plain click still opens. Picked rows are brighter, the title row says "3 selected" and shows a button that takes them off the shelf (`RemoveMany`, one save) and one that selects all or none (from two rows on). A drag of a picked row takes all the picked ones that are still there, in the shelf's order (one that cannot be had is left out and logged); a drag of another row takes only it. After the drop, each one that moved away leaves the shelf. Gone rows can be picked (to take them off) but are never dragged. The picks are forgotten when Dynaland closes.
- `installer/Machitan.iss`: a ticked task, "Machitan's shortcuts also in apps running as administrator", that runs `Machitan.exe --setup-adminkeys` as administrator (Setup is) before the last page; Machitan itself is still started with normal rights.
- `Program.cs`, `Shell/AdminKeys.cs` (`SetUpForInstaller`, `RegisterTaskAsync(askWindows)`): makes the task for the installed copy with no prompt and turns the option on in that user's settings.json; does nothing when the option was turned off in Settings (`AdminAppShortcutsChosen`, set by Settings and by the installer) or when settings.json exists but cannot be read (`SettingsStore.ReadFailed`: never written over).
- `Config/ShellSettings.cs`, `Config/SettingsStore.cs`, `Shell/ShellHost.cs`: the new setting, saved and read; Settings > Shortcuts sets it when the option is turned on or off.
- Known: the task names one Machitan.exe. Installing moves the option to the installed copy; a copy run from Visual Studio then says (in diagnostics.log) that it was turned on for another copy, and needs it turned on again in Settings (which moves it back). Over-the-shoulder installs (a standard user typing an administrator's password) set it up for the administrator's account, not the user's: Windows does not let a standard user's helper see an administrator app's keys anyway.

To check:
1. Build: 0 errors, 0 warnings.
2. Shelf: park three files. Ctrl + click two: they are brighter, "2 selected". Drag one of them to a folder on another drive: both copied. Shift + click from the first to the third: all three. The take-off button: all off, the files untouched. The select-all button: all, again: none.
3. Plain click still opens a file. Close and open Dynaland: nothing picked.
4. Installer (build-installer.cmd): the "Select Additional Tasks" page has the box ticked. After installing: Settings > Shortcuts shows the option on, Windows asked nothing more than Setup's own question, Task Scheduler has Machitan\AdminKeys, and the shortcuts work in an app running as administrator (regedit). Dropping files on the shelf still works.
5. Turn the option off in Settings (Windows asks to remove the task), install again: it stays off.

antislop Delivery Gate (during mode), UI: the picking follows File Explorer's keys; the two new buttons are the title row's small round buttons (the back arrow's look); the count is a dim line next to the title. Nothing decorative. Real data only. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (taking off never touches files; the select button's name says what it will do). R-27 PASS (an item that cannot be had is left out of a drag and logged; the installer step logs and changes nothing on any failure; an unreadable settings.json is never written over). R-32 PARTIAL (as 3: Dynaland never takes the keyboard; the buttons are buttons). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS (picked rows carry "Selected"; buttons named). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

## v0.9.3

### 5. Explorer's flyouts: the spike (2026-11-25)

Sam (2026-11-25): "now, continue." The handoff: prove first what an unpackaged app can suppress; build only that; leave out the rest and say so.

What was known before the spike (web reading, not tried on Sam's PC):
- Windows 11 has no supported way to hide its own volume and brightness flyouts. The old trick (hiding the "NativeHWNDHost" window) is for Windows 10; on Windows 11 the flyout is drawn by Explorer's shell and the trick is unreliable. Not used.
- Volume up, down and mute come through the keyboard as normal keys (VK 0xAF, 0xAE, 0xAD), so Machitan's low-level hook can keep them from Windows and change the volume itself. Not while an app running as administrator is in front (the hook sees nothing then; the admin-keys helper does not take them).
- Brightness keys on most laptops do not come through the keyboard at all (the laptop's firmware tells Windows directly), so the hook likely cannot see them.
- Windows has no low battery, charging or copy/paste flyout of its own that is known (low battery is a notification; charging only changes the tray icon; copy/paste shows only File Explorer's progress window for big copies). The spike checks this on Sam's PC instead of guessing.

**Status: test 1 done (Sam, 13:35: "everything works as intended", with his diagnostics.log).** Temporary: removed again once item 5 is decided. No new packages, no new settings (nothing saved; both probes are off at every start); 6 new strings (`Spike*`, removed with the spike).

- `Shell/FlyoutSpike.cs` (new): the two probes, run from the UI thread.
  - "Log the windows that show": every top-level window of another program that is shown or uncloaked goes to diagnostics.log as "Spike: window shown/uncloaked: class, title (60 characters), program, place and size, visible or hidden, cloaked". When turned on, the windows of explorer.exe, ShellExperienceHost.exe and ShellHost.exe as they are then ("Spike: shell window now"). Also changes of the power source and charging (twice a second, GetSystemPowerStatus) and that the clipboard changed (GetClipboardSequenceNumber; never what is on it). The same window within 500 ms is logged once; at most 40 lines a second.
  - "Machitan handles the volume keys": the hook keeps Volume up, down and mute from Windows; Machitan changes Windows' default speakers itself (2 points a press, rounded to steps of 2 as Windows does; up or down also unmutes; mute toggles), so Dynaland shows it as it shows any volume change.
- `Shell/KeyboardService.cs`: the spike's two sinks (`SetSpikeKeyLog`, `SetVolumeKeySink`). The key log writes only keys that never type text: browser, volume, media and launch keys, F13 to F24, Sleep, and keys with no name (0xFF, 0x00), with key code, scan code, flags and down or up. Never letters, digits or symbols. The volume keys are kept from Windows only in Machitan's own process, after every other rule (a caught shortcut still wins).
- `Shell/ShellHost.cs`: `Spike` (made the first time it is used), disposed at shutdown.
- `SettingsUi/SettingsWindow.xaml.cs`: Settings > About > "Tests for v0.9.3 (temporary)": a note and two switches that follow the probes, not settings.
- `Machitan.csproj`: version 0.9.3. `CHANGELOG.md`: "0.9.3 (in progress)" with the x64 installer names.

To check (Sam):
1. Build: 0 errors, 0 warnings. Settings > About shows "Tests for v0.9.3 (temporary)" with two switches, both off.
2. Turn on "Log the windows that show". Then, a few seconds apart: Volume up, down, mute (and mute again); the brightness keys (Fn + the sun keys); unplug the charger, wait, plug it in; in File Explorer copy a file, cut a file, paste both somewhere.
3. Turn on "Machitan handles the volume keys" and press the volume keys again. Does Windows' own volume flyout still show? Does Dynaland show the level? Does the volume change?
4. Turn both off. Send the "Spike:" lines from `%APPDATA%\Machitan\diagnostics.log`, and say what was seen on screen for each step.

What decides the build: a flyout ships only if its trigger reaches Machitan and Windows' own flyout can be kept away (acceptance: only Dynaland's shows). Volume: ships if step 3 shows no Windows flyout. Brightness: only if the key log shows the brightness keys (then the same as volume, with WMI brightness) and Windows' flyout stays away. Low battery, charging, copy/paste: only if step 2 shows a Windows window that appears for them; otherwise there is no Windows flyout to replace, and they are left out (Dynaland could still show its own, but that is new, not a replacement; ask Sam).

antislop Delivery Gate (during mode), UI: two plain Settings switches with dim second lines, in a section named as temporary, under About; nothing decorative. Real data only: the log writes what Windows reports; the volume is Windows' own. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (both off at every start; turning a switch off gives the keys back at once). R-27 PASS (a hook Windows refuses is logged; a volume key with no speakers is logged and does nothing). R-32 PASS (plain ToggleSwitch, keyboard reachable). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS (switches named by their labels). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

Test 1 results (Sam's diagnostics.log, 13:33 to 13:35; Sam: "everything works as intended"):
- Volume keys: with the log only, Windows' volume flyout showed each time: `XamlExplorerHostIslandWindow` of explorer.exe, 169x61 at 875,1139 (low and centred on the 1920x1200 screen), always the same window (0x70074). With "Machitan handles the volume keys" on, the keys were "kept from Windows", no flyout window showed, and Dynaland showed the level. **Proven: ships (part 5a).** Seen: the log lines of a few presses arrived bunched (the UI thread waited on Core Audio for about 100 ms); the real build changes the volume on a thread of its own.
- Brightness keys: no key line at all (they never reach the hook, as expected), and no new flyout window was logged for them. Windows' brightness flyout cannot be kept away at the keyboard; only by hiding Explorer's window after it shows (test 2).
- Charging: "plugged in, charging" and "on battery" logged at once; no Windows window showed. Copy, cut and paste in File Explorer: three clipboard changes logged; no Windows window showed (only File Explorer's own "Delete File" question, from something else Sam did). Windows has no flyout of its own for these: nothing to hide, so Dynaland's would be new, not a replacement.

### 5. Sam's answers after test 1 (2026-11-25 13:35-13:39)

Asked: the volume-keys switch's default, and whether Dynaland should show new indicators for what Windows has no flyout for. Sam: "On by default"; "add charging, copy, and brightness, and suppress the explorer's brightness flyout."; then "also, suppress the system's original notification flyout".

Told Sam plainly: the brightness keys never reach Machitan, and Windows has no switch to hide its popups, so both hides can only work by hiding Windows' window right after it appears; that may flash, come back, or upset Explorer, so it is tested first (test 2). Planned in two parts: 5a (volume keys for real, with test 2), then 5b (Dynaland's brightness, charging and copy moments, plus whatever test 2 proves: the hides for real, and Dynaland showing new notifications as they arrive, which it does not do today).

### 5a. Volume keys for real, and test 2 (2026-11-25)

**Status: delivered, waiting for build and Sam's test.** No new packages. One new setting (`DynalandVolumeKeys`, **on by default**, Sam's choice; a file without it gets on). Strings: 6 new (`SetVolumeKeys`, `SetVolumeKeysNote`, `SpikeHideFlyout`, `SpikeHideFlyoutNote`, `SpikeHideToasts`, `SpikeHideToastsNote`), 2 reworded (`SpikeNote`, `SpikeLogWindowsNote`), 2 removed (`SpikeVolumeKeys`, `SpikeVolumeKeysNote`).

- `Shell/VolumeKeys.cs` (new): Volume up, down and mute handled by Machitan while the option is on and Dynaland is on screen (otherwise, as with Dynaland off or stepped aside for a full-screen app, the keys are Windows'). The hook keeps the keys from Windows; a thread of its own (MTA) changes Windows' default speakers as Windows would (2 points a press, rounded to steps of 2; up or down unmutes; mute turns mute on or off), connecting again at every press (the default speakers can change), then Dynaland shows the level at once.
- `Shell/KeyboardService.cs`: the volume-key sink is the real one now, and works in the admin-keys helper too (the helper's filter already lets keys reach it only while an app running as administrator is in front). The spike's key log stays for test 2.
- `Shell/AdminKeys.cs`, `Shell/AdminKeysHelper.cs`: while an app running as administrator is in front (when that option is on), the helper keeps the volume keys from Windows and posts them to the shell (`MsgVolumeKey`); the shell tells the helper when to take them (`DataVolumeKeys`, also at the helper's hello). A helper that missed "stop" still has its keys change the volume, and is told again.
- `Widgets/DynalandWindow.cs`: tells VolumeKeys whether Dynaland is on screen; `ShowVolumeNow` shows the new level at once.
- `Shell/ShellHost.cs`: `VolumeKeys`, set from the setting at start and on every settings change; disposed at shutdown (before the keyboard stops).
- `Config/ShellSettings.cs`, `SettingsUi/SettingsWindow.xaml.cs`: Settings > Dynaland > "Volume keys show Dynaland's volume".
- `Shell/FlyoutSpike.cs` (test 2): "Log the windows that show" as before, plus brightness changes as Windows reports them (WMI `WmiMonitorBrightnessEvent`, the route Dynaland's brightness moment would use), with how long after Windows' flyout window showed; no snapshot of the shell's windows any more. "Hide Windows' volume and brightness flyout": when explorer.exe's `XamlExplorerHostIslandWindow` shows small (a third of the screen wide, a quarter high at most), in its screen's lower third and centred, it is hidden at once (`ShowWindowAsync`, never waiting on Explorer); the log says how late (from Windows' event time), how long after the last brightness change, and a quarter second later whether it came back (then hidden again). Explorer windows of the same kind that are big or high up (Alt+Tab, Task View, snap layouts) are left alone. "Hide Windows' notification popups": the same for a `Windows.UI.Core.CoreWindow` titled "New notification" of ShellExperienceHost.exe or ShellHost.exe (English Windows; if Sam's popup has another name, the window log shows it and nothing is hidden).
- `SettingsUi/SettingsWindow.xaml.cs`: About's test section has the three switches.

To check (Sam):
1. Build: 0 errors, 0 warnings. Settings > Dynaland shows "Volume keys show Dynaland's volume", on.
2. Volume up, down, mute: only Dynaland shows the level; Windows' flyout does not show; the volume changes; holding a key keeps changing it. In front of an app running as administrator (regedit), the same (with "Shortcuts in apps running as administrator" on). Turn the setting off: Windows' flyout is back.
3. Settings > About > Tests: turn on "Log the windows that show". Press the brightness keys a few times (Windows' flyout shows).
4. Turn on "Hide Windows' volume and brightness flyout". Brightness keys again: does Windows' flyout stay away, flash, or come back? Alt+Tab, Win+Tab and the snap layouts (hover a window's maximize button) still work?
5. Turn on "Hide Windows' notification popups". Make a notification (Win+Shift+S and snip something: the Snipping Tool notifies). Does Windows' popup stay away or flash? Is the notification in Dynaland's notification list?
6. Turn both hides off: brightness keys and another snip; Windows' flyout and popup come back as before?
7. Turn the log off and send diagnostics.log (from 13:40 on).

What decides part 5b: a hide ships only if the window stays away (no flash worth seeing), comes back normally when turned off, and Alt+Tab, Task View and snap layouts are untouched. If a hide fails, it is left out and said so; Dynaland's moments (brightness, charging, copy) ship either way, as Sam asked. Dynaland's new-notification moment ships only with the popup hide.

antislop Delivery Gate (during mode), UI: one more Settings > Dynaland switch like its neighbours; About's test section keeps its plain switches. Nothing new on Dynaland itself (the volume level it already shows). Real data only: the volume is Windows' own, read back after each change. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (the switch gives the keys back at once; the hides are off at every start). R-27 PASS (no speakers: logged once, nothing changes; a helper that does not answer is logged; a refused hide is logged). R-32 PASS (plain ToggleSwitch rows). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS (switches named by their labels). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### 5a/test 2 results (Sam, 2026-11-25 14:14: "everything works. just, the brightness slider and notifications doesn't showed up in dynaland yet.")

Read from Sam's diagnostics.log (Claude staged it from his Machitan folder):
- Volume keys: "Volume keys: Machitan handles them while Dynaland is on screen" at start; Sam: works. The run was the Visual Studio copy, whose admin-keys option belongs to the installed copy ("turned on for another copy"), so the helper's route for the volume keys was not seen yet.
- Brightness: WMI's `WmiMonitorBrightnessEvent` arrived at every step (100%, 90%, ... with the level), within 0 to about 300 ms of Windows' flyout window showing, either first. With the hide on, the flyout window (the same `XamlExplorerHostIslandWindow` 0x70074, 169x61 or 212x61 at the bottom centre) was hidden 0 ms after Windows showed it, every time, and a quarter second later it was still hidden; Explorer showed it again at every step (so nothing stays stuck when Machitan stops hiding). Alt+Tab ("Task Switching", 1920x1152) and the snap layouts (344x244 high up) were left alone.
- Notification popups: the window is `Windows.UI.Core.CoreWindow` titled "New notification" of ShellExperienceHost.exe, 396x171 at the bottom right (1524,1029 on the 1920x1200 screen), the same window for each popup; first uncloaked, later shown. Hidden 0 ms after Windows showed it, three popups, still hidden a quarter second later.
- Step 6 (hides off again) is not in the log; Explorer and ShellExperienceHost show their window afresh for each flyout and popup (seen above), so nothing is left hidden.

### 5b. The hides for real, and Dynaland's moments (2026-11-25)

**Status: delivered, waiting for build.** No new packages. 4 settings (all on by default; Sam asked for each): `DynalandLevels` (replaces 5a's `DynalandVolumeKeys`, never shipped: volume keys and Windows' volume and brightness flyout), `DynalandNotifications`, `DynalandCharging`, `DynalandClipboard`. Strings: 18 new; removed: the 8 `Spike*` and 5a's `SetVolumeKeys`, `SetVolumeKeysNote`. The spike is gone: **Sam deletes `Shell\FlyoutSpike.cs`** (Claude cannot delete files on his PC; the build fails on it otherwise: it still calls the removed `KeyboardService.SetSpikeKeyLog`).

- `Shell/WindowsFlyouts.cs` (new): hides Windows' volume and brightness flyout (explorer.exe's `XamlExplorerHostIslandWindow`, small, low and centred) and its popups for new notifications (`Windows.UI.Core.CoreWindow` "New notification" of ShellExperienceHost.exe or ShellHost.exe, at the right edge, lower half) the moment they show (`ShowWindowAsync`, never waiting). Each hide must be confirmed: the flyout by a volume or brightness change within 1.5 s before or 0.7 s after; a popup by Dynaland finding the new notification within 2.5 s. Unconfirmed, Windows' window is shown again (unless Windows already took it away itself: its hide or cloak events, counted apart from Machitan's own), so airplane mode or a notification Windows keeps out of its list is never lost. Another title where popups show is logged once (other languages). Hooks only while something is hidden.
- `Shell/BrightnessWatch.cs` (new): WMI's brightness event, off the UI thread; on a screen without it, logged once and not asked again (Windows' flyout then shows again, unconfirmed).
- `Widgets/DynalandWindow.cs`: new closed-pill moments, the newest replacing the one before: brightness (as the volume: sun, bar, number; shown only together with Windows' flyout, within 1 s either way, so the screen dimming by itself shows nothing), the charger (battery glyph by level, "Charging" / "Plugged in" / "On battery", the level; the words follow while it runs, as charging starts a moment after the plug), copy ("Copied", "Files copied", "Files cut", "Picture copied"; only the clipboard's kinds and File Explorer's cut-or-copy mark are looked at, retried for a second while another app holds it; an emptied clipboard shows nothing). A new notification opens the pill a little (360 x 96 DIP) for 5 s: the app's icon and name ("and 2 more" when several came), the title, two lines of the text; pointing at it opens the general page with the list. The notification shown is the newest Windows created in the last 15 s that Dynaland has not shown yet (read at once and every half second while a popup waits; only ids Windows still holds are remembered). The hides apply only while Dynaland is on screen with the option on (the popups also only while Windows lets Machitan read notifications); the clipboard and charger are read with the volume (four times a second / once a second, only while Dynaland is on screen; the first reading after Dynaland shows only sets the start).
- `Shell/NotificationService.cs`: `ReadNow()`.
- `Interop/ClipboardInterop.cs` (new): `GetClipboardSequenceNumber`.
- `Shell/KeyboardService.cs`, `Shell/ShellHost.cs`, `SettingsUi/SettingsWindow.xaml.cs`: the spike removed (its key log, `Spike`, About's test section); Settings > Dynaland gets the four switches; VolumeKeys follows `DynalandLevels`.
- `Config/ShellSettings.cs`: the four settings.

To check (Sam):
1. Delete `Shell\FlyoutSpike.cs`. Build: 0 errors, 0 warnings. Settings > About has no test section; Settings > Dynaland has the four switches, on.
2. Brightness keys: only Dynaland shows (sun, bar, number); Windows' flyout does not show. Let the screen dim by itself (or wait for it): Dynaland shows nothing.
3. Volume keys: as before.
4. Win+Shift+S and snip: Windows' popup does not show; Dynaland opens a little with Snipping Tool's notification (and "Picture copied" before or after it). Point at it: the list. Two notifications at once: "and 1 more".
5. Unplug the charger: "On battery" with the level; plug it in: "Plugged in" or "Charging" with the level.
6. Copy a file, cut a file, copy text, copy a picture: "Files copied", "Files cut", "Copied", "Picture copied".
7. Turn each switch off: Windows' own flyout or popup is back; no charger or copy moment.
8. Full-screen video: Windows' own flyouts show (Dynaland is hidden).

antislop Delivery Gate (during mode), UI: the new closed-pill moments reuse the volume's row (glyph, 4 px bar, number, the camera and mic dots) and its 1.8 s; the notification opens the pill like the "In use now" view (its radius, fade and edge), with the notification rows' look (16 px app icon, dim app line, semi-bold title, dim text). Four plain Settings switches. Nothing decorative. Real data only: levels from Windows (Core Audio, WMI, GetSystemPowerStatus), notifications from Windows' own list, the clipboard's kinds only. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (each switch gives Windows' own back at once; nothing is ever lost: unconfirmed hides are shown again). R-27 PASS (no brightness report: logged once, Windows' flyout shows; a busy clipboard is retried, then nothing shows; an unknown popup title is logged and left alone). R-32 PASS (switches; the moments need no input; the notification page is reached as before). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS (the brightness row and the notification view carry names for screen readers). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### 5c. Popups caught every time; pictures in the notification (2026-11-25)

Sam (14:45): "sometimes the notification showed inside dynaland, sometimes still system's. also, add pictures in the notification."

From Sam's diagnostics.log (run from 14:38): the first popup hidden was at 14:43:48 ("Windows' popups for new notifications are hidden" is logged at the first hide); the popups before it (his snip at 14:40:31 on) were never hidden, and none was shown again for want of a notification (that would be logged). So those popups never passed the window check. The likely cause: part 5b added a place check for the popup window (right edge, lower half) that test 2 did not have (test 2 caught 3 of 3 by class, program and title); the popup window can be shown or uncloaked before it reaches its place (or with no size yet). A popup Windows puts into its window while it is already on screen (no show event at all) is the other possible cause.

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Shell/WindowsFlyouts.cs`: the popup window is known by class, program and title only (the place is used only for the once-per-title note about other titles). It is caught when Windows shows or uncloaks it (as before), when it moves or changes size while on screen (a move-and-size hook scoped to each shell program's process, so the cursor's moves elsewhere never reach Machitan), and by a check four times a second of the shell's CoreWindows (all found once when hiding starts, then from events). A popup only the check saw, with no notification found for it, is left hidden (most likely Windows' empty popup window: showing it again would bring back an empty window); every other unconfirmed popup is shown again as before. A window shown again is left alone until Windows shows it afresh (or takes it away). Test lines ("Windows' flyouts (test): ...", at most 80 a run): each popup hidden, how it was caught (shown, uncloaked, moved, or seen by the check), its place and size, and each one left hidden; to be removed once popups are caught every time.
- `Widgets/DynalandWindow.cs`: for 8 s after a popup, Windows' list is read twice a second and any further new notification also opens Dynaland (Windows may add a second notification to a popup that is already up, without showing its window again). A test line ("Dynaland (test): ...", at most 20 a run, never the app, title or text) for a notification 3 to 15 s old that Dynaland never showed: it came with no popup Machitan saw (Do not disturb, an app whose popups are off, or a popup Machitan missed). The open notification now has the notification's pictures, as its row in the list: its own picture beside the words (40 DIP; round when the notification asks, as a person's photo), and its big picture, else its first picture below the text, under the words (110 DIP, filled and rounded); the view grows from 96 to 212 DIP for it, also when the pictures arrive a moment after the notification (Windows writes them a little later).

To check (Sam):
1. Build: 0 errors, 0 warnings.
2. Several snips (Win+Shift+S), some quickly one after another, and other apps' notifications (a chat message, an email): Windows' popup never shows (a flash at most); Dynaland opens with each, with the screenshot (Snipping Tool) below the words; a person's photo beside the words for a chat message.
3. Send diagnostics.log after a few minutes of this, with what was seen: the "(test)" lines say which way each popup was caught, or that one came with no popup seen.

antislop Delivery Gate (during mode), UI: the open notification takes the list row's own look for pictures (40 DIP picture beside the words, round for a person; big picture filled and rounded under them), so the two match; nothing new elsewhere. Real data only: the pictures are the notification's own, from Windows' notification database. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS. R-27 PASS (no picture: the view stays small; a popup nobody can confirm is shown again, except an empty window only the check saw, which is logged). R-32 PASS. R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS. Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### 5d. Windows' second showing of a popup left hidden (2026-11-25)

Sam (15:03): "it works. however, the system's notifier tends to resend the same notification shortly after dynaland successfully sends them".

From the test lines (run from 14:58): every popup was caught (uncloaked or shown, 0x5048A at 1524,1029 396x171, also 396x353 with three popups stacked). About 6.3 s after each popup Dynaland showed (14:58:50.6 then 14:58:56.9; 14:59:28.1 then 14:59:34.5; 15:02:14.5 then 15:02:20.8), Windows showed the popup window once more: the end of the popup's time, with the same notification. Machitan hid it as a new popup, Dynaland found no new notification, and 2.5 s later Machitan showed Windows' popup again ("Dynaland did not find the new notification in Windows' list; Windows' popup shown again", 14:58:59.4, 14:59:36.9, 15:00:30.6, 15:02:23.4): that was the notification "sent again".

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Shell/WindowsFlyouts.cs`: Machitan remembers when Dynaland last showed each popup window's notification (kept when Windows takes the popup away). A popup window shown within 12 s of that is still hidden at once and Dynaland still looks for a new notification (a real new one is shown and confirmed as before), but when none is found it stays hidden instead of being shown again ("left hidden (it showed 6.3 s after a popup Dynaland showed: most likely the same notification once more)" in the test lines). Known: a notification Windows keeps out of its list that arrives within 12 s of another one stays unseen (it is not in the list either); rare.

To check (Sam): build; snips and other notifications as before, waiting 10 s after each: Dynaland shows each once, Windows' popup never comes back for it.

antislop Delivery Gate (during mode), UI: no UI change (when a hidden window stays hidden). Desktop WinUI: web-only items N/A.
- Block 1: R-26 PASS. R-27 PASS (each popup left hidden is logged with why). R-35 NOT RUN (Claude cannot run on this PC; code inspection). Others N/A (no UI change).
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Status ring: desktops and network cables (2026-11-25)

Sam (22:53): "On a machine with no battery (e.g. Desktop PC) the ring shows a full white rim; on Ethernet connection it shows the plug icon + network name; on Wi-Fi it shows the Wi-Fi icon as today; volume dots remains intact."

Before: with no battery the ring showed only its 22 % track (no fill); on a cable it showed the Ethernet glyph (E839, a screen and cable) and "Ethernet" (a phone over USB showed its connection's name).

**Status: delivered, waiting for build and Sam's test.** No new packages or settings; 1 new string (`RingBatteryUnknown`).

- `Widgets/DuoRingWindow.cs`: three battery states from Windows: a level (the fill, as before), no battery at all (Windows' "no system battery" flag: the whole rim, in the ink, which is white on a dark wallpaper and near-black on a light one, like everything else on the ring), and not known (Windows could not read it: only the track, as before; tooltip "Battery level not known" instead of "No battery"). The cable's icon is a plug, drawn (12 x 17 DIP, two prongs, the head, the cord; Segoe Fluent Icons has no plug: its list has Ethernet, EthernetError, EthernetWarning, WifiEthernet, EthernetVPN, but nothing named Plug), in the ink.
- `Shell/NetworkMonitor.cs`: on a cable, the network's name as Windows' Settings shows it (the connection profile's name, such as "Network 2" or a company's domain), "Ethernet" only when Windows gives none.

To check (Sam): build; on the laptop the ring is as before. On a desktop PC: the whole rim (the log says "Windows reports no battery (a desktop PC); the rim is drawn whole"). A network cable (USB adapter or dock), Wi-Fi off: the plug and the network's name; Wi-Fi as before; the volume dots as before.

antislop Delivery Gate (during mode), UI: the plug is drawn with the Wi-Fi icon's height and weight (strokes 1.6 to 1.8 DIP, round caps) in the same ink brush; the whole rim is the existing fill path at full length. Real data only: the no-battery flag and the network's name are Windows'. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 N/A. R-27 PASS (battery not readable: track only, said so in the tooltip; no network name: "Ethernet"). R-32 N/A. R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; code inspection). R-39 PASS (the tooltip and name say what the rim means). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Quick settings in Windows 11's look (2026-11-26)

Sam (00:19), with two pictures (Windows 11's own quick settings: Wi-Fi wide "POCO X5 5G / Connected", Bluetooth, Energy saver; Live captions, Night light (on), Mobile hotspot, Nearby sharing; Cast, Project, Airplane mode; "Volume - Headphones (Realtek(R) Audio)" 50; Brightness 40; and its bottom band: a red battery and "15%", the cogwheel): "change the Quick Settings flyout to this. 2nd image if the bottom part, after the brightness slider. before the cogwheel, add pencil icon for customization."

Told Sam first: Energy saver, Night light and Nearby sharing are left out of this build: Windows offers apps no supported way to switch them (Energy saver: only `PowerManager.EnergySaverStatus` to read; the known ways to switch are an admin-only registry value, `HKLM\SYSTEM\CurrentControlSet\Control\Power\EcoModeState`, or Windows' internal settings; Night light: only Windows' internal CloudStore data; Nearby sharing: only the CDP registry values). They get their own test before any of them ships. Also found and told: the four Settings > Dynaland switches of part 5b were never saved (SettingsStore writes and reads each setting by name, and they were not added).

**Status: delivered, waiting for build and Sam's test.** No new packages. Settings: `QuickTileOrder` (all tile ids, comma separated; new tiles land at their default place, as FolderOrder) and `QuickTilesHidden` (ids taken off; none by default). 11 new strings (`QsConnected`, `QsNotConnected`, `QsUnavailable`, `QsEdit`, `QsAllSettings`, `QsAdd`, `QsDone`, `QsNothingToAdd`, `QsRemoveTile`, `QsDragToMove`, `QsPercent`).

- `Flyouts/QuickSettingsFlyout.cs`: 392 DIP wide (was 360). Tiles four to a row, 72 DIP tall, 9 DIP apart, 8 DIP corners: a ToggleButton for each switch (WinUI's own checked look is the accent fill with dark text, as in the picture), a Button for Cast and Project; the icon (16) above the name (12, two lines at most). Wi-Fi spans two columns (to the next row when only one is left): its icon (18), the network's name (14 semi-bold; "Wi-Fi" when none) and "Connected", "Not connected", "Off" or "Not available". The sliders as before (the speaker is now a plain icon button, as in the picture). The bottom band (48 DIP, a shade darker with a hairline, as Windows'): the battery (drawn: Windows' outline with the level filled in, red under the status ring's low-battery level, a bolt while charging; "15%"; not shown without a battery; opens `ms-settings:batterysaver`), the pencil (E70F) and the cogwheel (E713, opens `ms-settings:`). The edit mode: tiles do not switch; each has a pin (E77A) to take it off; a tile dragged onto another takes its place (the ones between move over by one); Add (greyed when nothing is off) lists the tiles taken off that this PC has; Done or Escape ends it; closing the flyout ends it too. The tiles taken off and the order go to settings.json at once.
- `Shell/QuickToggles.cs`: Wi-Fi's name also when the PC is connected to a Wi-Fi without internet (any connected WLAN profile), so the tile does not say "Not connected" then.
- `Config/ShellSettings.cs`: `QuickTileIds`, `QuickTileOrder`, `QuickTilesHidden`, their parsers (the folder order's parser now serves both), and Normalize.
- `Config/SettingsStore.cs`: **fix:** `DynalandLevels`, `DynalandNotifications`, `DynalandCharging`, `DynalandClipboard` are saved and read now (a `ReadBool` helper); `QuickTileOrder` and `QuickTilesHidden` too.

To check (Sam):
1. Build: 0 errors, 0 warnings.
2. Win+A: the tiles as in the picture (without Energy saver, Night light, Nearby sharing): Wi-Fi wide with the network's name and "Connected"; each tile switches as before (greyed while Windows works); Cast and Project open Windows' own.
3. The sliders as before; the band: the battery and its level (red under the low level, a bolt while charging), the pencil, the cogwheel (Windows' Settings); the battery opens Windows' battery settings.
4. The pencil: take Bluetooth off (its pin), bring it back (Add), drag a tile onto another, Done. Close and open again (and restart Machitan): the same tiles in the same order.
5. Settings > Dynaland: turn one switch off, restart Machitan: still off.

antislop Delivery Gate (during mode), UI: built from WinUI's own ToggleButton and Button (their states, focus and accent come with them) to Windows 11's own quick settings in Sam's picture; sizes from the picture (at 150 %: tiles about 85 x 70 DIP, 9 DIP apart, 8 DIP corners); the band's battery drawn as Windows' outline. Nothing decorative. Real data only: every tile is a switch Windows reports, the name is Windows' Wi-Fi profile, the battery is Windows' reading. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (the edit mode always has Done and Escape; nothing is lost: a tile taken off comes back with Add). R-27 PASS (no battery: no battery; no tiles left: Add brings them back). R-32 PASS (every control is a button with a name; the pins and Add/Done are reachable by keyboard; moving a tile needs the pointer, the order is otherwise kept). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; text and name checks, code inspection). R-39 PASS (tiles, pins, the battery and the band's buttons have names; Wi-Fi's name says the network and whether it is connected). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Quick settings: the sliders move too (2026-11-26)

Built after a one-line fix (Sam, 00:31: CS1929, `IReadOnlyList<QuickToggle>` has no `Contains` without LINQ, QuickSettingsFlyout.cs line 352: a loop now). Sam (00:42): "now, make the brightness and volume sliders movable"; asked which (the edit mode's order, Dynaland's bars, or a bug): "Quick Settings, edit mode".

**Status: delivered, waiting for build and Sam's test.** No new packages. Setting: `QuickSliderOrder` ("Volume,Brightness" by default, parsed as the other orders). 1 new string (`QsDragSliderToMove`).

- `Flyouts/QuickSettingsFlyout.cs`: the sliders are added in their order (every screen's brightness row together, as one). In the edit mode each slider row takes no input, shows a gripper (E76F) on its right, and can be dragged onto the other slider to take its place (tiles and sliders do not mix: each only accepts its own kind).
- `Config/ShellSettings.cs`, `Config/SettingsStore.cs`: `QuickSliderIds`, `QuickSliderOrder`, its parser, Normalize, saved and read.

To check (Sam): build; Win+A, the pencil: drag the brightness row onto the volume row: brightness first; Done; close, open, restart: still so. A tile dropped on a slider (or a slider on a tile) does nothing.

antislop Delivery Gate (during mode), UI: the edit mode's slider rows get Windows' gripper glyph, nothing else new. Real data only (no change). Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-26 PASS (Done and Escape as before). R-32 PASS (moving needs the pointer, as for the tiles). R-35 NOT RUN (Claude cannot run on this PC; code inspection). R-39 PASS (the rows keep their names; the gripper's tooltip says what to do). Others N/A or as before.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Quick settings: the Wi-Fi list (2026-11-26)

Sam (06:44): "also, how i can switch to another wifi?" Two ways offered (Windows' own Wi-Fi settings, or Machitan's own list inside Win+A). Sam (06:48): "2nd option. but with arrow/chevron to access it."

Found first: since Windows 11 24H2 an app may only list Wi-Fi networks while "Let desktop apps access your location" is on (Settings > Privacy & security > Location); otherwise `WiFiAdapter.RequestAccessAsync` answers DeniedBySystem (and the WLAN API error 5). Windows asks once per app, and shows its location icon while an app looks for networks. So the list says so plainly when it is off and opens that setting; nothing is looked at once the list closes.

**Status: delivered, waiting for build and Sam's test.** No new packages, no new settings. 36 new strings (`QsWifiNetworks`, `QsBack`, `Wifi*`).

- `Shell/WifiList.cs` (new): Windows' Wi-Fi API (Windows.Devices.WiFi). Access (not Allowed: NoLocation, logged once), the first adapter, `ScanAsync`, `NetworkReport` grouped by name (the strongest access point; every hidden network is one "Hidden network"; Wi-Fi Direct and ad hoc left out, as in Windows' list), the connected network and whether it reaches the internet (`NetworkAdapter.GetConnectedProfileAsync`), `ConnectAsync` (Windows' saved key first; then a typed key as a `PasswordCredential`, with a user name for work or school networks and the name for a hidden one), `Disconnect`, `AvailableNetworksChanged` followed only while the list is open. Secured and enterprise are read from `NetworkAuthenticationType` by number (Owe is 12, SDK 19041). The log has counts and results only, never a network's name.
- `Flyouts/QuickSettingsFlyout.Wifi.cs` (new, the same class): the chevron (E76C; a Button 40 DIP wide, 2 DIP from the switch, WinUI's `AccentButtonStyle` while Wi-Fi is on and `DefaultButtonStyle` while off, so it matches the switch's fill). The list replaces the tiles and sliders (the band stays): back (E76B), "Wi-Fi", look again (E72C), Windows' Wi-Fi switch (a ToggleSwitch that waits for Windows as the tiles do); a thin moving bar while Windows looks; the networks (signal bars E872/E873/E874/E701 over a faint E701, a lock E72E when secured, the name, "Connected, secured", "No internet, open", "Secured" and the like); a network opens with "Connect automatically" (on, as in Windows) and Connect, or Disconnect for the connected one; Connect tries Windows' saved key first and asks for the key only when that does not work (a user name and password for work or school networks, the name first for a hidden network); what went wrong shows under the name. When nothing can be listed it says why: Wi-Fi off, Wi-Fi not available, no location access (with "Open location settings", `ms-settings:privacy-location`), no adapter, Windows failed, still looking, none found. "More Wi-Fi settings" opens `ms-settings:network-wifi`. While open, Windows' list is read again every 4 s and Windows looks again every 30 s; nothing moves while a network is open (a key may be half typed). Escape: drops a key or name being typed, then back to the tiles, then closes. The page is min(432 DIP, 75 % of the screen minus the band), at least 260.
- `Flyouts/QuickSettingsFlyout.cs`: the Wi-Fi tile is the switch plus the chevron (the edit mode moves them as one tile); `ShowSized` and `Rebuild` know the list (Rebuild keeps it as it is); `ReadSwitch` is shared by the tiles and the list's switch; `SwitchAsync` takes the state asked for; the pencil from the list goes to the edit mode.

To check (Sam):
1. Build: 0 errors, 0 warnings.
2. Win+A: the Wi-Fi tile has a chevron on its right, filled with the accent while Wi-Fi is on; the left part still switches Wi-Fi.
3. The chevron opens the list. The first time Windows may ask whether Machitan may use the location; the flyout closes when Windows asks: answer, then open the list again. With location for desktop apps off: the message and "Open location settings".
4. The networks: the connected one first, the rest by signal, a lock on the secured ones; the thin bar moves while Windows looks; the round arrow looks again.
5. A network Windows knows: Connect connects without asking. A new one: Connect asks for the key; a wrong key says so; the right one connects (and Windows keeps it in its known networks). Disconnect on the connected one (Windows may connect again by itself to a known network set to connect automatically).
6. The switch at the top: Wi-Fi off (the list empties: "Wi-Fi is off") and on (it looks again).
7. Back, or Escape: the tiles again. "More Wi-Fi settings": Windows' page.

antislop Delivery Gate (during mode), UI: built from WinUI's own Button, ToggleSwitch, ProgressBar, ProgressRing, CheckBox, TextBox and PasswordBox (their states, focus and accent come with them), to Windows 11's own quick settings Wi-Fi list (chevron, back, switch, rows with bars and a lock, Connect at the right, "More Wi-Fi settings" at the bottom). Nothing decorative. Real data only: every network, its bars, lock and state are Windows' report; nothing is shown that Windows did not report; empty states say why. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (back, Escape and Cancel everywhere; a typed key is dropped when its step closes). R-27 PASS (off, not available, no location, no adapter, failed, looking, none found: each its own message). R-32 PASS (every row, button and box is reachable by keyboard; Enter sends the key or name). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; code inspection). R-39 PASS (each row's name says the network and its state; the chevron says "Show Wi-Fi networks"; the boxes have visible labels). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Widgets, part 1: the sidebar and the text note; corner widgets are Indicators (2026-11-26)

Sam (07:24): "1. Make sidebar so i can place widgets. also, made widgets also placed at anywhere in desktop. 'Corner Widgets' needs new name though. 2. Synced lyrics in Dynaland. 3. Text note widget (see no. 1). 4. Ability to save links and notes in the Shelf." Asked: the sidebar: "Both, as a setting"; widgets on the desktop: "On the desktop" (behind windows); the name: "well, both info line and status ring aren't 'widgets' actually", then "Indicators"; lyrics: "LRCLIB online". The first widgets: "Clock and calendar, Weather, Now playing, Text note, focus timer/pomodoro, RCS news [RSS, assumed], time and date (clock only), system usage, photo gallery"; (07:37) "also, made those widgets optional". Plan told to Sam: 1 sidebar + text note + rename; 2 widgets on the desktop (spike first: Show desktop); 3 lyrics; 4 the shelf; 5 and 6 the other widgets in two batches. Each part is reported and waits for his go-ahead.

**Status: delivered, waiting for build and Sam's test.** No new packages. Settings: `SidebarOn` (off), `SidebarDocked` (off: slides in), `SidebarLeft` (off: right), `SidebarEdgeHover` (on). New file widgets.json (the widgets added, in order, with their own data; nothing is added by itself). 26 new strings; `SetPageWidgets` is now "Indicators" ("Indikator") and `CmNoneAbout` "No indicators." (the code keeps its CornerWidget names).

- `Shell/WidgetStore.cs` (new): widgets.json (`{"Widgets":[{"Id","Kind","Data":{...}}]}`), at most 30, a value at most 20,000 characters. Kinds this version does not know are kept as they are and not shown. As the pins and the shelf: a file that cannot be read is never written over (a copy is kept, the sidebar says so). `Changed` only for adds, removals and moves; a widget's own data is saved without it.
- `Widgets/WidgetViews.cs` (new): `WidgetView` (a widget's content, its name and icon, start/stop, save, focus) and `NoteWidget` (a TextBox, Enter for new lines, saved 0.8 s after the last key, when it loses the keyboard, when the sidebar hides and at exit).
- `Widgets/SidebarWindow.cs` (new, a FlyoutWindow): 360 DIP wide, the free area's full height, 8 DIP from the edges, in the bar's fill. Top: "Widgets", + (the kinds: Text note), the pin (dock or let it slide in), the cogwheel (Settings > Widgets). Each widget in a card (icon, name, the ... menu: Move up, Move down, Remove; removing one with typed text asks first). Slides in: opens when the pointer rests 0.4 s at the edge of the bar's screen, at least 96 DIP away from the free area's top and bottom, never while a mouse button is held or a full-screen app is in front, and without taking the keyboard; it hides 0.6 s after the pointer left it, unless it was clicked (then a click elsewhere hides it); Escape hides it; it opens again only after the pointer left the edge. Docked: always shown, without taking the keyboard, hidden while a full-screen app is in front; Escape and clicks elsewhere leave it.
- `Widgets/SideStrip.cs` (new): the docked sidebar's AppBar at the left or right edge (made as TopStrip; its messages also go through AppBarRelay).
- `Flyouts/FlyoutWindow.cs`: `PresentAt(rect, activate)`, so a flyout that takes focus can show without taking it.
- `Shell/ShellHost.cs`: `WidgetItems` (loaded at start), the sidebar made after Dynaland, `ShowSidebar()`, stopped and closed at exit. `Config/*`: the four settings. `Interop/Shell32.cs`: ABE_LEFT, ABE_RIGHT. `Core/AppPaths.cs`: `WidgetsFile`.
- `SettingsUi/*`: the "Widgets" page after "Indicators": the sidebar on or off, the side, slides in or docked, opening by pointing, "Show the sidebar", and how widgets are added.
- README: "Indicators" (was "Corner widgets") and a "Widgets" section.

Not yet: Win+W (Windows keeps it for its own widgets board; taking it only while the sidebar is on needs a change in the keyboard hook: asked Sam). The sidebar does not slide (no animation yet).

**After Sam's first test (09:48, two screenshots, docked):** "fix these. also, make the sidebar resizable." The + menu and the ... menu opened left of the sidebar, their right edge at the strip's left edge. Cause: a WinUI menu is a window of its own, and Windows keeps it inside the screen's free area; the docked sidebar's strip is outside it. Fix (v093-11): the sidebar's menus and the remove question are kept inside the sidebar's own window (`ShouldConstrainToRootBounds`), under their button's right edge; the note has its own cut/copy/paste menus kept inside too. Resizable: `SidebarWidth` (280 to 640 DIP, 360 by default): drag the sidebar's inner edge (a 6 DIP strip with the left-right pointer; the outer edge stays; docked, the strip is made that wide when the drag ends); double-click it for 360; also a Width slider in Settings > Widgets. Tooltips may still open beside a docked sidebar (they cannot be kept inside): to check. Asked about the Wi-Fi list without location: no way around it (Windows' own rule; also Sam's rule: no working around a denied permission); offered a list of Windows' saved networks to connect to, which needs no location (WlanGetProfileList and WlanConnect are not on Microsoft's list of blocked calls; to test).

To check (Sam):
1. Build: 0 errors, 0 warnings.
2. Settings: "Indicators" (the info line and the status ring, as before) and "Widgets" after it. Turn the sidebar on.
3. Rest the pointer at the right edge of the screen (middle height): the sidebar opens; move away: it hides. Near the top-right corner (a window's close button) it does not open.
4. +, Text note: a note with the keyboard in it; type; close and open the sidebar, restart Machitan: the text is there. Add a second note; Move up/down; Remove one with text (it asks).
5. Settings: Left; Docked: the sidebar stays, a maximised window stops beside it, the indicators in the corners move beside it; the pin in the sidebar switches back to sliding.
6. A full-screen video: the docked sidebar goes away and comes back.

antislop Delivery Gate (during mode), UI: the bar's own fill and Machitan's flyout box (as Win+A); cards a shade lighter with a hairline; WinUI's own Button, MenuFlyout, Flyout and TextBox (their states and focus come with them). Nothing decorative; no widget is added by itself. Real data only: a note is what the user typed. Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-26 PASS (a removal that loses text asks first; Escape hides). R-27 PASS (no widgets: says how to add one; widgets.json unreadable: says so). R-32 PASS (every button has a name and is reachable by keyboard once the sidebar has it; Show the sidebar gives it the keyboard). R-33, R-34 PASS. R-35 NOT RUN (Claude cannot run on this PC; code inspection). R-39 PASS (buttons and the note box have names; the ... menu says which widget). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Sidebar tips, Win+A closing on Machitan presses, saved Wi-Fi networks (2026-11-26, v093-12)

Sam (11:26, a screenshot of "Widget settings" showing beside the docked sidebar): "fix this. also, do your roundabout, continue to the other rounds, and close Action Center if other elements are clicked." Read as: the tooltip fix; "roundabout" = the saved-networks fallback offered for the Wi-Fi list without location; then go on with parts 2 to 6; and Machitan's Win+A flyout (the "action center in Win+A" of 0.9.2) closes when another part of Machitan is pressed. Told Sam this reading.

**Status: delivered, waiting for build and Sam's test.** No new packages, no new settings. 4 new strings.

- `Widgets/SidebarWindow.cs`: no WinUI tooltips (a tooltip is a window of its own and Windows kept it inside the free area, beside the docked sidebar, like the menus before). The header buttons and each card's ... show their name in a tip drawn inside the sidebar (a Popup with ShouldConstrainToRootBounds): under the button, right-aligned, after 0.5 s of pointing or at once when the keyboard reaches it; gone at a press, when the pointer leaves, and when the sidebar hides; Windows' tooltip colours, dark or light.
- `Flyouts/FlyoutWindow.cs`: `CloseOnMachitanPress` (off by default). While such a flyout is open, every 30 ms: a new press (left, right or middle button) outside it, on a window of Machitan's own (by its owner's process), closes it, as a click on another app does by taking the keyboard. Not a press on a WinUI menu or tip window (class Xaml_WindowedPopup...). The press is kept as the closing click, so TakeClosingClick still works for openers. `Flyouts/QuickSettingsFlyout.cs`: on.
- Saved Wi-Fi networks: `Interop/Wlan.cs` (WlanGetProfileList, WlanConnect by profile, WlanDisconnect), `Shell/WifiList.cs` (`WifiSaved`), `Flyouts/QuickSettingsFlyout.Saved.cs` (new). When Windows refuses the list for lack of location access, the Wi-Fi list shows: why (and "Open location settings"), then "Saved networks": each with the Wi-Fi sign without bars (nothing nearby is measured), its name, "Saved" or "Connected" (from Windows' network list, every 2 s); open: Connect (Windows connects in the background; the list waits up to 15 s for Windows to report that network, else "Windows could not connect to it. It may be out of reach."), or Disconnect. With no saved network, the location note stays as before. Not a way around Windows' rule: these calls are not on Microsoft's list of calls that need location, and nothing nearby is looked at.

To check (Sam):
1. Build.
2. Docked sidebar: point at +, the pin, the cogwheel, a card's ...: the tip shows under the button, inside the sidebar.
3. Win+A, then click the bar (an app, Start), Dynaland or an indicator: Win+A closes. A click inside Win+A (also its Add menu in the edit mode) does not.
4. Location off: Win+A > Wi-Fi chevron: the saved networks; Connect one in reach (it connects; "Connected"); one out of reach (after 15 s: may be out of reach); Disconnect.

### Widgets, part 2: widgets on the desktop (2026-11-26, v093-13)

Sam asked: "made widgets also placed at anywhere in desktop", and chose "On the desktop" (behind the windows, like Windows 7 gadgets). Started after Sam's "continue to the other rounds" (11:26).

**Status: delivered, waiting for build and Sam's test.** No new packages, no new settings. 3 new strings; `SbEmpty` now says "No widgets in the sidebar yet".

- `Shell/WidgetStore.cs`: each widget has a place (`Place`: "Sidebar" or "Desktop", read and written by name) and, on the desktop, its window's top-left corner (`X`, `Y`, physical pixels). `SetPlace` (Changed), `SetPosition` (no Changed). Move up and down step only over the sidebar's widgets.
- `Widgets/DesktopWidgetWindow.cs` (new, a FlyoutWindow that is not on top and not closed by clicks elsewhere or Escape): the widget in a card in the bar's fill, 320 DIP wide, its content 200 DIP tall (`WidgetView.DesktopHeightDip`); name row with the ... menu (Move to the sidebar, while the sidebar is on; Remove, asking first when it holds typed text). Drag it by the name row; when let go it is kept inside its screen's free area and its place is saved. Behind every other window: placed at the bottom of the stacking order, and every stacking change asked of it (a click that gives it the keyboard) is turned into "bottom" (WM_WINDOWPOSCHANGING). A new one goes 24 DIP in from the free area's top-right corner (left of a right-hand sidebar), each next one 28 DIP further. The first time, a test line says whether it is in front of Windows' desktop window (GetShellWindow), walking the stacking order.
- `Widgets/DesktopWidgets.cs` (new): a window for each widget on the desktop, made and closed as the store changes; started after the sidebar, stopped and closed at exit. They show whether or not the sidebar is on.
- `Widgets/SidebarWindow.cs`: widgets on the desktop are not in the sidebar; each card's menu has "Move to the desktop". `Flyouts/FlyoutWindow.cs`: `onTop` (constructor) and `OnRawMessage` for derived windows. `Interop/User32.Desktop.cs` (new): GetShellWindow, GW_HWNDNEXT.
- Show desktop: Machitan's Win+D and the bar's desktop strip minimise the apps' windows only, so the widgets stay and show. Windows' own Show desktop (if anything still calls it) was not tried.

To check (Sam):
1. Build.
2. Sidebar: a note's ... > Move to the desktop: it leaves the sidebar and shows near the top right of the screen, behind open windows.
3. Drag it by its name row; restart Machitan: it comes back there.
4. Click into it and type: it takes the keyboard but stays behind the other windows. Win+D: the apps go, the note stays.
5. Its ... > Move to the sidebar: back in the sidebar with its text. Remove with text: it asks.
6. Your log: the line "Desktop widget (test): ..." (in front of Windows' desktop window, or not).

### Synced lyrics in Dynaland (2026-11-26, v093-14)

Sam asked (07:24): "Synced lyrics in Dynaland"; source: "LRCLIB online", off until turned on.

**Status: delivered, waiting for build and Sam's test.** No new packages. Setting `DynalandLyrics` (off). 2 new strings.

- `Shell/LyricsService.cs` (new): LRCLIB's search (https://lrclib.net/api/search?track_name=&artist_name=; no key; a User-Agent naming Machitan and its page, as LRCLIB asks), once per song as it starts; the answer with synced lyrics whose length is within 2 s of the song's (closest wins). LRC lines parsed ("[mm:ss.xx]", several times on one line, ':' as decimal mark; tags like [ar:] left out), sorted; the line at a time by binary search. Found and not-found songs remembered (64) while Machitan runs. 10 s timeout. The log has line counts and failures only, never a song's title or artist.
- `Widgets/DynalandWindow.Lyrics.cs` (new, the same class): asks on each new song (its TrackKey) while the setting is on and the app reports a position (HasTimeline); a 200 ms tick while it plays (the line shows 150 ms early); the pill's music line shows the line being sung in place of "title - artist" (an empty line, a pause in the singing, shows the title again); the player shows it in the accent colour under the artist. Turned off: the lookups stop and the title comes back.
- `Widgets/DynalandWindow.cs`: the player's lyric line, the tick, ApplyMedia and the settings change call FollowLyrics; closing stops the tick and cancels a lookup. `Config/*`, `SettingsUi/SettingsWindow.xaml.cs`: the switch (Settings > Dynaland > Synced lyrics, with what is sent where). README: the Dynaland section says it.

To check (Sam):
1. Build.
2. Settings > Dynaland > Synced lyrics on. Play a known song in Spotify (or another app that shows a position in Dynaland's player): within a moment the pill shows the line being sung, changing in time; the player shows it under the artist.
3. Pause: it stops; seek: it follows. A song LRCLIB does not have: the title as before (log: "Lyrics: none with synced lines for this song.").
4. Turn it off: the title comes back.

### Lyrics: WACUP, local .lrc, a pill as wide as the line (2026-11-26, v093-15)

Sam (13:06): "does lrclib works with WACUP?" Yes (its title and artist through Windows' media controls, its position and length through Winamp's messages), with two caveats told: tags must match LRCLIB; a jump in WACUP's own window may not reach Windows' controls. Offered a re-read and a local .lrc. Sam (13:14): "yes (local .lrc is used as fallback). plus, make the width adaptive to the lyrics."

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Shell/MediaService.cs`: `CheckWinampPosition()` (a Winamp-style player's position and length read again; Changed when more than a second away from where it was expected) and `PlayingFile()`.
- `Interop/WinampInterop.cs`: `TryGetPlayingFile`: IPC_GETLISTPOS (125), then IPC_GETPLAYLISTFILEW (214), which answers with the address of the path in the player's memory; read there with read access only (OpenProcess PROCESS_VM_READ, ReadProcessMemory, in pieces that never cross a 4 KB page, up to 32,767 characters). Only full local paths count (not streams). The class's description now says so.
- `Shell/LyricsService.cs`: `ReadLocalAsync`: the .lrc with the song file's name next to it, used when LRCLIB has none or cannot be asked. The log never names the file.
- `Widgets/DynalandWindow.Lyrics.cs`: the song's file is taken as the lookup starts; the tick reads a Winamp-style player's position every second; while a lyric line shows, the pill may widen to 470 DIP (at the standard width; never wider than Dynaland's own width) and its text to 360 DIP (music: 270 and 160), and narrows back when the title shows; each new line re-measures the pill (Refresh animates the width). `Widgets/DynalandWindow.cs`: ApplyWidth sets the widths through `ApplyLyricWidth`.

To check (Sam):
1. Build.
2. WACUP, a song LRCLIB has: lines in time; drag WACUP's own seek bar: within a second the lines follow.
3. A song LRCLIB lacks, with "Song.lrc" next to "Song.mp3": its lines (log: "lines from a local .lrc file").
4. Long and short lines: the pill grows and shrinks with them; between lines (title) back to the music width.

### Lyrics: more ways to find a song on LRCLIB (2026-11-26, v093-16)

Sam (13:25): "is i possible for LRCLIB to give lyrics just from the song title/file name?" Yes: LRCLIB's search takes track_name alone, or q (keywords across title, artist and album). Offered a chain; Sam (13:26): "yes".

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Shell/LyricsService.cs`: `FindAsync` now makes up to three searches, each only when the one before found nothing: title and artist (when there is an artist); the title alone without bracketed parts ("(Remastered)", "[Live]"); for a Winamp-style player, the song file's name as keywords (q), without folder, extension, a leading track number ("01 - ", "01. ", "1-01 ", "07 "; not "7 Rings" or "1979 - ") or bracketed parts. Every answer must still match the song's length within 2 s. The result (also "none") is remembered per song; a failed request is not, so the song is asked again next time. The log says which search found it (or how many found nothing), never the song. The local .lrc stays the last fallback.
- `Widgets/DynalandWindow.Lyrics.cs`: passes the song's file to the search.

To check (Sam): a WACUP file with a wrong or missing artist tag, or a messy title: its lines (log: "lines found (by title)" or "(by file name)").

### Lyrics: room for long lines; a softer trapezoid (2026-11-26, v093-17)

Sam (13:29, a screenshot of a long lyric line cut off in the pill, trapezoid, width 360): "for some width, there's still not enough room". (13:30): "the trapezoid shape's corners are too sharp". His log shows v093-14 and v093-15 built and running (lyrics found and shown), so v093-12 to v093-15 build; v093-16 not built yet ("lines found" has no "(by ...)").

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- Why it was cut: the lyric pill was kept 28 DIP narrower than the open views (room = stage - 2 x 10 - 8, wrongly counting the curves inside the stage), and its text 110 DIP narrower than the pill (scaled with the width), though the picture, play state and gaps take 76 DIP. At width 360 that left 233 DIP for the line.
- `Widgets/DynalandWindow.Lyrics.cs`: a lyric line's pill may now be as wide as the open views (the stage; its curves then sit where the open views' do); the trapezoid as wide as its slanted top fits in the window (stage + 2 x (Pad + EarRadius - reach) - 2; 323 DIP at width 360). The text gets the pill less what the row's other visible parts measure (picture, play state, camera and microphone dots) and the gaps, worked out at each new line. A line still too long gets smaller in half steps down to 10 (from 12); still too long, it slides once: its start for a fifth of the time left before the next line, the slide over three fifths, then its end stays (the last line: 4 s; 1 to 15 s). The title keeps its 12 and its round-and-round slide. The 470/360 lyric caps are gone (they never applied: the stage was always narrower).
- `Visuals/Marquee.cs`: `Show(text, smallestSize, slideOnceWithin, again)`: shrinking (only with a cap) and the one-time slide; `Text` works as before.
- `Widgets/DynalandWindow.cs`: trapezoid radii 22 (bottom corners, was 8) and 18 (curves into the screen's edge, was 8). A slanted side turns about 56 degrees at each corner, so a curve of radius R reaches only R x 0.53 along its lines; 22 and 18 reach as far as the standard notch's 12 and 10. DrawSilhouette's limit on the curves now follows the slant (each curve at most half the side, the corners at most half the bottom; for upright sides the same as before). The top band of the window's outline uses the real reach (TrapezoidReach). A shape change while a lyric line shows re-measures the pill.

To check (Sam):
1. Build.
2. Trapezoid, width 360, the same song: the long line fits (perhaps a little smaller), or slides once to its end and stays there until the next line.
3. Standard notch: the pill can grow to the open Dynaland's width; the island too.
4. The trapezoid's corners: soft at the bottom and where it meets the screen's edge; opening and closing still smooth.

antislop Delivery Gate (during mode), UI: no new parts; the trapezoid's own curves made rounder (as soft as the standard notch's), the lyric line's room and size. Real data only (no change: the line is LRCLIB's or the .lrc's). Dials unchanged. Desktop WinUI: web-only items N/A.
- Block 1: R-02 PASS. R-17, R-18, R-28, R-36, R-38 PASS. R-33, R-34 PASS (10 is the smallest, still readable; past that it slides rather than shrinks). R-35 NOT RUN (Claude cannot run on this PC; the shape was drawn from the same formulas in Python and compared with the old one and the standard notch). Others N/A.
- Block 2: PASS. Block 3: dials kept. Block 4: C-1 to C-5 PASS.

### Docked sidebar height; desktop widgets after Win+D (2026-11-26, v093-18)

Sam (13:46): "add those options: if the sidebar is docked, either it's full vertically side-to-side, or leave some room for Indicator(s)". (13:49): "the desktop's widgets is still hidden when Win+D is pressed". Before: the docked sidebar started below Machitan's top strip while the indicator of its corner stood beside it in the strip, so neither had the corner.

**Status: delivered, waiting for build and Sam's test.** No new packages. Setting `SidebarLeaveRoom` (off = full height). 4 new strings.

- Height (Settings > Widgets > Height when docked: Full height / Leave room for indicators; only while docked). `Widgets/SidebarWindow.cs` WantedRect, docked: from the top of Machitan's top strip (or the free area) to the bottom of its bottom strip (or the free area), 8 DIP in; leaving room: 8 DIP past the row of indicators in its side's top and bottom corners (`ShellHost.CornerRowRect`, from their windows). `RoomEdge(left)`: while leaving room, the indicators of that side's corners line up from the strip's outer edge (the screen's edge) instead of the free area's (`ShellHost.CornerSideEdge`, used in `CornerWidgetWindow.Place`), so they keep the corner above or below the sidebar; at full height they stand beside it, as before. `ShellHost.LayoutCorners` ends with `FollowCorners()` (the sidebar follows the indicators); the strip's cover raises the docked sidebar too (`KeepOnTop`).
- (Replaced in v093-19: Win+D is now caught and Machitan's own Show desktop runs.) Win+D: Sam's log says Windows owns Win+D (error 1409, left to Windows), so it is Windows' Show desktop, which puts the desktop in front of every normal window, not Machitan's (which minimises). The v093-13 note ("Win+D minimises the apps") was wrong for this PC. `Widgets/DesktopWidgets.cs`: a foreground event hook (other programs only); when the window in front is the desktop ("Progman" or "WorkerW") and no app window (one the bar shows, not minimised, not always-on-top) is in front of it, the widgets go always-on-top (`DesktopWidgetWindow.SetAboveDesktop`; its "stay at the bottom" rule pauses); another program's window in front, or every second an app window in front of the desktop again, sends them back to the bottom. Clicks in a widget (Machitan's own window) change nothing. As Rainmeter's "on desktop" skins. Also after every window is minimised and the desktop is clicked. One log line each way.

To check (Sam):
1. Build.
2. Docked, Full height: the sidebar from the top of the screen (8 DIP) to the bottom; the status ring stands left of it in the top strip.
3. Leave room for indicators: the status ring goes to the screen's top-right corner, and the sidebar starts 8 DIP below it. Move the ring to the bottom right: the sidebar ends above it. The info line at the top left: no change on the right.
4. A desktop widget, Win+D: it stays on the desktop; click into it and type; Win+D again (or click an app on the bar): it goes back behind the windows. Log: "Desktop widgets: the desktop is in front of the windows ..." and "... back behind the windows."

### Win+D: Machitan's own Show desktop (2026-11-26, v093-19)

Sam's test of v093-18 (14:17): "1. All windows showed, with note widget in the desktop 2. Win+D pressed, only note widget showed. 3. Win+D again, note widget dissapreared. 4. Win+D again, back to the no. 1". His log: at each press "in front of the desktop", then 0.4 s later "back behind", right when Windows put Explorer's own (hidden) taskbar in front; and Windows' toggle took three presses for a round, as if the widget's moves in the stacking order had ended its "desktop shown" state.

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Shell/HotkeyActions.cs`: Win+D is caught in the keyboard hook when Windows keeps it (like Win+A, Win+N, Win+X, Win+Tab), and runs Machitan's Show desktop, the bar's strip's: the apps' windows are minimised, the next press brings back exactly those, in their order. The desktop widgets are not touched, so they stay in view; nothing moves them in the stacking order.
- `Widgets/DesktopWidgets.cs`, `Widgets/DesktopWidgetWindow.cs`: back to v093-13 (the foreground hook and "in front of the desktop" taken out).

To check (Sam):
1. Build. Log: "Owned by Windows, caught in the keyboard hook instead: ... Win+D".
2. Windows open, a note on the desktop. Win+D: the windows go (they minimise), the note stays. Win+D again: the same windows come back, the note behind them. Every press does one of the two.
3. Win+D, then click an app on the bar: that app comes back; the next Win+D minimises again.

### Resizable widgets (2026-11-26, v093-20)

Sam (19:56): "everything works. continue." So v093-17 (lyrics room, trapezoid corners), v093-18 (docked sidebar height) and v093-19 (Win+D) build and work. Then (19:57): "oh btw, make the widgets resizable". Done before Part 4 (Shelf links and notes, started: read only).

**Status: delivered, waiting for build and Sam's test.** No new packages or settings. 2 new strings.

- `Shell/WidgetStore.cs`: each widget keeps `Width` (a desktop card's width, DIP) and `Height` (its content's height, DIP, on the desktop and in the sidebar); null = standard; clamped to 200..1000 and 60..1000. `SetSize(id, width, height)` saves without Changed. Sizes stay when a widget moves between the sidebar and the desktop.
- `Widgets/DesktopWidgetWindow.cs`: 8 grips inside the card (the window is cut to it): 6 DIP edges, 10 DIP corners, with the resize pointers (`SizeGrip(shape)`). Dragging moves the dragged edges only (left/top move the window), within the limits; let go: the size is kept and the spot kept on screen. Double-click a grip: standard size (320 wide, 200 tall content), top-left corner kept. The card's content always fills its height (`SetFixedHeight(true)`).
- `Widgets/SidebarWindow.cs`: each card's content sits in a box of its own; a 6 DIP grip on the card's bottom edge sets its height (pointer moves in DIP, so no scale); let go: kept. Double-click: as tall as its content again (the note: 120 to 400 DIP, growing with its text).
- `Widgets/WidgetViews.cs`: `SetFixedHeight` (the note's box fills a given height, or grows 120..400 as before). `Widgets/SizeGrip.cs`: any resize pointer.

To check (Sam):
1. Build.
2. A note on the desktop: drag each edge and corner; the left and top ones move the card's other side; it stops at the limits. Restart Machitan: the size is kept. Double-click an edge: standard size.
3. A note in the sidebar: drag its card's bottom edge; the text box fills the height and scrolls. Double-click: back to growing with the text.
4. Move a resized note between the desktop and the sidebar: its height goes with it.

### Part 4: links and notes on the Shelf (2026-11-26, v093-21)

Sam (07:24, item 4): "Ability to save links and notes in the Shelf." Built after the resizable widgets (v093-20).

**Status: delivered, waiting for build and Sam's test.** No new packages or settings. 10 new strings, 3 changed (DynShelfEmpty, SetPrivacyShelf, SetShelf "Shelf").

- `Shell/ShelfStore.cs`: items of three kinds (`ShelfItem`: File, Link, Note; `Key` unique: a file's path itself, "link:" + address, "note:" + id). shelf.json entries: `{"Path"}` (as before), `{"Link", "Title"?}`, `{"Note", "Id"}`; an entry of none of these makes the file unreadable (read-only run, a copy kept), as before. Links: absolute http or https only, one address with no spaces, at most 4096 characters; title one line, at most 300. Notes: cut at 20,000 characters; the same text again moves to the top (as a file). `AddLink`, `AddNote`, `Get`, `Items`, `TryLink`. The log gets counts only, never a link, a title or text. An older Machitan reading a shelf with links or notes treats the file as unreadable and does not overwrite it.
- `Widgets/DynalandWindow.cs`: drops and the new Paste button (title row, glyph E77F) read files first, else a web link (with the drop's page title, when given), else text (one web address alone: a link; else a note); `ReadParcelAsync`, `Park`. Link rows: link glyph (E71B), the title (or the address without "https://"), "Link, site"; click opens it in the default browser (ShellExecute) and closes Dynaland; drag gives the link and its text. Note rows: note glyph, the first line, "Note" or "Note, N lines"; click copies it ("The note was copied." under the title); drag gives the text. Links and notes are never removed after a drag (copies). Picks work for every kind; a drag of a picked file takes only the picked files and folders. Dynaland does not take back a row dragged out over itself (`_draggingOut`). The clipboard is read only when Paste is clicked.
- `SettingsUi/SettingsWindow.xaml.cs` (Privacy page): the shelf row now says links and text are kept as they are; two new rows: Synced lyrics (what goes to LRCLIB: title, artist, length, and for Winamp-style players file-name words; .lrc read locally) and Widgets (widgets.json: the widgets, note text, place and size). These were missing since v093-10 and v093-14.
- README and CHANGELOG.

To check (Sam):
1. Build.
2. Drag a link from the browser (the address bar's padlock, or a link in a page) onto Dynaland: a link row with its title or address. Click: it opens. Drag it into a chat or the browser.
3. Select some text in an app and drag it onto Dynaland: a note row. Click: "The note was copied."; paste it somewhere.
4. Copy a link, then a file in File Explorer, then some text, and click Paste each time.
5. Settings > Privacy: the new rows.

### Sidebar: two columns when wide (2026-11-26, v093-22)

Sam (20:43): "looks good. continue. plus, at certain width, make the sidebar has more rows." So v093-20 (resizable widgets) and v093-21 (Shelf links and notes) work. Read as: widgets side by side when the sidebar is wide (said so to Sam; to change if he meant something else).

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings (SetSidebarWidthNote changed).

- `Widgets/SidebarWindow.cs`: the cards sit in a Grid (`_cardGrid`, 12 DIP gaps) under the two notes: one column, or two from 560 DIP wide (`TwoColumnsFromDip`; the width range is 280 to 640), left to right then down, each row as tall as its taller card, cards at the top of their cell. Laid out again after a rebuild, a settings change and while the width is dragged (`LayoutCards`, only when the column or row count changes). Move up and down still go by the list's order. One log line when the column count changes.

To check (Sam):
1. Build.
2. Sidebar at 360: one column. Drag the inner edge past 560: two side by side, live. Back under 560: one column.
3. Settings > Widgets > Width: the same at 560.

### Widgets, batch 1: Clock and calendar, Clock, Weather, Now playing (2026-11-26, v093-23)

Sam (07:24 list; 07:37 "made those widgets optional"; 20:43 "continue"). Every widget is one the user adds (Add menu, in Sam's list's order: Clock and calendar, Clock, Weather, Now playing, Note); none is there by default.

**Status: delivered, waiting for build and Sam's test.** No new packages or settings. 10 new strings, SetPrivacyWeather changed.

- `Shell/WidgetStore.cs`: kinds ClockCalendar, Clock, Weather, NowPlaying. `Widgets/WidgetViews.cs`: made, named and given glyphs (E787, E917, E753, EC4F).
- `Widgets/ClockWidgets.cs`: Clock: the time (40 DIP, Windows' short time, or long with seconds when the Win+N calendar shows seconds: CalendarShowSeconds) and the long date, checked every second while shown. Clock and calendar: the clock (28 DIP) above Windows' CalendarView (336 DIP, three-letter day names, today marked), in a Viewbox that only makes it smaller (a narrow card, two columns, a short desktop card); moves to the new day at midnight.
- `Widgets/WeatherWidget.cs`: symbol, temperature (C), description, today's high and low, the place (the chosen place's name, or "Here (Windows' location)"), "Open-Meteo, at HH:mm". No fresh reading (2 hours): says why it may be missing, with a "Weather settings" button (Settings > Indicators). Follows the place settings. Runs the weather only while shown.
- `Shell/WeatherService.cs`: one service for all (`ShellHost.Weather`); `SetWanted(user, on)` (runs while anyone wants it); the request also asks for today's max and min (`daily=temperature_2m_max,temperature_2m_min&forecast_days=1`; `WeatherReading.TodayMaxC/TodayMinC`, null when missing). `Widgets/InfoLineWindow.cs` uses the shared one.
- `Widgets/NowPlayingWidget.cs`: its own MediaService while shown (disposed when hidden): cover (or the music glyph), title, artist, app, progress and times (only with a timeline), previous, play or pause, next (enabled as the app allows). "Nothing is playing." otherwise. No tooltips (a docked sidebar's would show outside it). The log never gets titles or artists.
- `Shell/MediaAppNames.cs`: Dynaland's app naming moved here, used by both.
- Privacy text: weather also runs while a Weather widget is shown.

To check (Sam):
1. Build.
2. Add each new widget in the sidebar and on the desktop (move it there); resize them: the calendar gets smaller to fit, never cut.
3. Clock: a new minute on time; turn on seconds for the Win+N calendar: the widget shows them too.
4. Weather: the same reading as the info line (one request: the log's "Weather: first reading" once); with a chosen place, its name. Turn the info line's weather off: the widget still has weather while shown.
5. Now playing: play something in WACUP or a browser; the buttons work; pause: the time stops; close the player: "Nothing is playing."

### Fixes: see-through menus, a seek bar and lyrics in Now playing, bigger lyrics in Dynaland (2026-11-26, v093-24)

Sam (21:07, a screenshot of the sidebar's Add menu with the cards showing through it): "1. for widgets like clock and weather, give styling options, like centered text, time only, analog, etc etc etc. 2. fix the issue in the image. 3. make slider in the 'now playing' slideable, and also give lyrics on both widgets and dynaland hover more visibility." So v093-23 builds and its widgets show. Items 2 and 3 here; item 1 next (v093-25).

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings (SetDynLyricsNote changed).

- `Widgets/SidebarWindow.cs`: the menus (Add, each card's) and the "Remove?" flyout are kept inside the window (ShouldConstrainToRootBounds, for the docked sidebar); there their see-through in-app background showed the cards through them. They now get a solid background and edge (`SolidStyle`: the tip's colours, #2C2C2C / #F9F9F9, following the theme).
- `Widgets/NowPlayingWidget.cs`: the progress bar is a Slider (0..1000), enabled when the app takes jumps (CanSeek). A drag jumps when let go; a click or arrow keys jump 300 ms after the last change; for 1.5 s after a jump the bar waits for the app's new place. Lyrics (when Synced lyrics is on, Settings > Dynaland): the line being sung (16 SemiBold, up to 3 lines) and the next one (dim), from the same search as Dynaland's, with the local .lrc fallback; a 250 ms tick while playing (the bar, the line, and every second a Winamp-style player's place). Desktop height 270 (room for lyrics).
- `Shell/LyricsService.cs`: one for Dynaland and the widgets (`ShellHost.Lyrics`); a second asker for the same song waits for the same search (`_asking`); an asker's cancel stops only its wait, the search goes on and is remembered.
- `Widgets/DynalandWindow.cs`, `DynalandWindow.Lyrics.cs`: the player's lyric line beside the cover (12, one line, often cut) is replaced by a lyric area across the player under the cover row: the sung line 15 SemiBold white, up to 2 lines, the next line 12 dim. While the song has synced lyrics the player is 66 DIP taller (`_mediaHeight`, `SetMediaHeight`, as the general page's height); the height stays for the whole song.
- Settings: the Synced lyrics note says it is also for the Now playing widget.

To check (Sam):
1. Build.
2. The sidebar's + menu and a card's ... menu: solid, nothing shows through.
3. Now playing: drag the bar, click on it, use the arrow keys on it: the song jumps; the bar does not jump back.
4. Synced lyrics on: the widget shows the line and the next one; Dynaland's player is taller with the big line; a song without lyrics: the player as before.

### Widget style options (2026-11-26, v093-25)

Sam (21:07, item 1): "for widgets like clock and weather, give styling options, like centered text, time only, analog, etc etc etc."

**Status: delivered, waiting for build and Sam's test.** No new packages or settings (choices are kept per widget in widgets.json, its Data). 37 new strings.

- `Widgets/WidgetViews.cs`: `HasOptions`, `BuildOptions()`, `ApplyOptions()`; helpers `Option`, `OptionOn`, `Choice` (RadioButtons, side by side when two, or three short labels, else one under the other; RadioButton MinWidth 0), `Switch` (ToggleSwitch), `AlignChoice`, `SizeChoice`, `Across`, `TextAcross`, `BySize`. A change is kept at once (`SetData`, no rebuild) and shown. No ComboBox (its drop-down would be a window of its own, outside a docked sidebar).
- Clock (and the clock part of Clock and calendar): face Digital / Analog (a drawn face: ring, 12 marks, hour, minute and second hands, the second hand and centre in the accent colour, lines white on dark and black on light, following the card's theme); Show: time and date / time only / date only (date alone large); alignment left / centre / right (the calendar too); size small / medium / large (digital 28/40/56, analog 80/120/160 DIP; Clock and calendar 22/28/36, 64/90/120); seconds (now per widget, off by default; before, it followed the Win+N calendar's); hours as Windows / 12-hour / 24-hour; date long / short (as the info line's). Clock desktop height 150.
- Weather: layout full / compact (symbol, temperature, description); Celsius / Fahrenheit (C x 9/5 + 32, the high and low too); left / centre; place on/off; today's high and low on/off.
- Now playing: left (cover beside the title) / centre (cover above, all centred); cover, lyrics (no search when off), bar, buttons on/off.
- Note: text size 12/14/18, left / centre.
- `Widgets/SidebarWindow.cs`, `Widgets/DesktopWidgetWindow.cs`: "Customize" (E771) first in a widget's menu; opens its choices in a flyout by the menu button (sidebar: inside the window, solid; desktop: its own popup), in the card's theme, scrolling past 480 DIP.

To check (Sam):
1. Build.
2. A clock: Customize > Analog, Time only, Center, Large, Seconds: each shows at once; restart Machitan: kept.
3. Weather: Compact, Fahrenheit, Center. Now playing: Center, cover off. Note: Large.
4. The choices panel in the docked sidebar: solid, inside the sidebar, readable in light and dark.

### Customize opens beside the widget (2026-11-26, v093-26)

Sam (22:11): "1. on the sidebar, make the 'customize' flyout doesn't cover the widget that i want to customize. 2. on the desktop, it's the same, plus don't put the flyout inside the widget itself." So v093-25 builds and Customize works.

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Widgets/SidebarWindow.cs`: the choices open beside the widget's card, on the screen's open side (LeftEdgeAlignedTop for a sidebar at the right, RightEdgeAlignedTop at the left), as a popup window of its own (ShouldConstrainToRootBounds false): it sits in the screen's free area, which a docked sidebar is not in, so Windows does not push it. In two columns, a card in the inner column has its choices over the outer column's card, never its own.
- `Widgets/DesktopWidgetWindow.cs`: a Flyout is kept inside its window by default, which put the choices (and "Remove?") inside the widget. Both are now popups of their own (ShouldConstrainToRootBounds false); the choices open beside the card, on its right when the free area has 340 DIP there, else on its left.

To check (Sam):
1. Build.
2. Docked sidebar at the right: Customize: the panel opens left of the widget's card, its top level with the card's; the widget changes while you choose.
3. A desktop widget: Customize opens beside it (right, or left near the screen's right edge), not inside it; "Remove" asks below its button, outside it too.

### Two columns without gaps; calendar day names on one line (2026-11-26, v093-27)

Sam (22:14, a screenshot of the sidebar in two columns: Text note, Clock, Weather, Now playing, Clock and calendar): "here's what 2-row view looks like. i want to fix both calendar days and the empty spaces." The calendar's "Mon" and "Wed" broke in two ("Mo / n", "We / d"); each row was as tall as its taller card, leaving gaps under the shorter ones and beside the calendar.

**Status: delivered, waiting for build and Sam's test.** No new packages, settings or strings.

- `Widgets/MasonryPanel.cs` (new): a Panel with `Columns` and `Spacing`; each card, in order, goes under the column that is shortest so far (leftmost of equal ones), measured at the column's width; hidden cards take no room. A card that changes height moves the ones after it at once (its measure). `Widgets/SidebarWindow.cs`: the cards are in it (`_cardGrid`), `LayoutCards` only sets 1 or 2 columns. With Sam's five widgets: note, clock, then weather under the note, Now playing under the clock, the calendar under the weather.
- `Widgets/CalendarDayNames.cs` (new): the Win+N calendar's fix for the day names (CalendarFlyout), for the widget's CalendarView: once laid out, the seven day-name labels are found (a panel with seven labels, or labels with day names, or WeekDay1..7), set to one line without margins, and made a point smaller (down to 10) while one does not fit its column; then it stops listening. `Widgets/ClockWidgets.cs` uses it. (The flyout keeps its own copy for now; to be shared later.)

To check (Sam):
1. Build.
2. The sidebar past 560: no gaps between cards in a column; the calendar under the weather.
3. Clock and calendar: "Mon" and "Wed" on one line.

### Widgets dragged; Now playing's title scrolls (2026-11-26, v093-28)

Sam (22:23): "make the widgets draggable (just swapping positions and in to/out from the sidebar)"; (22:24): "also make the title (not lyrics) scrolls automatically in the widget (both sidebar and desktop". ("do it" at 22:23 is the next widgets, v093-29.)

**Status: green (Sam, 2026-11-26, handoff note: confirmed working).** No new packages, settings or strings.

- `Shell/WidgetStore.cs`: `SetPlace(id, desktop, x, y, before, atEnd)`: to the desktop at a spot (physical pixels), or into the sidebar before a widget or at the end. `Swap(a, b)`: two widgets change places.
- `Widgets/SidebarWindow.cs`: a card's name row is its handle (WgDragHint as its name). Pressed and moved 6 DIP, the card follows the pointer (a TranslateTransform, on top, faded to 0.8); the card under the pointer gets an accent edge and tint (an overlay, so nothing shifts). Let go on it: `Swap`. Past the sidebar's inner edge by 24 DIP the card fades to 0.45 and nothing is marked; let go there: `SetPlace(desktop)` with the card's top-left where it was let go (minus the window's 4 DIP padding). Near the list's top or bottom (40 DIP) it scrolls 24 DIP every 50 ms, and the card keeps up. The changes run after the release (queued). A lost pointer puts the card back. Not while the widgets file is read-only.
- From the desktop: `DesktopWidgetWindow` tells the sidebar (via ShellHost `SidebarDragOver`, `SidebarDropAt`, `SidebarDragEnded`) where the pointer is while its name row is dragged. Over the shown sidebar, the card it would go before is marked; let go there: `SetPlace(sidebar, before: that card, or at the end)`. Held at the screen's edge for 400 ms, a sliding sidebar slides in for it (Poll; also when pointing at the edge is off). Only a real release drops it; a lost pointer just keeps it where it is.
- `Widgets/NowPlayingWidget.cs`: the title is a Marquee (as Dynaland's): as wide as its text up to the room it has (it follows the room); longer, it scrolls round after 1.5 s; it stops while paused, or with nothing playing or the widget hidden. Its colour follows the widget's theme. Left or centred as the Align choice says.

To check (Sam):
1. Build.
2. Sidebar: drag a card by its name onto another: the other is marked; let go: they swap.
3. Drag a card out past the sidebar's inner edge and let go: it is on the desktop about where you let go.
4. Drag a desktop widget by its name onto the sidebar: the card under the pointer is marked; let go: it is in the sidebar before that card (or at the end). Sliding sidebar: hold the widget at the screen's edge: the sidebar slides in.
5. Now playing with a long title, in the sidebar and on the desktop: it scrolls; pause: it stops; centred: a short title is centred.

### Focus timer (Pomodoro) (2026-11-28, v093-29)

Sam (Nov 26 handoff note): widgets batch 2, first: a focus timer / Pomodoro. The first real ViewModel: the state lives in `ViewModels/FocusTimerViewModel.cs` (CommunityToolkit.Mvvm, already referenced; the scoped-adoption note is in `ViewModels/README.md`).

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 11 new strings (en + id).

- `ViewModels/FocusTimerViewModel.cs` (new): `Remaining`, `Phase` ("Work"/"Break"), `IsRunning`, `Progress` (0..1), `SessionsCompleted`; `Configure(workMinutes, breakMinutes)` (clamped 1..180, restarts at Work, keeps the sessions); `[RelayCommand]` Start/Pause/Reset; `Tick()` once a second (on zero: a finished work phase counts a session, then Break; a finished break goes back to Work, paused). It never builds UI and never touches files or settings; the lengths come in through the constructor.
- `Widgets/FocusTimerWidget.cs` (new): the countdown `mm:ss` (60-minute phases show "60:00", never "00:00"), the phase, a ProgressBar, a Start/Pause toggle and a Reset button calling the ViewModel's generated commands, and the sessions line. A 1-second DispatcherQueueTimer calls `Tick()` while shown; the countdown pauses while hidden, as the clock stops ticking then. Its choices (Customize): the work length (15/25/45/60) and the break length (5/10/15), and the alignment. 170 DIP tall on the desktop.

To check (Sam):
1. Build.
2. Add a Focus timer: it shows 25:00 and "Work", 0 sessions done.
3. Start: it counts down; pause: it stops; resume: it goes on; reset: back to 25:00.
4. Let a work phase run out (or set the work length to 15 and wait): the sessions count goes up and it switches to Break, paused.
5. Customize: change the work length to 15: it restarts at 15:00; the sessions done stay.

### System usage: CPU, memory, disk (2026-11-28, v093-30)

Sam (Nov 26 handoff note): widgets batch 2, second: system usage, CPU, memory and disk from real counters. No new packages: WMI (System.Management, already referenced) for CPU and memory, DriveInfo for the disk.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 7 new strings (en + id).

- `Widgets/SystemUsageWidget.cs` (new): CPU %, memory % and disk % with a bar each, refreshed every 2 seconds while shown. CPU is the average `LoadPercentage` over `Win32_Processor`; memory is `(1 - FreePhysicalMemory / TotalVisibleMemorySize)` from `Win32_OperatingSystem`; the disk is one drive's fill from DriveInfo (the Windows drive to start with). WMI runs off the UI thread (Task.Run, a `_busy` guard); a WMI number is read with a `Convert.ToDouble` helper, so it works whatever integer type Windows gives. When Windows cannot be read at all, the whole widget says so; a single dead counter shows "n/a". Its choices (Customize): the drive (built at open time from the ready drives, with their volume labels) and the alignment. 150 DIP tall on the desktop.

To check (Sam):
1. Build.
2. Add a System usage widget: three bars with percents, close to Task Manager's.
3. Wait: the numbers move every 2 seconds.
4. Customize: pick another drive: the Disk row follows it, with its free space under it.

### Photo gallery (2026-11-28, v093-31)

Sam (Nov 26 handoff note): widgets batch 2, third: a photo gallery from a folder Sam picks, Pictures by default. A missing or empty folder shows honestly empty, never crashes.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 8 new strings (en + id).

- `Widgets/PhotoGalleryWidget.cs` (new): one picture at a time from a folder, with previous and next (wrapping round), "3 of 12" and the file name. The folder is stored in the widget's Data ("Folder"). The list is read off the UI thread (top level only, .jpg/.jpeg/.png/.bmp/.gif/.webp/.tif/.tiff, by name); the picture loads at 800 px wide and only when the file changes; the current picture is kept across reloads when it is still there. A folder that is gone says "This folder is gone"; one with no pictures says so. Its choices (Customize): the folder (a text box, saved when it loses focus; empty means Pictures) and a "Choose a folder" button (a FolderPicker starting at Pictures, owned by the widget's window), and the alignment. It reloads each time it is shown. 240 DIP tall on the desktop.

To check (Sam):
1. Build.
2. Add a Photo gallery: it shows a picture from your Pictures folder, with "1 of N" and its name.
3. Previous/next: it steps through them, wrapping round from the last back to the first.
4. Customize: pick another folder with pictures: it shows those instead.
5. Pick an empty folder: it says there are no pictures yet, and does not crash. Point it at a folder that is gone: it says the folder is gone.

### RSS news (2026-11-28, v093-32)

Sam (Nov 26 handoff note): widgets batch 2, fourth: RSS news, feeds the user adds, none built in. The Privacy text says what it fetches.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 8 new strings (en + id, one of them the Privacy row).

- `Widgets/RssNewsWidget.cs` (new): the feeds live in the widget's Data ("Feeds", newline-joined addresses, at most 10). Each feed is fetched (HttpClient, 15 s, User-Agent Machitan/0.1 as the weather service) and read with XDocument: RSS 2.0 (`channel/item`) and Atom (`feed/entry`), newest first when dates exist, otherwise in feed order, up to 5 headlines per feed (its choice: 3/5/10). The fetches run in parallel; refresh on show, every 15 minutes, and after adding or removing. A headline is a HyperlinkButton that opens its link in the browser (Launcher.Start). The add row is in the widget itself: an address box and an Add button (Enter adds; only http/https, duplicates ignored). Each feed header has a remove X. A feed that cannot be read keeps its header (its address's host when it has no title) and says so under it; other feeds are unaffected. The log never sees the feed addresses or the headlines. `SettingsUi/SettingsWindow.xaml.cs`: the Privacy page's "What leaves this PC" card gains the RSS row. 300 DIP tall on the desktop.

To check (Sam):
1. Build.
2. Add an RSS news widget: it says no feeds yet, with an address box below.
3. Add a feed (e.g. a news site's RSS address): its headlines appear, newest first, with the feed's name above them.
4. Click a headline: it opens in your browser.
5. Add a bad address: that feed says it could not be read, and the others still show.
6. Remove a feed with its X: it goes away. Close and reopen Machitan: the feeds are still there.
7. Settings > Privacy: the "What leaves this PC" card says what RSS news fetches.

### Photo gallery: choose images (2026-11-28, v093-33)

Sam (Nov 28, 2026, 22:22 WITA): the photo gallery should also take pictures he chooses, not only a whole folder.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 4 new strings (en + id).

- `Widgets/PhotoGalleryWidget.cs`: its choices (Customize) keep the folder controls and gain "Choose images" (a FileOpenPicker, several files at once, Pictures to start with, the same 8 extensions as the folder scan, owned by the widget's window) and "Clear chosen images", with a line saying how many pictures are chosen ("{0} pictures chosen"). The picked paths live in the widget's Data ("Images", newline-joined). While the list is not empty the gallery shows those pictures (one that is gone is skipped, and the count stays honest); otherwise the folder as before. When every picked picture is gone it says so.

To check (Sam):
1. Build.
2. Add a Photo gallery, Customize, "Choose images": pick three pictures: it shows those three, and the count says 3.
3. "Clear chosen images": it goes back to the folder.
4. Delete one of the picked pictures (or rename it): the gallery skips it and the count drops by one.

### RSS news: fixes and refresh (2026-11-28, v093-34)

Sam (Nov 28, 2026, 22:22 WITA): his screenshot showed the RSS widget narrow, the feed-address box and the Add button overlapping, and "Headlines per feed" not working. Also: a "Show images" switch, a manual refresh button, automatic refresh, and no "Alignment" option on this widget.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 5 new strings (en + id).

- `Widgets/RssNewsWidget.cs`: the real causes, found in the code and measured on the screenshot. Long headlines ran off the card because a HyperlinkButton with a text Content makes a TextBlock that never wraps; each headline is now a wrapping TextBlock inside the button. The address box overlapped the Add button because the row had no gap and the TextBox kept WinUI's default minimum width, so in a narrow card it could not shrink below it and drew under the button (the screenshot shows the two touching, no gap); the box now has `MinWidth = 0` and the row has a gap, so the box takes the free width and the button sizes to itself. "Headlines per feed" did nothing because the count was only used at fetch time while changing it only re-showed the headlines already fetched; changing it now re-fetches. The "Alignment" option is gone from this widget only (its left/centre choice is gone with it). A manual refresh button sits in the header (it re-fetches all feeds now). "Show images" (off by default) shows a small 48x48 thumbnail from the feed item's `media:thumbnail`, `media:content`, image enclosure or Atom image link when it has one (a picture that fails to load hides itself). Automatic refresh is on by default, every 15 minutes as before, with a choice of 5, 15, 30 or 60 minutes; the timer only runs while the widget is shown.

To check (Sam):
1. Build.
2. Add an RSS news widget: the address box and the Add button sit side by side with a gap, in a narrow card too.
3. Add a feed with long headlines: they wrap onto more lines instead of running off the edge.
4. Customize: set "Headlines per feed" to 3, then to 10: the count per feed follows (it re-fetches).
5. Customize: turn "Show images" on: headlines with a picture show a small thumbnail; turn it off: no thumbnails.
6. The refresh button in the header: it fetches the feeds again now. Turn automatic refresh off: the 15-minute refresh stops.
7. Customize: there is no "Alignment" option any more. Other widgets still have theirs.

### System usage: bars and numbers (2026-11-28, v093-35)

Sam (Nov 28, 2026, 22:22 WITA): his screenshot showed the stat bars as tiny dots; and the "xyz GB free" line should go, with the numbers after each percent instead.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. No new strings; 1 string removed (`WgSysFree`).

- `Widgets/SystemUsageWidget.cs`: the bars were dots because the ProgressBar kept its default 4-DIP height and a low-contrast track, so on the dark card the track was invisible and only a few pixels of accent fill showed (the range and binding were right: 0 to 100, the percent as the value). The bars are now 8 DIP tall, with a visible track (the accent at 0x40 alpha) and the accent as the fill, and the percent column no longer has a fixed width. The "GB free" line is gone. After each percent the numbers show: CPU as current/max speed in GHz with one decimal, from WMI `Win32_Processor` `CurrentClockSpeed`/`MaxClockSpeed` ("6% - 0.4/5.0 GHz"); memory as used/total in GB with one decimal, from `Win32_OperatingSystem` ("85% - 13.6/16.0 GB"); disk as used/total in whole GB from DriveInfo, following the chosen drive ("61% - 312/512 GB"). A counter Windows cannot read shows "n/a".

To check (Sam):
1. Build.
2. Add a System usage widget: three bars, clearly visible, with percents close to Task Manager's.
3. Each row shows numbers after the percent: CPU in GHz, memory in GB, disk in GB for the chosen drive.
4. Customize: pick another drive: the Disk row's numbers follow it. There is no "GB free" line any more.

### Focus timer: a chime, and lengths you type (2026-11-28, v093-36)

Sam (Nov 28, 2026, 22:22 WITA): the Focus timer should play an alarm sound when a phase ends, and take custom work and break times instead of the fixed choice lists.

**Status: green (Sam's build and run, 2026-11-29).** No new packages (the sound is a bundled file, not a package). No new settings. 1 new string (en + id); 1 string removed (`WgFocusMinutes`).

- `Assets/chime.wav` (new): a short two-tone chime (E5 then A5, soft attack, fading out, 0.9 s, 16-bit PCM mono 22050 Hz), made with a script (no AI image or audio generation); `Machitan.csproj` lists it as Content, copied next to Machitan.exe like the icon.
- `ViewModels/FocusTimerViewModel.cs`: a `PhaseEnded` event, raised in `Tick()` when a phase ends (work done or break done), after the next phase is set up. The ViewModel still never builds UI and never touches files or settings.
- `Widgets/FocusTimerWidget.cs`: it listens for the event and plays the chime with a `MediaPlayer` (`ms-appx:///Assets/chime.wav`) when the "Play a sound when a phase ends" switch (Customize, on by default) is on. A missing or unreadable sound file only logs: the timer keeps working. The fixed work/break choice lists are gone; each length is now a number box (1 to 180 minutes, with spin buttons), saved as it changes (a changed length restarts the countdown at the work phase, the sessions done stay, as before).

To check (Sam):
1. Build.
2. Add a Focus timer, start it, set the work length to 1 minute and wait: when the phase ends, a chime plays and it switches to Break.
3. Customize: turn "Play a sound when a phase ends" off, run a 1-minute phase out: no chime.
4. Customize: type 45 for work and 12 for break: it restarts at 45:00; typing 0 or 200 clamps to 1 or 180.
5. The fixed 15/25/45/60 and 5/10/15 choices are gone.

### Full-screen sidebar (2026-11-28, v093-37)

Sam (Nov 28, 2026, 22:22 WITA): a way to open the widget panel (sidebar) in full screen.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 2 new strings (en + id).

Fix (2026-11-29, Sam's report): full screen stopped short of the sidebar's edge, and could not be left. The strip was given back after the work area was measured, so the area left the strip out; and entering full screen never recorded the fullscreen rect, so the way back skipped its move. `Widgets/SidebarWindow.cs` (`ToggleFullscreen`): the strip is given back first, then the work area is measured; the fullscreen rect is recorded in `_shownAt`. Escape and the header button both leave it again.


- `Widgets/SidebarWindow.cs`: the header gains a full-screen button (the 4th button, after the pin; glyph FullScreen `0xE740`, BackToWindow `0xE73F` when full screen). It fills the monitor's work area (the monitor the sidebar is on) and toggles back to where it was. The width follows the drag-width path, so the cards reflow (two columns once the panel is wide enough); the resize grip hides while full screen, and a docked sidebar gives its strip back so maximised windows can use the edge again. Escape leaves full screen (before the docked rule, which otherwise keeps Escape). While full screen, the 120 ms poll never auto-hides it and settings changes do not move it; a sidebar hidden while full screen forgets it, so the next show is at its normal size. `ToggleFromCommand()` (for Win+W, v093-38) lives here too.

To check (Sam):
1. Build.
2. Open the sidebar, press the full-screen button: it fills the screen (not the taskbar's area) and the cards sit two side by side.
3. Press Escape: it goes back to its old size and place. The button again does the same.
4. Full screen, then dock/undock or change the sidebar's side in Settings: it stays full screen until you leave it.
5. Full screen on a sliding (not docked) sidebar: the pointer leaving the screen's edge does not hide it.

### Win+W opens the sidebar (2026-11-28, v093-38)

Sam (Nov 28, 2026, 22:22 WITA): yes to the handoff note's open question, "should Win+W open the sidebar?".

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings, no new strings. Win+W is owned by Windows (Widgets), so it goes through the keyboard hook when Windows keeps it; if the hook ever is not active it is left to Windows.

- `Shell/HotkeyActions.cs`: `KeyW = 0x57` and a `HotkeyDefinition("Win+W", "Win+W", User32.MOD_WIN, KeyW, host.ToggleSidebar, catchWhenWindowsOwnsIt: true)`, next to Win+N and Win+A, with the same doc-comment note. `RegisterHotKey` is tried first; on error 1409 with the hook active the chord lands in `CaughtByHook` (the hook path, like Win+N and Win+A); the service logs the summary. No `KeyboardService` change was needed.
- `Shell/ShellHost.cs`: `ToggleSidebar()` calls the sidebar's `ToggleFromCommand()`: closed, it opens with the keyboard; open and docked, it comes forward; open and sliding, it hides. It does nothing when the sidebar is off or not started.
- `Widgets/SidebarWindow.cs`: `ToggleFromCommand()` (see v093-37).

To check (Sam):
1. Build.
2. Press Win+W: the sidebar opens. Press it again: it closes (sliding) or comes forward (docked).
3. Press Win+W while Windows' Widgets panel would have opened: Machitan's sidebar opens instead, not Windows' panel.
4. diagnostics.log: the hotkey summary says how Win+W was caught (registered, or caught in the hook).

### First-run setup (2026-11-28, v093-39)

Sam (Nov 28, 2026, 22:22 WITA): a short first-run setup flow, walking through the basics with real settings, and a way to visit it again from Settings.

**Status: green (Sam's build and run, 2026-11-29).** No new packages. No new settings (it only writes existing ones). 15 new strings (en + id).

Liftup (2026-11-29, Sam's item 7): the titlebar shows Machitan's icon now (`Core/AppIcon.cs`, as the Settings window does), the window has Mica now, as the Settings window does (it was solid black; the solid fill is gone), the words are shorter, and there is a fourth page, Thank you, with a link to Machitan on GitHub (`Strings.OobeRepo`, opens in the browser). 3 new strings (en + id). Sam to check: the setup's titlebar icon, the window not black, the Thank you page and its link, Done on the last page.


- `SettingsUi/OobeWindow.cs` (new): a plain code-built window, 560x480 DIP, centred on the bar monitor's work area, titled with `OobeTitle`. Three pages with Back, Next and Done: (1) Welcome (`OobeTitle` + `OobeWelcome`); (2) Look: theme (Dark, Light, Automatic) writing `Theme`, and taskbar mode (Segmented, Joined, Classic) writing `TaskbarMode`; (3) Weather and widgets: the weather place (Windows' place, or a place typed in with Find, mirroring Settings' place row, writing `WeatherUseManualPlace`, `WeatherPlaceName`, `WeatherLatitude`, `WeatherLongitude`) and a "Show the sidebar" switch writing `SidebarOn`, with a note about the sidebar. Every choice writes a real setting at once (through `Settings.Update`); nothing in it is fake.
- `Config/SettingsStore.cs`: `IsFirstRun`, true only when `Load()` finds no settings file (defaults are written and saved, as before). Reloads from disk cannot set it (a missing file returns early there).
- `Shell/ShellHost.cs`: at the end of `Start()`, after the desktop widgets, `if (Settings.IsFirstRun) ShowOobe();`. `ShowOobe()` keeps one window (re-activates it when already open) and never throws: a failure to show it only logs.
- `SettingsUi/SettingsWindow.xaml.cs`: Settings > About gains a "Setup" section with a "Show setup again" button (with its note), calling `_host.ShowOobe`.

To check (Sam):
1. Build.
2. Quit Machitan, rename `%AppData%\Machitan\settings.json` away (keep the copy), start Machitan: the setup window opens, centred, 560x480.
3. Page 2: pick Light: the app goes light at once. Pick Classic for the taskbar mode: the bar changes.
4. Page 3: type a city, press Find: it becomes the weather place. Turn "Show the sidebar" on: the sidebar appears.
5. Done closes it. Settings > About > "Show setup again" opens it again. Quit and start again with the settings file back: no setup window.

### Synced lyrics: never look up for some sources (2026-11-28, v093-40)

Sam (Nov 28, 2026, 22:43 WITA): exclude some sites from the lyrics service, such as Reddit.

**Status: green (Sam's build and run, 2026-11-29).** No new packages. 1 new setting (`LyricsExcluded`, shipped as "reddit"). 2 new strings (en + id). This zip also carries the lyrics fix from the earlier lyrics-fix zip, so that zip is superseded: do not apply `machitan-lyrics-lastwave-v0.9.3.zip` after this one.

- `Shell/LyricsService.cs`: this file is the fixed one from the lyrics-fix zip (LRCLIB's exact match first, `/api/get`; the title and artist cleaned the way LastWave does it; a length within 25 s, or 45 s within 18%, still counts), plus `IsExcluded(appName, title, artist, excluded)`: true when any entry (one per line, case-insensitive) is part of the playing app's name, the title or the artist.
- `Config/ShellSettings.cs`, `Config/SettingsStore.cs`: the `LyricsExcluded` setting (one entry per line; default "reddit"), saved and read like the other string settings.
- `Widgets/DynalandWindow.Lyrics.cs`, `Widgets/NowPlayingWidget.cs`: both `FollowLyrics` gates check the exclusion before anything is looked up, so an excluded source gets no LRCLIB request and no local .lrc fallback, in Dynaland and in the Now playing widget alike. Switching to an excluded source clears lyrics already showing; changing the list in Settings takes effect at once (both follow settings changes).
- `SettingsUi/SettingsWindow.xaml.cs`: Settings > Dynaland, under the Synced lyrics switch, gains the exclusion list: a box, one entry per line, saved a moment after the last key (the sliders' debounce), and kept in step when settings.json is edited by hand while the box is not being typed in. The log never sees the list.

To check (Sam):
1. Build.
2. Play a Reddit video (with Synced lyrics on): no lyrics appear in Dynaland's pill or player, and none in the Now playing widget; the title and artist still show, and play/pause still work.
3. Play a real song: its lyrics still show as before.
4. Settings > Dynaland: add a word from a song's title to the list: that song's lyrics stop showing. Take it out again: its lyrics come back.
5. Settings > Dynaland: empty the list: nothing is excluded any more.

## v0.9.4

### To-do list widget (2026-11-29, v094-1)

Sam (Nov 29, 2026): a to-do list widget; his ranking had it as nice-to-have, now it is wanted. Keep it simple: no drag reorder, no due dates.

**Status: green (Sam's build and run, 2026-11-29).** No new packages, no new settings. 5 new strings (en + id).

Fix (2026-11-29): the tick did not build: `TextDecorations` is in `Windows.UI.Text`, not `Microsoft.UI.Text`, so the strike-through did not resolve. It is named in full now (`Widgets/TodoListWidget.cs`).


- `Shell/WidgetStore.cs`: new kind `TodoList`, appended to `WidgetKinds.Known` (last in the Add menu).
- `Widgets/WidgetViews.cs`: glyph 0xE9D5 (CheckList) and new cases in `Create`, `NameOf` and `GlyphOf`.
- `Widgets/TodoListWidget.cs` (new): the tasks live in the widget's Data (key "Tasks", one per line, "[x] " done, "[ ] " not done). An add row on top (a box and an Add button; Enter adds), each task a row with a tick box and an X. Done tasks are struck through. An empty list says "No tasks yet. Add one above." The box keeps the keyboard after adding, and gets it when the widget is added.

To check (Sam):
1. Build.
2. Add a To-do list: it says no tasks yet, with a box and an Add button.
3. Type a task, Enter: it appears; type another and click Add: it appears too.
4. Tick a task: it is struck through; untick it: the line comes back.
5. Click a task's X: it goes away. Close and reopen Machitan: the tasks are still there.
6. Add it from the sidebar's Add menu (last in the list) and drag it to the desktop and back.

### Dynaland card previews, redrawn (2026-11-29, v094-2)

Sam (Nov 29, 2026, a screenshot of Settings > Dynaland > Appearance): the card previews are wrong, and small and dark.

**Status: green (Sam's build and run, 2026-11-29).** No new strings.

Fix (2026-11-29, Sam's screenshot and reference): the Default notch is a smooth scoop now (a straight top edge, sides sweeping down in one curve, a flat bottom), not a flat bottom with small rounded corners; and every Dynaland shape is 88 by 28, the island centred, so the three rows line up. `SettingsUi/SettingsWindow.xaml.cs` (`PreviewArt`, new `ScoopPath`). Delivered now; Sam to check: Settings > Dynaland > Appearance, the Default notch is the scoop and all shapes are the same height. Fix 5 (2026-11-29, Sam: 'even worse'): the first scoop's sides were nearly straight, so it read as a trapezoid. The curve is refitted to the reference's measured profile (flat bottom half the width, S-curve sides); rendered and checked against the reference here. Sam to check again: the Default notch is a smooth scoop now, clearly different from the Trapezoid. Fix 6 (2026-11-29, Sam's new reference + 'too tall, island should not be centred'): the Default notch is a tab, not a scoop (vertical sides, flat bottom with rounded corners, slight flare at the top, per the 133 by 65 reference crop); the scoop is gone, it was a misread. All Dynaland shapes are 88 by 20 now, not 28, and the Island pill floats near the top (8px gap) instead of sitting in the vertical centre. Rendered and checked against the new reference here. Sam to check: the Default notch is a tab, the shapes are shorter, the Island is near the top. Fix 7 (2026-11-29, Sam: 'not centered properly + looks weird', Trapezoid card): the shorter trapezoid's bottom-corner arcs used the slant end and the sharp corner as endpoints, so each arc bulged into a foot below the flat bottom and the shape sat off-centre. The arcs now use the true tangent points (6px back from each sharp corner). Rendered and checked here: clean quarter-rounds, no feet, centred. Sam to check: the Trapezoid card. Fix 8 (2026-11-29, Sam's new screenshot, still off-centre): the trapezoid figure started at x=20 while the tab starts at x=0, so the Path laid the geometry out shifted right. The figure now starts at x=0, the same shape, just re-based. Rendered and checked here: 88 wide at the top, 32 at the flat bottom, 20 tall, no feet. Sam to check: the Trapezoid card, centred. Fix 9 (2026-11-29, Sam: the Default card's shape is no longer the default, he wants that shape as the Trapezoid with a raised corner radius): the Trapezoid is redrawn to that shape (gentler slant, flat bottom about 49 wide, 20 tall) with the corner radius raised to 8. The Default stays the tab. Rendered and checked here against the screenshot. Sam to check: the Trapezoid card. Fix 10 (2026-11-29, Sam: 'it centered now, but have you seen the bulged corners? fix them'): the radius-8 arcs puffed the bottom corners out past the flat bottom. The corners are cubic Beziers now (same radius 8, same slant and flat bottom), which are fixed by their control points and cannot bulge. Rendered and checked here: the width tapers monotonically, no row wider than the one above, flat bottom 49 wide. Sam to check: the Trapezoid card, no bulge.


- `SettingsUi/SettingsWindow.xaml.cs` (`PreviewArt`): the Dynaland shapes are drawn in a bright grey now (light on the dark card, dark on the light one), bigger, and true to the real shapes. Position: the pill hangs from the top edge (Top and Opposite the bar) or sits on the bottom edge (Bottom); Opposite the bar also shows the bar as a strip on the bottom edge. Shape: the notch hangs from the top edge, the island floats below it, both inside a screen outline now. Notch shape: the default notch hangs from the top edge, and the trapezoid is wider at the top with slanted sides and rounded bottom corners (a path, not a polygon). The cards stay 148 DIP wide, in centred rows.

To check (Sam):
1. Build.
2. Settings > Dynaland > Appearance: the three Position cards show the pill at the top (Opposite the bar, with a strip at the bottom) or at the bottom, big enough to read on the dark card.
3. The Shape cards: the notch hangs from the top edge of its frame, the island floats below it.
4. The Notch shape cards: the trapezoid is wider at the top, with slanted sides and rounded bottom corners (not sharp, not caved in).
5. Pick each card: the selection still follows (accent border), and the real Dynaland follows the pick.

### RSS news: refresh in the header, and the WinPoin pictures (2026-11-29, v094-3)

Sam (Nov 29, 2026, a screenshot of the RSS news widget): move the refresh button into the card header row, before the "..." button; and is it normal that no images show even after "Show images" is turned on?

**Status: green (Sam's build and run, 2026-11-29).** No new strings. The answer to his question: yes, it is normal for WinPoin. The feed (https://winpoin.com/feed/, fetched live Nov 29, 2026: 10 items) carries no picture in any form: no media:thumbnail, no media:content, no enclosure, no picture in the item text, and no content:encoded. Its descriptions are plain text excerpts; the only picture in the whole feed is the channel logo. The widget reads every picture form a feed can carry, and toggling "Show images" does re-show the headlines already fetched (`ApplyOptions` calls `Show`), so there was nothing to fix in the parser. Getting WinPoin pictures would mean fetching each article page for its picture: a bigger follow-up, not built.

- `Widgets/WidgetViews.cs`: a widget can offer an extra control for its header row (`HeaderAction`, null when it has none). `Widgets/SidebarWindow.cs` (`MakeCard`) and `Widgets/DesktopWidgetWindow.cs` put it before the "..." button, in a new column; without one the header is as before.
- `Widgets/RssNewsWidget.cs`: the refresh button is that header action now (the same glyph and name), made fresh each time the host asks for it. The widget's own panel lost its refresh row, so it is the headlines and the add row only.

To check (Sam):
1. Build.
2. Add an RSS news widget: the refresh button sits in the card header, before the "..." button, not in a row of its own below it. The same on the desktop.
3. Click it: the feeds fetch again now.
4. With "Show images" on, a feed that carries pictures shows thumbnails; WinPoin still shows none (its feed has none to show).

### System usage: bars that fill the row, and no dash (2026-11-29, v094-4)

Sam (Nov 29, 2026, a screenshot of the System usage widget): the bars are still dots, and take the dash out of "24% - 2,4/2,4 GHz".

**Status: green (Sam's build and run, 2026-11-29).** No new strings.

- Cause: the bars were still dots because the ProgressBar's track takes its width from the control's own Width, which the widget never set, so it stayed at its smallest size however wide its column was. The earlier fix (8 DIP tall, visible track) changed the height and the colours, never the width, so the dot stayed. Measured on Sam's screenshot: the whole bar, track and fill, is about 4 px wide, while the column has room.
- `Widgets/SystemUsageWidget.cs`: each row is its label and its numbers on one line, with its bar below them, running the full width of the row. The bars are drawn, not a ProgressBar: a track Border that fills its row and a fill Border whose width is set from the track's measured width (re-set when the track is resized, so a sidebar drag or full screen keeps them right). The dash is gone: "24% 2,4/2,4 GHz".

To check (Sam):
1. Build.
2. Add a System usage widget: three bars, each running the full width of its row, with percents close to Task Manager's.
3. Each row shows its numbers after the percent with no dash: CPU in GHz, memory in GB, disk in GB.
4. Drag the sidebar wider (or go full screen): the bars grow with the card.
5. Customize: pick another drive: the Disk row's numbers follow it.

### Focus timer: the chime plays, and it can be a sound you pick (2026-11-29, v094-5)

Sam (Nov 29, 2026): the Focus timer's chime is silent; make it changeable.

**Status: green (Sam's build and run, 2026-11-29).** No new packages. 4 new strings (en + id).

Fix (2026-11-29, Sam's report): the chime replayed on a play press with no music app open. The chime's player answers the system's transport controls by default, so the press was routed to it. `Widgets/FocusTimerWidget.cs`: the player's command manager and media session are off, and its source is cleared when the chime ends.


- Cause: the chime was played through the app's own address (`ms-appx:///Assets/chime.wav`), which an unpackaged app does not resolve, and the failure was never reported: `MediaSource.CreateFromUri` does not throw for it, and the MediaPlayer's failure arrives on its `MediaFailed` event, which nothing listened to. The file itself is fine: `Assets/chime.wav` is Content in the project, copied next to the exe on build. The phase event path is fine too (the ViewModel's `PhaseEnded`, the widget's subscription, the sound switch on by default).
- `Widgets/FocusTimerWidget.cs`: the chime is now played from the file next to the exe (`Assets/chime.wav` under the exe's folder), with the app's address only as a fallback. A failure is written to diagnostics.log (no file names in it) instead of failing silently. Customize gains a sound row: "Choose a sound file" (a file picker for audio files, owned by the widget's window, as the gallery's picker is), a line saying "Bundled chime" or "Custom sound", and "Use bundled chime" to go back. The picked file is kept in the widget's Data (key "SoundFile"); a picked file that is gone falls back to the bundled chime.

To check (Sam):
1. Build.
2. Add a Focus timer, start it, set the work length to 1 minute and wait: when the phase ends, the chime plays and it switches to Break.
3. Customize: turn "Play a sound when a phase ends" off, run a 1-minute phase out: no chime.
4. Customize: "Choose a sound file", pick an audio file: the line says "Custom sound". Run a 1-minute phase out: the picked sound plays.
5. "Use bundled chime": the line says "Bundled chime" again, and the next phase end plays the bundled chime.
6. If it is still silent: check diagnostics.log for "Focus timer: the phase chime did not play." and say so.

### Per-app volume on the window previews (2026-11-29, v094-6)

Sam (Nov 29, 2026, a Reddit idea): per-app volume control directly on the thumbnail previews, horizontal like KDE Plasma.

**Status: delivered (2026-11-29). Sam to check.** No new strings (the slider reuses the volume string).

- A window whose app is playing sound gets a volume row under its picture in the hover preview: a speaker, a horizontal slider (0 to 100) and the level as a percent. The row is only there when the window's process has an audio session on the default speakers; windows with no sound get no row, and the list-style previews are unchanged.
- `Shell/AppAudio.cs` (new): finds a process's audio session through Core Audio (`IAudioSessionManager2` lists the sessions, `IAudioSessionControl2.GetProcessId` matches the process, `ISimpleAudioVolume` reads and sets the level). The interfaces are in `Interop/CoreAudio.cs`; the GUIDs and the vtable slots match the ones `Interop/DeviceActivity.cs` already uses for its recording check. A process with more than one session (a browser with several sounding tabs) is matched to the first one. Nothing here throws: a missing device or session is a hidden row, not an error.
- `Flyouts/PreviewWindow.cs`: the card gains a third row (the volume row, 32 DIP with a 4 DIP gap) and the card is taller by that row when any shown window has sound, so the strip stays even. Dragging the slider sets that app's volume and clears its mute, so the change is heard. A tap on the volume row moves the slider instead of switching to the window. The volume is read when the preview opens; a window that starts or stops playing while the preview is open picks it up the next time the preview opens.

Fix 1 (2026-11-29, Sam: 'volume row didn't showed down', on all apps, not just the browser): the session was matched by the window's process id only, and a browser plays sound from a separate audio-service process, so the row never showed for it. The match now also takes the app's executable (`WindowInfo.GetProcessIdentity`, the same helper the task list uses): same process id, or the same executable path. A miss is now written once per app to diagnostics.log (how many sessions the default device has, and which processes own them), so a still-missing row can be seen there. Sam to check: the row shows for a browser and for other sounding apps; if it still does not, the diagnostics.log line says what the lookup found.

Fix 2 (2026-11-29, Sam's diagnostics.log: 6 sessions on the default device, all with process id 0): asking for the owning process through the IAudioSessionControl2 interface returned 0 for every session, so no session ever matched. `Shell/AppAudio.cs` now reads the session's state and owning process through the vtables directly (ComCall, the same path the microphone detection in `Interop/DeviceActivity.cs` uses), and the volume control is asked for by its own interface id. The diagnostic line now also shows each session's state (Active, Inactive, Expired), so a still-missing row can be seen there. Sam to check: the row shows for a sounding app; if it still does not, the diagnostics.log line says what the lookup found (and whether the sessions are active).

To check (Sam):
1. Build.
2. Play sound in an app (a browser video, a music player), then hover its bar button: the preview card has a volume row under the picture, with the current level as a percent.
3. Drag the slider: that app's volume changes (and it unmutes if it was muted). The other apps' volumes do not change.
4. Hover an app that is not playing sound: its preview card has no volume row.
5. Click on the volume row (not dragging): the window does not switch to the front; only the slider moves.
6. The list-style previews (Settings > Taskbar > Show previews as > List) are unchanged.

### Wheel on the sliders, and a mute button on the preview (2026-11-29, v094-7)

Sam (Nov 29, 2026): the volume sliders on the thumbnail preview and in the action center, and the brightness slider in the action center, should move with the mouse wheel; and the speaker on the preview's volume row should be clickable to mute and unmute.

**Status: delivered (2026-11-29). Sam to check.** No new strings (the mute button reuses the volume string).

- `Flyouts/FlyoutWindow.cs`: a shared `EnableWheel` helper (one wheel notch moves a slider by 5, up to raise, down to lower; the wheel is marked handled so it does not also scroll the flyout). `Flyouts/QuickSettingsFlyout.cs` calls it in `MakeSlider`, so both the volume and the brightness sliders in the action center (Win+A) move with the wheel. `Flyouts/PreviewWindow.cs` calls it for the preview's volume slider.
- `Flyouts/PreviewWindow.cs`: the speaker on the volume row is a button now (28 by 28, the same size as the close button). Click it once to mute that app, again to unmute it, the same as the action center's mute button: the speaker shows the muted glyph while muted and the slider dims to half, and dragging the slider unmutes. `Shell/AppAudio.cs` gains `SetMute` (sets the mute without changing the level). The mute state is read when the preview opens, so a muted app shows muted at once.

To check (Sam):
1. Build.
2. Play sound in an app, hover its bar button, and scroll the wheel over the volume slider: the level moves by 5 per notch, up to raise, down to lower, and the app's volume changes.
3. Open the action center (Win+A) and scroll the wheel over the volume slider and over the brightness slider: both move by 5 per notch.
4. Click the speaker on the preview's volume row: the app mutes (the speaker shows muted, the slider dims). Click it again: the app unmutes.
5. While muted, drag the preview's slider: the app unmutes and the level changes.

### Wheel direction and step settings (2026-11-29, v094-8)

Sam (Nov 29, 2026): the mouse-wheel sliders need a direction option and a step option, in Settings.

**Status: delivered (2026-11-29). Sam to check.** 5 new strings, 811/811/811 in resx/id.resx/Designer.

- `Config/ShellSettings.cs`: `WheelScrollReversed` (off by default: wheel up raises, wheel down lowers; on reverses it) and `WheelScrollStep` (default 5, kept between 1 and 20). `Flyouts/FlyoutWindow.cs`: `EnableWheel` now takes the settings and reads them when the wheel moves, so a change in Settings applies at once with no restart. `Flyouts/QuickSettingsFlyout.cs` and `Flyouts/PreviewWindow.cs` pass the current settings in, so the same direction and step apply to all three wheel sliders (preview volume, action center volume, action center brightness).
- `SettingsUi/SettingsWindow.xaml.cs`: a "Mouse wheel" section at the end of Settings > Taskbar, with a "Reverse scroll direction" switch (note: scrolling up lowers the volume and brightness instead of raising them) and a "Step per scroll" slider from 1 to 20.

To check (Sam):
1. Build.
2. Settings > Taskbar > Mouse wheel: turn on "Reverse scroll direction", then scroll the wheel over the preview's volume slider: up lowers, down raises. Turn it off again: up raises, down lowers.
3. Set "Step per scroll" to 1, then scroll the wheel over a slider: the level moves by 1 per notch. Set it to 20: it moves by 20 per notch.
4. The same direction and step apply to the action center's volume and brightness sliders (Win+A).

### Update build choice, and the build detection fix (2026-11-29, v094-9)

Sam (Nov 29, 2026): the update should let him choose the build (Full or Trimmed), and the detection should be fixed: just x64 or ARM64, and a Full install should be offered Trimmed for the update, since .NET 10 is installed, unless a new LTSC .NET build has landed.

**Status: delivered (2026-11-29). Sam to check.** 5 new strings, 816/816/816 in resx/id.resx/Designer.

- `Config/ShellSettings.cs`: `UpdateVariant` (Automatic, Full, Trimmed) and the `UpdateVariant` setting, Automatic by default. `SettingsUi/SettingsWindow.xaml.cs`: an "Update build" dropdown in Settings > About, in the Updates card (Automatic downloads Trimmed when .NET 10 is on this PC, Full when it is not; pick Full when a new .NET build has landed). Changing it takes effect at the next check (click "Check again", as with pre-releases).
- `Shell/UpdateService.cs`: the offered installer is the chosen build now, not the installed edition. Automatic offers Trimmed when a .NET 10 runtime is on this PC, Full when it is not. A Full install does not put .NET on the PC by itself (it is bundled in the app's folder, and Setup wipes it when another edition installs), so the offer follows what is actually there: the same check the Trimmed installer's Setup makes (the registry's .NET InstallLocation, or the usual dotnet folder, holding a "shared\Microsoft.NETCore.App\10.*" folder), read once at start and written to diagnostics.log. The kind of PC is just x64 or ARM64, from the Machitan running now; the old pre-0.9.3 installer names without "-x64" are no longer matched. The "no installer" note names the installer being offered now (`ChosenPc`), not the installed copy.
- `Shell/ShellHost.cs`: passes the variant setting into the update checks.

To check (Sam):
1. Build.
2. Settings > About: the Updates card has an "Update build" dropdown (Automatic, Full, Trimmed).
3. On a PC with .NET 10 installed (Visual Studio counts): Automatic offers the Trimmed installer. Pick Full, click "Check again": the offered installer is the Full one. Pick Trimmed, click "Check again": the Trimmed one.
4. diagnostics.log at start has a line saying this copy's kind, whether .NET 10 is on this PC, and what Automatic offers.

### Full-screen detection: browser F11 and the Snipping Tool (2026-11-29, v094-10)

Sam (Nov 29, 2026, with a screenshot): full-screen detection does not always work. A browser in F11 (a web page with video, forced to full screen with F11) still showed the bar, the info line, Dynaland and the status ring. The Snipping Tool's capture overlay did the same (its screenshot has no Machitan element in it, as the shell's windows are left out of captures, but the elements still showed on screen).

**Status: delivered (2026-11-29). Sam to check.** No new strings.

- `Bar/BarWindow.xaml.cs` (`IsFrontWindowFullScreen`): a window counts as full-screen when it is in front, covers the whole screen the bar is on, and is a real app window. What changed: "maximised" no longer turns a window away (a full-screen window can report as maximised; a maximised window keeps its frame, so the check now turns a window away when it has a frame, a title bar or a resizable border, instead). Capture overlays are no longer turned away for taking no input or being a tool window (the Snipping Tool's capture overlay is one of those); only a click-through overlay still does not count. Machitan's own windows no longer count (the shell does not hide itself). The desktop, the system tray windows and the Explorer host window still do not count, and a window hidden by the system still does not count. The log line for a covering window that is not treated as full-screen (`DescribeWindow`) also shows the window's style now, so the reason can be seen in diagnostics.log.

To check (Sam):
1. Build.
2. Press F11 in the browser: the bar, the info line, Dynaland and the status ring all step aside. Press F11 again: they come back.
3. Open the Snipping Tool and start a snip: the bar, the info line, Dynaland and the status ring step aside while the capture overlay is up. Cancel or finish the snip: they come back.
4. A maximised window (not full screen) still leaves the bar, the info line, Dynaland and the status ring on screen.
5. If either case still shows them, send diagnostics.log: the "Window covering the screen came to the front, not treated as full-screen" line now shows the window's style, so the reason can be seen there.

**Fix 1 (2026-11-29): the Snipping Tool still did not step the bar aside (Sam, Nov 29, 2026; F11 worked).** The first fix only looked at the front window, but a capture overlay sits on top of the screen without ever taking the focus, so the front window is the app underneath it. `Bar/BarWindow.xaml.cs`: the check now also walks the windows front to back (the first 16, via `WindowInfo.EnumerateTopLevel`) and takes the first one that covers the screen, so a topmost overlay counts too. The single-window check is now a shared `IsFullScreenWindow` helper, and the screen cover is checked first in it, so most windows are turned away after one rectangle read. **Status: delivered (2026-11-29). Sam to check.**

To check (Sam, fix 1):
1. Build.
2. Open the Snipping Tool and start a snip: the bar, the info line, Dynaland and the status ring step aside while the capture overlay is up. Cancel or finish the snip: they come back.
3. F11 in the browser still works as above, and a maximised window still leaves everything on screen.

**Fix 2 (2026-11-29): the Snipping Tool still did not step the bar aside (Sam, Nov 29, 2026, with diagnostics.log).** The log showed the overlay is the front window after all, and why it was turned away: `SnippingTool.exe, window class XamlWindow, style 0x14C00000, extended style 0x00200188` - it keeps its frame style (WS_CAPTION, a title bar) without showing a title bar, and it is not maximised (no WS_MAXIMIZE, and the log line has no "maximised"). So "framed" alone turned it away wrongly. `Bar/BarWindow.xaml.cs` (`IsFullScreenWindow`): the check now turns a window away only when it is maximised and framed. A maximised window keeps its frame, so it still does not count; a full-screen window is borderless, and a capture overlay keeps its frame style without showing one, so both count now. The topmost walk from fix 1 stays (a capture overlay that never takes the focus still needs it). **Status: delivered (2026-11-29). Sam to check.**

To check (Sam, fix 2):
1. Build.
2. Open the Snipping Tool and start a snip: the bar, the info line, Dynaland and the status ring step aside while the capture overlay is up. Cancel or finish the snip: they come back.
3. F11 in the browser still works as above, and a maximised window still leaves everything on screen.

### Multi-monitor placement spike (2026-12-01, v0.9.5)

**Status: proof of concept, unbuilt. Sam's Visual Studio 2026 F5 run is the first WinUI test.** Baseline: `test` at `d9e19d980ee2ea7c635da093f939aa35ffa7898b`. No new packages, strings, or saved settings. The previous three launch probes are unchanged.

- `--multi-monitor-spike` alone logs the active display names and keeps normal placement. With three operands, it chooses a display for the one real bar, Dynaland, and the corner indicators as a pair. Use `primary` or a `DISPLAYn` from the log. Missing choices fall back to the live primary display.
- Each HWND is sized using its own monitor DPI. The bar rebinds its existing AppBar reservation when it changes monitor. Optional extra strip and cover are off during these test runs only. No bar per monitor, settings UI, or per-monitor full-screen policy.
- To check: two extended monitors at 100% and 150%, auto-hide off, Dynaland and both indicators on. Try the bar on the secondary and the other surfaces split between screens, then swap roles. Maximize a normal app on each display to check the bar reservation. Unplug the selected display with Machitan running; check all surfaces and the reservation on the primary. Remove the launch flag and check normal startup.

### Test branch hardening (2026-12-15, v0.9.5)

Worked on the existing `test` branch, working tree only (no commit, push, merge, or new branch). Baseline: `test` at `7965042` (main v0.9.4 plus four spike commits and the large dump: 43 changed files, about 7,058 added lines). The four spikes are still opt-in behind their launch flags. `ReplaceExplorer` and `ShowExperimental` default to false; `ShowExperimental` was absent from Sam's main settings file and therefore false.

**What was built and run.** Built x64 Release with `dotnet build Machitan.csproj -c Release -p:Platform=x64 -t:Rebuild --no-incremental`. SDK 11.0.101 built the project's net10.0-windows10.0.19041.0 target with Windows App SDK 2.7.0. Clean rebuilds after the final edits: 0 warnings, 0 errors. Ran the rebuilt `Machitan.exe` directly, unpackaged, with no flags and Sam's original settings. Used WinApp CLI 0.8.0 UI Automation and screenshots for checks. Sam's settings, desktop icons and recovery state were backed up and restored; the original settings hash was unchanged after normal mode.

**Normal mode (no spike flags, Replace Explorer off):** bar painted; Start opened; `firefoz` found Firefox, `setings` found Settings and Machitan settings, `notpad` found Notepad, `exploror` found File Explorer, `machitan setings` found Machitan Settings; `zzzzzz` found nothing; Files tab found real files without `files:`; `files:` and `apps:` still switched correctly; Dynaland opened on hover; info line and status ring painted; Enter launched the first search result. Chrome is not installed on this PC, so `chorme` correctly found nothing in the real app. A separate SearchRank probe with a Chrome name checked the ranking (`chorme` -> Chrome rank 3, exact and prefix ranks 0-2) without adding fake Chrome content.

**The dump is now documented here.** It adds the Files tab and typo ranking, and the experimental Replace Explorer desktop (one own window per monitor, wallpaper, icons, AppBar handling while Explorer is gone, launcher and app catalog helpers). Before this pass STATUS.md mentioned only the multi-monitor spike.

#### 8x3 findings fixed in this pass

Format: index, area/tier, where, who, effort, wrong behavior if unfixed, fix, verify, status. Every finding is Tier 1.

- **A1-1** (Performance and Reliability / Tier 1; end user and system; Medium). `Shell/ExplorerShell.cs`: Explorer could be killed before the recovery marker existed, and a failed marker write was swallowed, so a crash in the handover left no shell. Fix: write the marker first and return/abort if it fails; keep the marker before the kill. Verify: clean-handover, crash-kill and clean-close runs restored Explorer; final build 0 warnings. **Fixed.**
- **A1-2** (Performance and Reliability / Tier 1; end user and system; Medium). `Shell/ExplorerShell.cs`, `Shell/OwnDesktop.cs`, `Shell/ShellHost.cs`: after the last cancellation check the worker could still kill Explorer after Replace Explorer was turned off, or after the own desktop was unavailable. Fix: `desktopReady` now returns whether at least one own-desktop window exists; the worker requires a queued successful callback, waits, rechecks the generation immediately before the destructive step, and restores auto-restart on abort. Verify: clean and failed-condition code paths built; cancellation/desktop-failure branches were reviewed, not separately fault-injected. **Fixed in code; build verified.**
- **A1-3** (Performance and Reliability / Tier 1; end user and system; Medium). `Shell/ExplorerShell.cs`: restore deleted the marker even if starting Explorer or restoring AutoRestartShell failed, so no later retry had evidence. Fix: restore returns success flags, waits for the Explorer shell and auto-restart task, keeps the marker and retry debt when not confirmed, and the 10 s desktop watch retries. Verify: normal, guardian and comeback restores produced a Progman owner, removed marker/state and restored AutoRestartShell=1; injected restore failure not run. **Fixed; failure-injection path not separately run.**
- **A1-4** (Performance and Reliability / Tier 1; end user; Medium). `Shell/ExplorerShell.cs`, `Shell/OwnDesktop.cs`: after Explorer came back on its own the own desktop did not stay hidden cleanly, and a later Explorer death had no restore. Fix: `StoodDown` keeps the own desktop out of the way, `RestorePending` covers marker/state, and the watch restores AutoRestartShell and clears debt. Verify on the real app: manually started Explorer -> log "a shell explorer is back", own desktop windows 0; auto-restart returned to 1 and marker cleared; killing that Explorer gave a new Progman owner within the next poll. **Fixed.**
- **A1-5** (Performance and Reliability / Tier 1; end user and system; Medium). `Shell/ExplorerShell.cs`, `Shell/OwnDesktop.cs`: an elevation request could still set `AutoRestartShell=0` after Replace Explorer was turned off. Fix: elevation captures the generation, rechecks it before the task and after it returns, puts the original value back if cancelled, and the always-running watch retries unfinished restore state. Verify: pending-elevation race not separately fault-injected; clean and manual-task disable/restore run returned 1. **Fixed in code; race path not separately injected.**
- **A1-6** (Performance and Reliability / Tier 1; end user; Medium). `Widgets/DesktopWindow.cs`, `Shell/OwnDesktop.cs`: desktop windows kept stale monitor bounds/primary flag and never rebuilt icon DIP positions after monitor or DPI changes. Fix: monitor record and scale are updated on sync; WM_DISPLAYCHANGE and WM_DPICHANGED queue a sync; changed bounds/primary/scale move the window and re-apply wallpaper/icons; movement failure is logged and nonfatal. Verify: final build; this session had one display, so mixed-DPI/plug-unplug hardware check was not run. **Fixed in code; hardware check still needed by Sam.**
- **A1-7** (Performance and Reliability / Tier 1; end user; Medium). `Widgets/DesktopWindow.cs`: icon existence, shortcut reading and icon extraction ran synchronously on the UI thread, so an offline path could freeze the shell. Fix: those lookups run in `Task.Run`; only XAML bitmap creation and source assignment stay on the UI thread; stale results are ignored. Verify: four Replace Explorer runs with the real icon file stayed responsive and restored; an offline UNC path was not injected. **Fixed; offline-path test not run.**
- **A1-8** (Performance and Reliability / Tier 1; end user and system; Small). `Shell/AppBarLocal.cs`, `Shell/ShellHost.cs`: `Reset()` cleared a tray-thread-only dictionary from the UI thread while app-bar messages were being enumerated. Fix: lock the dictionary around handle and reset. Verify: Replace Explorer runs exercised re-registration without a crash; final build. **Fixed; race not stress-injected.**
- **B1-1** (Functionality / Tier 1; end user; Small). `Shell/ShellHost.cs`, `Shell/OwnDesktop.cs`: `ReplaceExplorer=true` still acted when `ShowExperimental` was false or absent, and the page to turn it off was hidden. Fix: runtime activation is now `ReplaceExplorer && ShowExperimental`; off/absent closes own desktop and restores Explorer. Verify: saved `ReplaceExplorer=true` with `ShowExperimental=false` started with no state, no marker, no desktop window, AutoRestartShell still 1 and no replacement; clean runs with both true worked. **Fixed.**
- **B1-2** (Functionality / Tier 1; end user; Small). `Shell/Launcher.cs`, `Shell/DesktopOpen.cs`: the Explorer guard matched only literal `explorer.exe`; shortcuts/full paths could bypass it, and Store-app desktop icons bypassed direct activation. Fix: resolve `.lnk` targets and full paths to route Explorer back to folder-window opening; route `shell:AppsFolder\` through the launcher. Verify: File Explorer search result opened "This PC - File Explorer" as a folder COM window with no Progman owner; replaced desktop stayed active. **Fixed.**
- **B1-3** (Functionality / Tier 1; end user; Small). `Shell/DesktopIcons.cs`: malformed, duplicate or over-limit entries were silently dropped before a later save could overwrite the original. Fix: treat any skipped/repaired entry as unreadable, keep the original file untouched and copy it aside. Verify: real app started normally with a mixed valid/invalid `desktop-icons.json`; SHA-256 was unchanged after startup and exit; backup copy logged without full user path. **Fixed.**
- **B1-4** (Functionality / Tier 1; end user; Small). `Shell/Launcher.cs`: `IApplicationActivationManager.ActivateApplication` lacked `[PreserveSig]`, so its HRESULT was not reliably checked. Fix: add `[PreserveSig]` to both interface methods. Verify: under Replace Explorer, Start search `notpad` Enter launched the real packaged Notepad (new tab/process) with no activation warning. **Fixed.**
- **B1-5** (Functionality / Tier 1; end user; Medium). `Shell/ExplorerTaskbar.cs`, `Shell/ExplorerShell.cs`: Explorer taskbar restore ran before the new Explorer existed and deleted the saved original state, leaving the new taskbar in auto-hide. Fix: keep the saved state while no Explorer tray exists; restore it after Explorer returns and hide it again only while Machitan is running. Verify on hardware: original taskbar state 0, while replaced/hidden state 1, after clean exit state 0; state file removed. **Fixed.**
- **B1-6** (Functionality / Tier 1; end user; Small). `Start/SearchRank.cs`, `Start/SearchActions.cs`, `Shell/FileSearch.cs`: exact/prefix comparison used current culture while fuzzy normalization used invariant lowercase, breaking uppercase-I queries under Turkish-like cultures. Fix: consistent `OrdinalIgnoreCase`. Verify: SearchRank probe under tr-TR: `DISPLAY` exact rank 0, `DISPL` prefix rank 1, `dsiplay` typo rank 3; normal acceptance queries and Files-tab check passed. **Fixed.**
- **H1-1** (Privacy / Tier 1; end user; Small). `Widgets/DesktopWindow.cs`, `Shell/DesktopOpen.cs`, `Shell/Launcher.cs`, `Shell/DesktopIcons.cs`: failure logs included user desktop icon targets, wallpaper paths or icon copy full paths. Fix: log generic failure/type or just the backup file name; never the user file path. Verify: source scan; malformed-icons run log contains only the backup file name, no wallpaper/icon target; full user path not logged. **Fixed.**

#### Measured performance (same PC, same workload, before and after)

Method: Release x64 build, normal mode, original settings. An external Stopwatch measured launch until a visible window titled "Machitan Bar" appeared (16 logical processors on this PC). Temporary Stopwatch diagnostics were added to the Start open and search handlers; query text was never logged. Cold Start = first open after launch; warm = two later opens. Apps tab queried in this fixed order: `chr`, `chrome`, `chorme`, `setings`, `notpad`, `shazam`. Files tab typed the same queries after switching to Files; its time includes the existing 250 ms debounce. Three runs each; table is median. Working set is Process.WorkingSet64 of the Machitan shell process. CPU is Process.TotalProcessorTime delta over the wall interval, expressed as percent of all 16 logical processors. App scan is the existing `App list: ... in N ms` diagnostics line. The temporary timing logs were removed before the final build.

| Metric | Before | After matched-only Start results | Change |
|---|---:|---:|---:|
| Startup until bar visible | 545.6 ms | 533.3 ms | noise, no claim |
| Start first open (cold) | 57.8 ms | 56.2 ms | noise, no claim |
| Start warm open | 18.3 ms | 22.9 ms | noise, no claim |
| Idle working set | 287.7 MB | 288.4 MB | unchanged |
| Peak working set during fixed searches | 343.9 MB | 315.4 MB | -28.4 MB (-8.3%) |
| Idle CPU (all 16 cores) | 0.702% | 0.791% | noise, no claim |
| CPU during fixed search workload (all 16 cores) | 2.943% | 1.761% | -40.1% |
| App scan (background, cold start) | 702 ms | 652 ms | noise, no claim |
| Apps: chr | 18.7 ms | 15.2 ms | -18.7% |
| Apps: chrome | 0.8 ms | 0.6 ms | -25% |
| Apps: chorme | 0.7 ms | 0.5 ms | -28.6% |
| Apps: setings | 15.6 ms | 2.3 ms | -85.3% |
| Apps: notpad | 23.2 ms | 1.1 ms | -95.3% |
| Apps: shazam | 25.3 ms | 0.9 ms | -96.4% |
| Files: chr | 304.8 ms | 306.3 ms | unchanged (debounce) |
| Files: chrome | 311.1 ms | 312.7 ms | unchanged |
| Files: chorme | 310.8 ms | 306.9 ms | unchanged |
| Files: setings | 310.3 ms | 314.8 ms | unchanged |
| Files: notpad | 304.5 ms | 313.8 ms | unchanged |
| Files: shazam | 304.6 ms | 300.4 ms | unchanged |

**What the numbers pointed to.** File search results took about 300 ms, but 250 ms of that is the required existing debounce; its worker scan was only about 50-65 ms, so I did not remove the debounce or move the work. Idle CPU was mostly three threads: one WinUI UI thread and two native WinUI/render threads (managed stacks showed native frames only for the top two); there was no measured low-risk dump timer hot spot to change without altering animations/rendering. Startup, cold Start, warm Start, idle RAM, app scan and Files-tab latency did not move beyond noise. The measured hot spot was repeated Apps-tab UI rebuilding: after a query, `ApplyFilter` put all 191 rows (including 190 collapsed non-matches) into `AppsList` on every changed result set. Fix: only matched apps are put into the search `Items`; the full alphabetical list is still restored when the query is cleared. Kept because Apps latency, search CPU and search working set all improved. No other optimization was applied; none was claimed.

**Replace Explorer desktop measurement (image wallpaper, no video enabled):** one 1920x1200 desktop window, idle working set 301.4 MB, idle CPU 0.566% of all 16 cores over 10 s (Process.TotalProcessorTime delta), measured once after handover. Video wallpaper was not enabled or measured. Normal idle was about 288 MB and 0.70% CPU; the desktop idle CPU was within run-to-run variation and added about 13 MB working set, so no desktop-specific optimization was kept.

#### Stability checks run on the real app

All Replace Explorer checks used a backup of settings/icons, temporary `ReplaceExplorer=true` and `ShowExperimental=true`, and the existing elevated `Machitan\DesktopShell` task (verified separately: disable -> AutoRestartShell 0 with state file; restore -> 1, state file gone). The original settings were restored afterward.

- **Clean enable/handover:** waited through the 90 s autostart grace when sign-in markers were absent; log "the shell explorer.exe was closed"; marker and state existed; only a folder-window Explorer stayed, no Progman owner; Machitan Desktop window existed; bar and top strip registered locally via `AppBarLocal`.
- **Turn Replace Explorer off live:** settings file changed, log showed `ReplaceExplorer True -> False`; AutoRestartShell 1, marker/state gone, Machitan Desktop closed, Explorer restarted (Progman owner), taskbar original state restored later.
- **Clean close while Explorer was shut (`--exit`):** AutoRestartShell 0 before, Explorer shell pid closed; after: AutoRestartShell 1, marker/state/taskbar-state gone, new Progman owner explorer, original taskbar state restored 1 -> 0.
- **Abrupt kill of main process (`Stop-Process -Force`) while Explorer was shut:** guardian process remained, restored Explorer within about 1 s; marker/state/taskbar-state gone; AutoRestartShell 1; Progman owner explorer. This is the crash/kill recovery case.
- **Explorer returns by itself, then dies again:** manually started explorer.exe while replaced; log "a shell explorer is back"; own desktop windows 0; AutoRestartShell restored to 1 and marker cleared; killing the returned Explorer gave a new Progman owner within the next check.
- **ShowExperimental gate:** temporary file with ReplaceExplorer=true, ShowExperimental=false; no replacement started, no state/marker/desktop window, AutoRestartShell remained 1.
- **Settings and data:** main settings with 109 keys loaded, 0 keys lost; settings SHA-256 identical after normal run. Malformed desktop-icons file: app alive, log reported unreadable file, original SHA-256 unchanged, backup copy created. A new `desktop-icons.json.unreadable-20261215-015146` backup was created by that test; it is listed for Sam to delete if unwanted.
- **Not tested on hardware:** no second monitor or DPI switch was available; A1-6 was not run in mixed-DPI/plug-unplug hardware. Offline-UNC icon loading, restore-failure injection, desktop-role and elevation-cancel race paths were not separately fault-injected. No video wallpaper cost measured.

#### Tier 2 and Tier 3 backlog (reported, left alone)

- **A2-1** (Tier 2; end user; Small). Start hides while the 250 ms file-search timer is pending; `HideMenu` cancels only the active enumeration, so a hidden search can start and finish. Stop the timer and require `_open` before starting. Verify: type `files:report`, close Start within 250 ms, no worker runs.
- **A2-2** (Tier 2; end user; Small). Bar search does not cancel an in-flight file enumeration when leaving `files:` scope and has no debounce. Cancel on leaving files scope and reuse Start's 250 ms debounce. Verify: type `files:report`, change to `report`; no old worker continues.
- **A2-3** (Tier 2; multi-monitor spike tester; Small). `Shell/AppBarHost.cs` returns a cached null grant after a refusal when `checkMonitor` is on, so later heal passes skip retry. Require `_registered` in the cache condition. Verify: `--multi-monitor-spike` with a refused target retries on the next placement.
- **A2-4** (Tier 2; end user; Medium). `Shell/TrayIconService.cs`: OnExplorerStarted does not reset `_trayThere`, so a very fast Explorer restart can miss the tray-changed event and the bar may not re-register. Publish the true transition on OnExplorerStarted. Verify: kill/start Explorer within 250 ms; AppBar re-registers.
- **A2-5** (Tier 2; end user; Small). `Widgets/DesktopWindow.cs` re-applies wallpaper and rebuilds icons on every settings change, not only desktop-related ones. Filter to relevant settings. Verify: toggle an unrelated setting; no icon rebuild.
- **B2-1** (Tier 2; end user; Small). `Start/SearchRank.cs` word boundaries do not split CamelCase (`OneNote`/`note`, `CrystalDiskInfo`/`disk` get substring rank 5, below typo rank 3). Treat case transitions as word starts. Verify: rank `note` for OneNote as word-start 2.
- **B2-2** (Tier 2; end user; Small). `SearchRank.FuzzyRank` counts zero mismatches as a typo and lets one name word satisfy repeated query words (`Show desktop` / `show show` gets rank 3). Count mismatches, require distinct matched words. Verify: repeated exact word is not a typo or match.
- **B2-3** (Tier 2; end user; Small; pre-existing in main). `WheelScrollReversed`, `WheelScrollStep` and `UpdateVariant` exist in `ShellSettings` but are absent from SettingsStore read/write, so they reset next launch; `WheelScrollStep` is not normalized. Add save/read/normalize. Verify: set each, restart, values persist.
- **B2-4** (Tier 2/3; end user/system; Large; needs Sam's design decision). AutoRestartShell is machine-wide and saved under per-user AppData, while the single-instance mutex is per session. Two sessions of the same user can fight over the marker/state and restore each other's shell setting. Needs a machine-wide ownership/refcount design, or do not change the global setting. Verify: two sessions enabling/disabling independently do not corrupt restore state.
- **C2-1** (Tier 2; end user; Small). `Widgets/DesktopWindow.cs`, `Shell/DesktopIcons.cs`: drag/Move clamps only at the left/top, so an icon dropped past the right/bottom can be saved off-screen. Clamp to the monitor bounds. Verify: drag past the edge; icon stays reachable.
- **D2-1** (Tier 2; end user; Small). `Widgets/DesktopWindow.cs` tile wallpaper decodes at monitor width and then uses that decoded width as the tile size, so a small tile does not repeat as Windows tiles it. Use the original image size for tile dimensions. Verify: 100x100 image tiles across the screen.
- **F2-1** (Tier 2; keyboard-only end user; Medium). `Widgets/DesktopWindow.cs`: own-desktop icons and folder items are pointer-only `Grid` elements without keyboard focus/invocation; screen readers get names but keyboard users cannot open them. Make icons focusable buttons with keyboard activation. Verify: Tab to an icon, Enter opens it.
- **G1-1** (Tier 1 security decision; end user with admin account; Large; **closed by Sam's option 1 for Replace Explorer, corrected 2026-12-16 for AdminKeys; see below**). `Machitan\DesktopShell` is gone and Replace Explorer asks at toggle time. `Machitan\AdminKeys` may stand only when it names the installed Machitan.exe in Program Files with exactly `--adminkeys`; a task naming a dev/portable or otherwise user-writable binary is deleted or replaced. Do not reintroduce a standing highest-privilege task pointing at a user-writable binary.
- **E3-1** (Tier 3; maintainer; Medium). No automated tests exist for `SearchRank` edge cases (locale, CamelCase, repeated words) or `DesktopIconStore` fail-closed behavior. Add small tests beside the code using the temporary probe cases above.

#### F5 checks in Visual Studio 2026

1. Open `Machitan.csproj` on `test`; choose x64, Release. Build Solution: 0 errors, 0 warnings. F5 with no arguments and current normal settings: check bar, Start, Files tabs, real typo queries, `files:`/`apps:`, Dynaland hover, info line and status ring. For Chrome install Chrome on this PC first, or use a separate approved test fixture; do not fake a result.
2. F5 with current settings: Start, type `notpad` (Notepad appears), then `setings` (Settings and Machitan settings appear); press Enter on the first result. Open Start again, type `shazam`, click Files (real files appear); repeat `chr` and `chorme` on Apps and Files.
3. Backup `%APPDATA%\Machitan\settings.json`. Quit Machitan, set both `"ReplaceExplorer": true` and `"ShowExperimental": true` in the test copy, F5, and wait up to about 2 minutes for the own desktop. Confirm bar/top strip reserve space, desktop window exists, Explorer shell PID (Progman owner) is gone, and a folder-window explorer still opens from Start's File Explorer. Then either turn Replace Explorer off in Settings/test file or use File -> Exit / `Machitan.exe --exit`; confirm Explorer and original taskbar state return, and marker/state files disappear.
4. Enable Replace Explorer again, wait for the own desktop, then in Task Manager end only the main Machitan process (not the guardian). Confirm Explorer returns within seconds, AutoRestartShell is 1, marker/state files disappear, and the guardian exits. Repeat with normal Exit while Explorer is shut.
5. Set `ShowExperimental=false` with `ReplaceExplorer=true`, F5: no desktop window, no Explorer kill, AutoRestartShell stays 1. Restore original settings afterward.
6. On the two-monitor PC, repeat the multi-monitor spike checks for bar, Dynaland and corner indicators at 100% and 150%, then unplug the selected display. This session could not run that hardware check.

#### Follow-up after the first handoff: overlapping Explorer taskbar (2026-12-15 02:06, root cause fixed 10:49)

Sam's screenshot showed Machitan's bar on top of Explorer's visible taskbar, with clicks not reaching Machitan and the status ring saying "Wi-Fi". It reproduced when the app was started in a Low integrity process (S-1-16-4096): `%AppData%\Machitan\diagnostics.log` and `explorer-taskbar.state` writes threw `UnauthorizedAccessException`, so diagnostics stayed empty and `ExplorerTaskbar.Hide` aborted before hiding Explorer's taskbar.

- **Root cause:** the workspace root and its descendants carried a Mandatory Label of Low Mandatory Level (added by the automation sandbox / earlier build environment). Newly built `bin\x64\Debug\...\Machitan.exe` inherited Low Mandatory Level. Windows applies that file label when the executable starts, including Visual Studio F5, so a Medium-integrity Visual Studio launched a Low-integrity Machitan. This was not a source-code regression and manifest `asInvoker` did not change it.
- **Fixed on disk:** set the workspace root and descendants to Medium Mandatory Level with `icacls`, after making the current user's full control inheritable so child folders could receive it. `icacls ...\bin\x64\Debug\...\Machitan.exe` now shows Medium Mandatory Level. This is a machine/permission repair, not a repository content change; future builds under the fixed workspace inherit Medium. Some unrelated publish folder entries could not be relabelled and are not used by F5.
- **Verified with real F5:** Visual Studio rebuilt Debug; Machitan PIDs were Medium integrity (S-1-16-8192). `diagnostics.log` resumed at 10:51:31 and logged `Explorer's taskbar set to auto-hide and hidden`. The status ring screenshot showed `POCO X5 5G`, and Sam's click opened Start and Settings (logged at 10:52:13-17). The running F5 app was left running for Sam.
- **Hardening kept in `Shell/ExplorerTaskbar.cs`:** if the taskbar state file cannot be saved, hiding still proceeds, and the original taskbar state is kept in memory for a same-process restore.
- Diagnostic attempts with a temporary manifest trustInfo block and temporary Log/Program sentinels were reverted; none are in the working tree. Both Debug and the earlier Release builds were 0 warnings, 0 errors.

### Ship the proven controls and monitor placement (2026-12-15, v0.9.5)

**Status: unbuilt delivery.** Baseline: `test` at `b41e442bc1f5da9aaa5379c5efeb932cf31a899b`.

- Win+A > Edit > Add: Energy saver, Night light, Nearby sharing on Windows 11 24H2 or later. Hidden by default, including on upgrades. Nearby sharing switches only Off and My devices only; a confirmed Everyone nearby or Family devices state stays on and locked. The old launch probes still work separately.
- Saved Display settings: Taskbar for the bar, Dynaland for the island, Widgets for both indicators together. Default placement is unchanged. Explicit selections use Windows display names, fall back to primary when unavailable, and are tried again on reconnect. The optional free-edge strip stays on the bar's display and only accounts for surfaces on that display.
- The bar retries a failed work-area reservation after a short delay and drops its old reservation on a move. The optional strip re-registers on a monitor change. Sidebar edge-hover no longer triggers from past the edge on another display.
- Test with Replace Explorer off. One bar, no new per-monitor full-screen policy, and no changes to the experimental desktop replacement.

### All displays (2026-12-15, v0.9.5)

**Status: Windows build and two-monitor F5 not run for this change.**

- Settings > Taskbar, Dynaland and Widgets each offer **All displays**. Choose them independently. Widgets mirrors the enabled info line and status ring together. Existing default and single-display choices stay available.
- Mirrored surfaces are interactive windows at each display's scale. The taskbar copies share the same pins, running apps and layout. Start, search, task previews and the tray box open from the bar that invoked them. Clicking either info line opens the calendar next to that line.
- Each bar keeps its own work-area reservation when auto-hide is off. The optional free-edge strip and cover remain on the main bar's display only. The original windows own the system hooks; the experimental Replace Explorer desktop was not changed.
- Test with two extended displays at different scaling. Switch only one surface to All displays, then all three. Try both bars' clicks, maximize on both monitors, unplug/reconnect, change the primary display, turn mirroring off, restart, and exit.
- Delivery gate: English and Indonesian UI strings, no fake data, no new animation or packages. R-35 NOT RUN: needs a Windows build and F5.

#### Follow-up: keep the edge clear on both displays (v0.9.5)

- Sam's screenshot showed maximised File Explorer underneath Dynaland and the corner indicators on the second display. The bar had its own reservation there, but the optional free-edge strip was still limited to the main bar's display.
- **Settings > Edge strip > Keep the edge clear** now reserves the free edge on each display that shows Dynaland or a corner indicator there. It uses that display's DPI, takes the tallest required height on that edge, and gives the space back as the display or widget goes away. The optional cover and the maximised-window checks follow the same strip.
- The setting stays off when the user turns it off. The old multimonitor diagnostic and experimental Replace Explorer paths keep their previous behavior.
- Offline display-plan checks passed; Windows build and the two-display File Explorer test are not run (R-35 NOT RUN).

### G1-1 closed (2026-12-15, test branch, v0.9.5; AdminKeys corrected 2026-12-16)

**Status: the 2026-12-15 version was built (Release and Debug, 0 warnings, 0 errors); Sam ran the Debug copy on 2026-12-16 and caught the AdminKeys regression below. The 2026-12-16 correction is unbuilt and not run.** Sam chose option 1 for Replace Explorer: prompt for elevation only at the moment it is needed. AdminKeys keeps the older product rule: ask once in the installer and never ask again for the installed copy. Sam's F5 and installer runs are the acceptance check.

- Standing tasks: `Machitan\DesktopShell` is never created and is deleted on start if an earlier build left one. `Machitan\AdminKeys` is created only for the installed copy in Program Files. On start, migration preserves it only when the task XML proves this user, InteractiveToken, HighestAvailable, no trigger, enabled on demand, and one action naming a Program Files Machitan.exe with exactly `--adminkeys`; any other AdminKeys task is deleted with one runas prompt (logged; a "no" is retried next start), unless the installed copy has the option on and AdminKeys is replacing it itself. The installer uninstall deletes both. Verified before the 2026-12-15 change: both tasks existed at HighestAvailable pointing at the user-writable Debug exe, with an elevated `--adminkeys` helper running.
- DesktopShell / Replace Explorer: every write of `AutoRestartShell` is a short-lived `Machitan.exe --desktop-shell <disable|restore>` started with runas. The operation is a strict enum (only `disable`/`restore`; the saved original must read as a DWORD 0/1 or "absent", anything else is rejected), no paths or commands. The op and task XML files are gone; `desktop-shell.state` stays as the owed-restore record. Enable: prompt, then the existing wait/handover (only on success; a declined prompt logs plainly, turns the setting back off, and leaves Explorer alone). Disable/exit: prompt to restore, Explorer restarts either way; a declined restore keeps the state file, warns plainly, and is offered again on the next Machitan start (never silent). Crash/kill: the guardian restarts Explorer immediately (no admin needed) and never prompts; the owed restore is offered on the next normal start. Explorer-returns-on-its-own, monitor plug/unplug and the `ShowExperimental` gate are unchanged; normal mode unchanged.
- AdminKeys correction (2026-12-16): Sam's rule is ask once in the installer and never ask again. The installer's `--setup-adminkeys` step again makes the task for the installed Program Files copy while Setup already has administrator rights, then turns the option on; later starts run the helper through that task with no prompt. If the task is missing or unsafe while the installed copy has the option on, Windows asks once to remake it. A dev or portable copy outside Program Files never gets a standing task: its helper is launched with runas for that session, so Windows asks each time that copy starts. A declined launch leaves the option off and says so (Settings toggle snaps back; log lines plain). Turning off, and Machitan exiting, stop the helper; an installed task stays dormant until uninstall. The helper also ends itself when its shell window is gone, so it cannot outlive the session as an elevated orphan.
- Strings updated (EN/ID): Replace Explorer says Windows asks each time; the admin-keys note says Windows asks once to set it up for the installed copy, and a separate session note explains the each-start prompt for a copy outside Program Files. No new settings, no new packages. Settings from main load unchanged.

To check (Sam, F5):
1. Build x64 Debug: 0 warnings. Start Machitan normally (Replace Explorer and admin shortcuts off): bar, Start, Dynaland normal. Then `schtasks /query /tn "Machitan\DesktopShell"`: gone, or one runas prompt on first start deletes it (log: "Migration: the unsafe standing task ... was deleted"); declining leaves it for the next start, logged. `schtasks /query /tn "Machitan\AdminKeys" /xml`: a valid task naming `C:\Program Files\Machitan\Machitan.exe --adminkeys` stays with no prompt; a task naming the Debug/dev exe is deleted after one prompt, or replaced when the installed copy has the option on.
2. Replace Explorer accept path: Settings > Desktop, `ShowExperimental` on, turn Replace Explorer on: Windows asks; accept. Explorer closes, own desktop up, `AutoRestartShell` 0. Turn it off: Windows asks to restore; accept: Explorer back, value back to original, marker/state files gone.
3. Replace Explorer decline path: turn it on, answer No. Explorer stays, the switch goes off again, log says the question was answered no, `AutoRestartShell` still its original value.
4. Decline the restore: with Replace Explorer on, turn it off and answer No to the restore prompt. Explorer still restarts, the log warns auto-restart stays off, `desktop-shell.state` remains. Quit and start Machitan again: Windows asks to restore on start; accept: value back, state file gone.
5. Kill case: Replace Explorer on, Explorer shut. End only the main Machitan process (not the guardian). Explorer returns within seconds with no prompt; `AutoRestartShell` still 0 and the state file remains. Start Machitan again: it offers the restore prompt on start.
6. Clean exit while replaced: `Machitan.exe --exit`: Windows asks to restore; accept: Explorer back, value original. (Declining follows step 4.)
7. Explorer returns on its own / monitor unplug / `ShowExperimental` off with Replace Explorer on: host behavior unchanged; with `ShowExperimental=false` nothing replaces and no prompt appears at start.
8. AdminKeys installer rule: build and run the installer with its admin-shortcuts box ticked. Setup asks once for administrator rights and no more; Task Scheduler has `Machitan\AdminKeys` naming `C:\Program Files\Machitan\Machitan.exe --adminkeys`. Start the installed Machitan twice: no UAC prompt either time, helper runs, shortcuts work in an elevated app (regedit). Turn the option off and on in Settings > Shortcuts: helper ends and starts again, still no prompt. Then run the Debug/dev copy with the option on for that copy: Windows asks each start; decline once and the option stays off with the toggle snapped back. Quit Machitan: no elevated `--adminkeys` process remains. Uninstall removes the AdminKeys task.
9. Normal mode: no spike flags, Replace Explorer off: unchanged. Settings from main load without losing values.

### Bar width animation without window resizing (2026-12-17, v0.9.5)

**Status: written, not compiled or run (Sam builds with F5; R-35 NOT RUN).** The old per-frame `SetWindowPos` timer is gone. The window now jumps to its final rectangle once (one layout, one region cut), then the compositor slides/clips BarHost from the old rectangle's place to its rest place over 260 ms with the same ease-out-back (overshoot 1.2) curve, sampled into keyframes. Segments are laid out once at final size, so sizes, gaps and shapes never change mid-animation. First placement, monitor moves and height changes still jump; `Motion.IsOn`, auto-hide and full-screen are respected as before; a new width mid-animation takes over from the interpolated place. Stacked bars centred/right-aligned inside the window use an anchor factor in the offset/clip math; all other modes are left-anchored in the window.

To check (Sam, F5): open/close apps and flip labels at 60 Hz and above; the bounce should be one continuous move with no steps, and gaps stay equal to the segment-gap setting. Try Segmented, Joined, Classic, both split shapes, Left/Centre/Right alignment, auto-hide on, and rapid app open/close mid-animation. Watch for: a clip edge cutting a segment's rounded corner, a jump at animation start, or clicks landing on the not-yet-revealed part during the 260 ms. Sam's build and eyes decide.

### Win+D delay and Start open/close timing (2026-12-18, v0.9.5)

**Status: built Release (incremental, 0 warnings, 0 errors, 2026-12-18), not run (Sam's F5 run decides; R-35 NOT RUN).** Win+D itself (Machitan's minimize/restore loop, `Shell/DesktopToggle.cs`) is unchanged; the lag around it was in the plumbing. Caught shortcuts (Win+D, Win+1..9, and the rest) now dispatch at High priority like the lone Win key, instead of Normal behind layouts and animations (`Shell/KeyboardService.cs`). `TaskService.Refresh` no longer re-reads every process's identity on every refresh (cached per process, cleared past 1024 entries), and a window's app ID is settled for good once found or after 10 s young, instead of being re-read over COM on every refresh older than 3 s (`Shell/TaskService.cs`); a window that changes its own app ID/name/icon long after opening is no longer picked up until it dies.

Start's open/close now follows Windows 11's Start timing (`Start/StartMenuWindow.xaml.cs`, `Visuals/Motion.cs`): open rises 20 DIP over 300 ms decelerating, close sinks 20 DIP over 200 ms accelerating; the entering fade rides the same decelerate curve instead of a linear fade, so the panel is there at once (this also changes the other flyouts' entering fades, which share `Motion`). `Open()` places, starts the motion and shows the window before rebuilding the content, so the rebuild happens during the arrival instead of delaying the first frame; the duplicate filter run (clearing the search box already re-filters) is gone.

To check (Sam, F5): Win+D with several windows open — all should start going together at once, no stall before the first window moves, bar settles in one move; Win+D again restores. Win key / Start button: panel is there at once, small rise, gone in ~200 ms on close; reopen mid-close turns back smoothly. Other flyouts (calendar, quick settings) fade in the same quicker way. Watch diagnostics.log for "width change could not be animated" (fallback is an instant jump) and "task list could not be refreshed". Sam's build and eyes decide.

Follow-up (2026-12-18, Sam: still janky with many windows): the remaining scaling cost was Machitan's own reaction to the toggle — every window minimizing or restoring floods shell-hook events, and the 60 ms trailing debounce kept resetting through the cascade, so the full task-list refresh (every window re-read) ran several times on the UI thread during the toggle's own animation. `DesktopToggle` now suspends task refreshes for 350 ms at each toggle (`TaskService.SuspendRefresh`); the events coalesce into one refresh when the hold ends, reading the settled state. The minimize/restore loop itself is unchanged (one tight post loop, front to back) — per-window stagger from each app processing its own minimize cannot be removed without Windows' own ToggleDesktop, which Machitan deliberately does not use (it covers the desktop widgets, 2026-11-26). Trade-off: the bar's minimized/restored indicators catch up ~350 ms after the windows land, instead of flickering through intermediate states. Built Release 2026-12-18 (0 warnings), not run; Sam's many-window Win+D decides. If it is still visibly staggered window-by-window after this, the remaining stagger is per-app processing and the only cure left is revisiting that ToggleDesktop decision.

### Black acrylic after Energy saver (scenario 2) (2026-12-19, v0.9.5)

**Status: built Release (0 warnings, 0 errors, 2026-12-19), not run; Sam's F5 scenario 2 decides. R-35 NOT RUN.** Workflow 1 (start with saver off, toggle saver on/off) already worked; workflow 2 (start with saver on, then saver off) rendered black until restart. The restore logic was never the bug (log proves `AcrylicRestorePending` set/cleared and `EnableAcrylic` restored); controllers born while Windows' transparency policy was still off land in the Fallback state (black tint) and never leave it, and re-attaching the same controller does not heal them (both already tried).

Note on evidence: the `Acrylic controller: state=...` diagnostics were added to the working tree at 13:00 on 2026-12-19, after the last run started (12:59), so no run has emitted them yet; the fill/energy log lines from the 11:12 and 12:59 runs confirm scenario 2's shape (saver on at start → plain fills + restore pending → restored on saver off) but cannot distinguish the two stuck branches.

Fix (`Visuals/PersistentAcrylicBackdrop.cs`, two notify calls in `Shell/ShellHost.cs`): a Fallback controller is now *recreated* (old disposed, new `DesktopAcrylicController` on the same target/configuration, tint reapplied) instead of re-attached, triggered by any of: born stuck at connect while effects are on; still stuck at the 1.6 s recheck; `UISettings.AdvancedEffectsEnabledChanged` flipping back on; or ShellHost's Energy-saver-off restore (both the restore tick and the fill-rebuild tick) raising `NotifyPolicyReturned`. Recreation is capped at one per second per backdrop against policy flapping. The `state=/advancedEffects= at=` log lines now also fire on `effects-changed`, `policy-returned`, `connect-check` and `recheck`, so Sam's scenario-2 run shows which branch it was: `state=Fallback advancedEffects=False at=connect-check` followed later by an `effects-changed`/`policy-returned` recreation means the policy-return branch; `state=Fallback advancedEffects=True at=connect` means born-stuck.

To check (Sam, F5): (1) Scenario 2: Energy saver on → start Machitan (plain fills) → Energy saver off → acrylic returns on bar, Start and info line with no restart; log shows a recreation line and then `state=Active`. (2) Scenario 1 regression: saver off → start (acrylic proper) → saver on (plain) → saver off (acrylic proper), as before. (3) Manual acrylic toggle in Settings still works both ways. Sam's build and eyes decide.

Follow-up (2026-12-19 later, Sam: still black, and overall sluggish): the first fix never recreated anything. The 13:10 run (pid 11348, saver on at start, restored 13:10:07) shows every controller flipping Fallback->Active within a millisecond of connecting, with `advancedEffects=True` throughout (it does not track Energy saver). So `State` is not a rendering signal — the same log signature accompanies proper acrylic (13:09 run, saver off) and black acrylic (13:10 run). This is the rendering/target branch: a backdrop brush made while DWM's transparency policy was off renders its black fallback colour even though its controller reports Active. Fix, round 2 (`Visuals/PersistentAcrylicBackdrop.cs`, `Shell/ShellHost.cs`): controllers are now recreated *unconditionally* on a policy-return signal (the State check is gone), triggered at the saver-off restore tick, at the fill-rebuild tick (before the rebuild, so fresh fills are not churned), at a new late tick 12 s after restore (in case DWM's transparency return lags the saver-off broadcast), and on `AdvancedEffectsEnabledChanged` (now one shared watch for the whole process instead of one per element). Log lines are deduped on state alone and recreations log once per signal (`Acrylic controller: recreated (was ..., at=...)`), and the per-element 1.6 s timer is gone — the round-1 additions (per-element timer, per-element UISettings, per-element log lines at every connect) were UI-thread churn worth removing in their own right. Built Release (0 warnings), not run. To check: scenario 2 again; watch for `recreated (was Active, at=policy-returned)` lines at restore, ~4 s and ~12 s after saver off, and whether the black clears at any of those moments (that timing is the diagnosis if it persists). If still black after the 12 s recreation, the marking is at window level (windows created under the saver policy) and the next step is recreating window backdrops, not controllers.

## Before v0.9.2 (history, short)

The details are in `CHANGELOG-old.md`, by date.

- 2026-11-20: the bar's and the top strip's AppBar messages are passed on to Explorer by `Shell/AppBarRelay.cs` (problems 1 and 2 below); tray catch-up for icons sent while another `Shell_TrayWnd` was in front; the tray box stays open under a right-clicked icon's menu; Peek at the desktop (off by default); previews use Windows' own peek (`Shell/LivePeek.cs`, dwmapi ordinal 113); own Start button pictures (off by default, `Bar/StartButtonPictures.cs`); Machitan's tray window carries Explorer's "TaskbandHWND" property (problem 3); animations (`Visuals/Motion.cs`; Settings > General > Turn off animations, and Windows' Animation effects, stop them all); Exit Machitan always last in Start's power menu; the installer (`build-installer.cmd`, `installer/Machitan.iss`, Inno Setup 7 or 6.3+; all-users install in Program Files; install and uninstall close a running Machitan through its exit signal `Local\Machitan_ExitRequest`; unsigned); the test windows removed; the Windows App SDK's AI parts out; Full and Trimmed installers (one AppId).
- 2026-11-21: v0.9.0 tagged. The notification tray: a probe found that reading Windows' list works without app identity (live updates do not: polled, 1 s while Dynaland's general page is open, 4 s otherwise); `Shell/NotificationService.cs` (read, dismiss, clear one by one); pictures from Windows' notification database `wpndatabase.db` (`Shell/NotificationPictures.cs`, `Interop/WinSqlite.cs`, undocumented; Sam agreed).
- 2026-11-23: bar fixes (Show Desktop's line only near it, Start closes when an app on the bar is clicked, the tray ^ closes its box and turns), Lock first in the power menu, ring options (low-battery level, transparency), Dynaland options (transparency up to 50%, trapezoid notch as one XAML path), Win+N and Win+A open by their widgets; Start's new layout (660 x 480 DIP; categories in start-pins.json; Most used in app-usage.json, off by default; letters; drag and drop on a 16 ms mouse timer); v0.9.1 committed and released.
- Skills: Sam saved three skills from Microsoft's WinUI agent plugin (winui-design, winui-code-review, winui-dev-workflow). Their `winapp` commands need WinApp CLI on a Windows PC; they cannot run in Claude's workspace.
- Known small gap: a new window opened from the button of Firefox's private windows opens a normal window.

## Solved problem 1: the top strip (Settings > Edge strip > "Keep the free edge clear")

**Solved 2026-11-20** (Sam). Kept for the history: if it comes back, start from "Cause found" below.

Goal: maximised windows must stop below the corner widgets and Dynaland at the top. Machitan registers a second AppBar for that, 48 px tall (`Widgets/TopStrip.cs`), separate from the bar's AppBar (`Shell/AppBarHost.cs`).

Evidence (`diagnostics.log`, run 2026-11-20 15:27):

```
15:27:55.687 AppBar registered.                       <- the bar's AppBar (bottom)
15:27:56.405 Explorer's taskbar set to auto-hide and hidden
15:27:56.586 Strip: 48 px kept free at the top ...
15:27:57.389 Strip check (0.8 s after the strip was taken): ... free area 0,48 to 1920,1104
             (work area 0,0 to 1920,1104, strip 0,0 to 1920,48; Windows did NOT take the strip off the work area).
```

So Windows accepted the strip (ABM_NEW worked, ABM_SETPOS returned 0,0 to 1920,48) but the work area still started at y = 0. The bar's AppBar did work: the work area ended at 1104 (96 px for the bar).

Tried first, did not help: moving maximised windows into the free area by hand after the strip was taken; also screen-filling windows that are not maximised, checked whenever any window moves (`Shell/WindowChangeWatch.cs`, `Shell/MaximizedFit.cs`): Claude's window moved straight back each time and other apps showed a white or black band at their top and a gap above the bar, because the app and Windows disagree on where "maximised" is. Hand-moving maximised windows is a dead end while the work area is wrong, so `MaximizedFit` leaves maximised windows alone unless Windows took the strip. Making the strip's AppBar window a real window on the strip (layered alpha 0, click-through, HWND_BOTTOM, tool window) plus ABM_WINDOWPOSCHANGED changed nothing either.

**Cause confirmed (Sam, 2026-11-20 15:35): Machitan's own tray receiver.** With Dynaland off and "Tray on the bar" off (so the tray receiver never starts), maximised windows stop below the strip as they should.

Why: `SHAppBarMessage` finds the taskbar window by its class name `Shell_TrayWnd`. Machitan has its own `Shell_TrayWnd` window (it receives tray icons straight from apps, `Shell/TrayIconService.cs`, on its own thread, kept in front of Explorer's so apps find it first). It passes every other WM_COPYDATA, AppBar messages included, on to Explorer's window. The bar registers its AppBar before that window starts, so its messages reach Explorer directly; the strip registered after.

**Cause found (from shell32.dll on build 26300):** `SHAppBarMessage` makes the answer block (`SHAllocShared`) for the process owning the first `Shell_TrayWnd` window and writes that process's ID at 0x38 of the 0x40-byte message (block at 0x30). With Machitan's window first, Explorer cannot open the block and answers without acting. `Shell/AppBarRelay.cs` (tray thread) copies the block into one made for Explorer's process, passes the message on, and copies the answer back. In the log: "AppBar: passed on ABM_SETPOS ... (Machitan)" and "Strip check ... Windows took the strip off the work area".

An earlier try sent hand-built AppBar messages (0x38 bytes, layout from Geoff Chappell's notes on shell32 and ReactOS) straight to Explorer (`Shell/AppBarSender.cs`); its own check found the message is 64 bytes on build 26300, so it never sent. It was emptied and Sam deleted it.

Keep the bar's own AppBar working: any later ABM_SETPOS of the bar (moving to the top, size changes, a split bar's taller strip) also goes through the relay, so test that too.

Last resort if it ever breaks again: the work area can be set with `SystemParametersInfo(SPI_SETWORKAREA)`, but Explorer resets it when it gets WM_SETTINGCHANGE.

## Solved problem 2: the taskbar area safeguard

**Solved 2026-11-20** (Sam), by the same relay: the bar's later reservations went through Machitan's tray window too and hit the same cause. Facts: BarSize 64 DIP = 96 px reserved at the bottom; the visible pill is BarSize - 14 DIP, centred in that space (a split bar reserves more: its strip grows by its extra height).

## Open problem 3: tray icons of Traydio and the Traytober apps never reach Machitan

**Cause found and fixed 2026-11-20, never confirmed by Sam.** Windows' taskbar list (ITaskbarList, explorerframe.dll) finds the taskbar's button list with `GetPropW(FindWindowW("Shell_TrayWnd"), "TaskbandHWND")`. Machitan's window had no such property, so the Windows App SDK's `AppWindow.IsShownInSwitchers` threw "Not implemented. SetShownInSwitchers failed." in WinUIEx's `TrayIcon` constructor (Traydio's own log), before the icon was added. Machitan now copies Explorer's value onto its window (`TrayIconService.MirrorTaskband`). If another app breaks while Machitan's window is first, look at what it reads from the first `Shell_TrayWnd` window: Explorer's carries more properties (TaskbarMonitor, TaskbarDPI_*, IsAutoHideEnabled, TaskbarVisible, OleDropTargetInterface...), listed in `CHANGELOG-old.md` (2026-11-20).

How it was found: Traydio (Trdo, full-trust packaged WinUI 3, WinUIEx TrayIcon) started twice while the tray receiver ran and nothing from it reached Machitan. `Shell_NotifyIconW` on build 26300 is plain: `FindWindowW("Shell_TrayWnd")`, then `SendMessageTimeoutW`. A first guess (Explorer's window in front for a moment as the app started) was wrong: Machitan logs each such moment ("another "Shell_TrayWnd" window (...) was in front") and asks apps started in the last minute again 1.5 s later, and none showed. A log line for the first message from each new program ("Tray: first message from <program> after the first look") showed nothing at all from Trdo.exe, started fresh and asked directly. Rights are not the cause (runFullTrust). If it is still broken after the property fix: with Sam's go-ahead, attach a debugging tool (Frida is installed on Sam's PC and reachable through the rea tools) to Trdo.exe and log `Shell_NotifyIconW`, `FindWindowW("Shell_TrayWnd")` (which window it returns) and `SendMessageTimeoutW` (WM_COPYDATA, its result and last error). Without the go-ahead: start Traydio while Machitan runs, exit Machitan, and see whether Windows' own tray shows it.

Key files for these problems: `Widgets/TopStrip.cs`, `Shell/AppBarHost.cs`, `Shell/AppBarRelay.cs`, `Shell/MaximizedFit.cs`, `Shell/WindowChangeWatch.cs`, `Shell/ShellHost.cs` (`KeepTopStrip`, `UpdateTopStrip`, `FitMaximizedSoon`, `StartTrayWhenWanted`), `Shell/TrayIconService.cs` (`OnCopyData`, `ForwardCopyData`, `ExplorerTray`, `MirrorTaskband`), `Shell/ExplorerTaskbar.cs`.
