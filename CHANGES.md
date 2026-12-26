# SNAG 2.3.1

- **Much smoother, above all when enlarged**: resting cards and folders are drawn once and reused, so scrolling a full screen of clips takes about half the time and an idle Folders page less than half.
- **Steadier animation**: the clock now keeps about 60 ticks a second instead of about 45.
- Cards no longer lean while scrolling, except the lit one.

---

# SNAG 2.3.0

- **Folders inside folders**, with a Move folder to menu. A folder inside a secret one is secret too.
- **New item and New folder buttons** inside an open folder (`Ctrl+N`, `Ctrl+Shift+N`).
- **Theme color** is now the default for new folders. Folders you already have keep their color until you edit them.
- **Folder icons**: pick a built-in one or type your own emoji or letters.
- **Fixed** the + button on the Folders page adding a clip instead of a folder.

---

# SNAG 2.2.0

- **Folders**: the Clips tab switches between Latest and Folders. File clips by dragging, from the item menu or with `Ctrl+S`, and drop text or files in from other apps.
- **Secret folders**: masked on screen and kept out of clipboard history.
- **Encrypted**: folders are stored apart from the history and encrypted for your Windows account.
- **Animated 3D folders** that tilt, open, catch what you drop and can be reordered.

---

# SNAG 2.1.1

- **Smooth GIFs**: frames are decoded and scaled in the background and each GIF plays at its own speed. Before, every GIF in the library was decoded on the UI thread, including the ones off screen.
- **Less memory**: only GIFs on or near the screen are loaded, and hiding the window frees them.
- **Fixed** touchpad scrolling in the GIF grid.

---

# SNAG 2.1.0

- **Multi-select filters** for clips, emojis, kaomojis, symbols and GIFs. Click categories to add or remove them, right-click for only one. The dropdown stays open while you tick.
- **Favorites, recent and custom are icons** beside the heading instead of categories, and combine with the picked categories.
- **Windows' Win+V can be fully off**: SNAG disables it in Explorer and holds the shortcut itself, so it also works over administrator windows. Takes effect after an Explorer restart or sign-in; Revert restores it.
- **Fixed** Windows' clipboard opening when Win was held while the keyboard hook refreshed, or after a modifier was released on the lock screen.
- **Fixed** favorites and recents being split into a section per item.

---

# SNAG 2.0.0

- **SNAG Pop look**: puffy 3D tabs, blobs and stickers, drawn and animated in code, that react to the pointer.
- **Clearer tabs**: a sliding 3D bar and 3D dashes mark the current tab.
- **Enlarged layout**: cards flow into columns, and tabs, buttons and picker grids grow with the window.
- **345 kaomojis** (up from 170), with new Greet, Dance, Sleepy, Food and Magic categories.
- **Superscript, subscript and formula text** in Fancy, plus Superscript, Subscript, Fractions and Numbers in Symbols.
- **Click to copy** by default; pasting on click is in Settings, Pasting.
- **Scrollable category row** with arrows, and footer dots that match the number of results.
- **Less memory while hidden**: about 0.3 to 1.4 MB in Task Manager, down from about 12 MB.
- **Fixed** a slow memory leak when switching tabs.

---

# Smart Clipboard — `mohaned` Branch Changelog

Summary of all features, UI overhauls, bug fixes, and tooling added on the `mohaned` branch (23 commits, 18 files changed, zero external dependencies).

---

## 1. Core Window & Windows Integration

- **Replace Windows `Win+V` & Instant Revert** (`src/WinVHook.cs`, `src/Native.cs`, `src/Settings.cs`, `src/Program.cs`, `src/MainForm.cs`, `src/Dialogs.cs`)
  - Low-level keyboard hook (`WH_KEYBOARD_LL`) intercepts `Win+V` globally before Explorer without requiring administrator rights, rebooting, or restarting Explorer.
  - Suppresses Start Menu activation on `Win` key release while leaving all other `Win+*` shortcuts untouched.
  - Automatically pauses Windows' built-in clipboard history (`HKCU\Software\Microsoft\Clipboard\EnableClipboardHistory = 0`) and enables **Start with Windows**.
  - One-click **Revert to Windows Win+V** immediately unhooks `WH_KEYBOARD_LL`, re-enables Windows' built-in clipboard history, and restores the fallback shortcut (`Win+Alt+V`).
- **Hide System Tray Icon** (`src/Settings.cs`, `src/MainForm.cs`, `src/Dialogs.cs`)
  - Option to run silently in the background with no tray icon (reopen anytime via shortcut or relaunching the exe).
  - Added an **Exit app** button in the Settings footer so the app can always be closed cleanly.
- **Clickable App Icon Pause Toggle** (`src/MainForm.cs`)
  - Removed the separate pause capture header button and green/red status dot.
  - Clicking the top-left app icon toggles Pause/Resume capture (with pointer cursor, hover pill, and tooltip) and grays out the icon and title when paused.
- **Double-Click Titlebar to Enlarge / Restore** (`src/MainForm.cs`, `src/Dialogs.cs`)
  - Double-clicking the titlebar expands the window to fill the current screen's working area and restores previous bounds on a second double-click.

---

## 2. Navigation, Filters & Extra Pickers

- **Dropdown `FilterSelector` & `ModeBar`** (`src/Controls.cs`, `src/MainForm.cs`)
  - Replaced the horizontal filter pill bar with a compact dropdown `FilterSelector` beside the search box (with filter icons, live item counts, `Tab`/`Shift+Tab` cycling, and right-click reset to `All`).
  - Added a 6-mode `ModeBar` switcher (`Clips`, `Emoji`, `Kaomoji`, `Symbols`, `GIFs`, `Fancy`) with `Ctrl+Tab` / `Ctrl+Shift+Tab` cycling.
- **Full-Color Direct2D / DirectWrite Emoji Renderer & Country Flags** (`src/ColorEmoji.cs`)
  - Zero-dependency Direct2D + DirectWrite renderer (`D2D1_DRAW_TEXT_OPTIONS_ENABLE_COLOR_FONT`) with 32-bit transparent bitmap caching for native Windows 11 color emojis.
  - Automatically fetches and permanently caches real country flag PNGs locally in `%APPDATA%\SmartClipboard\flags\` (working around Windows' `Segoe UI Emoji` omitting country flag artwork).
- **Complete Official Unicode 16.0 Emoji & Flags Dataset** (`assets/emojis.tsv`, `build.ps1`, `src/ExtrasData.cs`)
  - Embedded all **1,923 official Unicode 16.0 emojis** and **270 official flags** (every ISO 3166-1 country, territory, and subdivision flag) directly into `SmartClipboard.exe`.
- **Expanded Kaomojis, Decor, Symbols & Fancy Text** (`src/ExtrasData.cs`, `src/ExtrasPanel.cs`)
  - ~180+ curated kaomojis plus aesthetic dividers/text art (`Decor`).
  - Expanded Symbols catalog including `Box` drawing and block elements.
  - 22 live Unicode Fancy Text styles (Bold, Italic, Script, Fraktur, Double-Struck, Circled, Fullwidth, Small Caps, Upside Down, Strikethrough, Underline, Spaced, Mocking Case, etc.).
  - Monochrome Segoe Fluent Icons for Emoji category tabs, single-word category tab names for Kaomoji & Symbols, and category section separator headers when viewing `All`.
- **GIFs Picker** (`src/GifPanel.cs`, `src/Settings.cs`, `src/Dialogs.cs`)
  - Animated GIF grid with an offline **Local GIFs** library (`%APPDATA%\SmartClipboard\gifs\`, `+ Add GIF`, folder shortcut).
  - Optional online GIF search supporting **KLIPY** (default, free tier) and **GIPHY** (removed discontinued Tenor).
- **Persistent Favorites & Custom User Items** (`src/ExtrasData.cs`, `src/ExtrasPanel.cs`, `src/GifPanel.cs`, `src/Dialogs.cs`, `src/MainForm.cs`)
  - Middle-click or right-click any emoji, kaomoji, symbol, fancy style, or GIF to favorite (`Favs` tab; saved to `favorites_extras.txt`).
  - Click `+` (`Ctrl+N`) on Emoji, Kaomoji, or Symbols to save your own custom entries (`Custom` tab; saved to `custom_extras.txt`, right-click to delete), or add local GIFs on the GIFs tab.
- **Instagram-Style Hold-Left-Click Zoom** (`src/PreviewForm.cs`, `src/ClipList.cs`, `src/ExtrasPanel.cs`, `src/GifPanel.cs`, `src/MainForm.cs`)
  - Hold left-click (~210ms) on any clipboard item, emoji, kaomoji, symbol, fancy style, or GIF to display a large floating zoom card outside the app window.
  - Glide while holding over neighboring items to live-preview them; release to close without pasting.

---

## 3. Settings Overhaul, Custom Controls & Unified Palette

- **Windows 11 Card-Based Settings (6 Pages)** (`src/Dialogs.cs`)
  - Reorganized Settings into 6 structured pages: **Appearance**, **Pasting**, **History**, **System & Privacy**, **Extras & GIFs**, and **Data & Shortcuts**.
  - Rounded settings cards with internal dividers, custom frameless draggable titlebar, and 8-way edge/corner resizing.
- **100% Custom-Themed Fluent Controls** (`src/ThemedControls.cs`, `src/Dialogs.cs`, `src/Native.cs`)
  - Built `ThemedSelect`, `ThemedSlider`, `ThemedNumber`, `ThemedInput`, `ThemedTextArea` (with custom thin Fluent scrollbar), `ThemedCheckBox`, `ToggleSwitch`, `ThemedChipToggle`, `ThemedButton`, and `ThemedScrollPane`.
  - Applied Windows 11 DWM caption, text, and border colors (`DWMWA_CAPTION_COLOR`, `DWMWA_TEXT_COLOR`, `DWMWA_BORDER_COLOR`) to modal dialogs (`EditForm`, `LabelForm`, `CustomExtraForm`).
- **Unified Accent Palette** (`src/Theme.cs`, `src/ExtrasPanel.cs`, `src/GifPanel.cs`)
  - Replaced hardcoded neon/green/gold colors across type stripes, badges, toasts, and favorite stars with tonal shades derived directly from the user's selected accent color.

---

## 4. Dev Tooling & Bug Fixes

- **Dev Watch & Reload Script** (`dev.ps1`): Watches `src\*.cs`, automatically stops, rebuilds, and relaunches `SmartClipboard.exe` on every save.
- **Bug Fixes**:
  - Fixed `FilterSelector` startup positioning before the form is first shown (`Control.Visible` check replaced with active mode check).
  - Fixed scrolled GDI text bleeding over category/action headers (`TextFormatFlags.PreserveGraphicsClipping` + painting header chrome after viewport).
  - Eliminated clipping and cropping across Settings swatches, opacity slider, columns, wrapping labels, and modal buttons.
  - Enabled titlebar dragging and 8-way edge resizing on the frameless Settings window.

---

## Commit Log (`main..mohaned`)

1. `2e6292a` — feat: add option to hide system tray icon and exit button in settings
2. `e1c24f8` — feat: replace filter pills with dropdown FilterSelector and add ModeBar
3. `b7ed024` — feat: add Emoji, Kaomoji, Symbols, and Fancy Text catalogs and picker panel
4. `2356395` — feat: add GIFs picker and wire all picker modes into MainForm
5. `0d0f4ec` — chore: add dev.ps1 watch-and-reload script
6. `94ba347` — fix: position FilterSelector using active mode instead of Control.Visible before form show
7. `b093de7` — feat: add Direct2D + DirectWrite full-color emoji renderer
8. `c595f85` — feat: render full-color emojis, add all Unicode emojis & world flags, and add category tabs with section separators
9. `ff005ba` — style: use monochrome Fluent icon tabs for emojis and single-word category tab names
10. `a3cdc77` — feat: render real country flag PNGs with local disk cache (workaround for Windows Segoe UI Emoji)
11. `7463c58` — fix: clip scrolled GDI text cleanly and paint tab/action headers over scroll viewport
12. `00ba6de` — feat: double-click titlebar to enlarge and restore window
13. `3b58a23` — feat: add persistent favorites across Emojis, Kaomojis, Symbols, Fancy styles, and GIFs
14. `c7f0919` — feat: embed full Unicode 16.0 emoji & flags dataset (1923 emojis, 270 flags), expand kaomojis, and add custom item saving
15. `042a8bd` — feat: add Instagram-style hold-left-click zoom popup and replace discontinued Tenor with KLIPY/GIPHY
16. `0af697a` — fix: eliminate clipping and cropping across all Settings tabs and dialogs
17. `3a2e45c` — feat: redesign Settings with Win11 rounded cards, toggle switches, and 6 organized pages
18. `68cce54` — feat: custom-theme all Settings controls, thin scrollbar, frameless titlebar, and modal DWM chrome
19. `33e79a1` — fix: enable titlebar dragging and 8-way edge resizing on frameless Settings window
20. `268fe02` — feat: replace pause button and status dot with clickable app icon pause toggle
21. `33d2292` — feat: add ThemedTextArea with custom Fluent scrollbar and ThemedCheckBox for snippet and custom item dialogs
22. `b3ccaaa` — style: unify all type stripes, badges, toasts, and favorite stars to use the selected accent palette
23. `794afe5` — feat: add one-click Replace Windows Win+V clipboard integration and instant Revert
