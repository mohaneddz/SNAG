![SNAG](screenshots/cover.png)

# SNAG

A fast, local-first Windows clipboard manager and creative picker that stays open while you paste — and can officially replace Windows `Win+V`. Built with zero external dependencies into a single standalone `.exe`.

## Screenshots

| | |
| --- | --- |
| ![Clipboard History](screenshots/clips.png)<br>Clipboard history as springy cards, with smart type detection, labels, pins, multi-select, and filters. | ![Full-Color Emojis](screenshots/emojis.png)<br>All 1,923 Unicode 16.0 emojis & 270 flags in full Direct2D color with monochrome category tabs. |
| ![Folders](screenshots/folders.png)<br>Saved clips in animated 3D folders, including a secret one for passwords. | |
| ![Kaomoji & Symbols](screenshots/kaomoji.png)<br>Searchable kaomojis, decor, symbols, and 25 live Fancy Text styles with favorites & custom items. | ![Fluent Settings](screenshots/settings.png)<br>Custom-themed Windows 11 Settings with 6 organized pages, live accent theming, and one-click `Win+V` replacement. |

## Features

- **Folders**: Switch the Clips tab between **Latest** and **Folders** (`Ctrl+L`). Save a clip by dragging it onto a folder in the tray that rises while you drag, from its menu, or with `Ctrl+S`. Folders are 3D, tilt toward the pointer, open on hover, swallow what you drop and can be dragged into any order. Folders nest as deep as you like (right-click a folder to move it), follow your theme color unless you pick one, and take any built-in icon, emoji or letters. Inside a folder, **New item** (`Ctrl+N`) and **New folder** (`Ctrl+Shift+N`) sit beside the back button. Saved copies are never trimmed or cleared with the history.
- **Secret folders**: For passwords and keys. Contents show as dots, clips are moved in rather than copied, and copying or pasting them stays out of clipboard history. All folders are encrypted on disk with your Windows account, so anyone signed in as you can still open them; it is not a password manager.
- **Replace Windows `Win+V` (and Revert anytime)**: One click in **Settings → System & Privacy** gives `Win+V` to SNAG straight away, with no admin rights. Restarting Explorer (there is a button for it) or signing back in then turns the Windows panel off completely, even over administrator windows and while SNAG is closed. **Revert** gives it back; do that before deleting SNAG.
- **Animated 3D UI, drawn in code**: The tabs, blobs and spinning jack are solids shaded by a small software renderer, with no image assets or GPU. They tilt toward the pointer, squash when pressed and throw confetti when you copy. The clock stops when nothing moves, and hiding the window frees every rendered shape. Turn it off in **Settings → Appearance → Animations**; Windows' reduced-animation setting is respected too.
- **Made for big windows too**: Enlarge it (or double-click the title bar) and cards flow into columns, search moves up beside the logo, and tabs, buttons, emojis and GIFs grow with the window. Arrow keys move through the grid.
- **Quick controls**: `Ctrl+K` jumps to search, the star shows only pins or favorites, the clock and pen show recently used and your own items, and clicking the item count changes the history limit.
- **Click to copy, stays open**: Click any item in any tab to copy it. Prefer the old behavior? **Settings → Pasting → Clicking an item** can paste straight into the app you're typing in, or just select. Multi-select with `Ctrl`/`Shift` and paste in one go.
- **Multi-select filters**: Tick as many categories or clip types as you like, in the category row or the dropdown (it stays open). Right-click a category to show only that one, and combine with the star, clock and pen: *favorites* that are *Sad* or *Love*.
- **6 Modes**: Switch between **Clips**, **Emoji**, **Kaomoji**, **Symbols**, **GIFs**, and **Fancy Text** (`Ctrl+Tab`).
- **Full-Color Unicode 16.0 Emojis & All 270 Flags**: Hardware-accelerated Direct2D/DirectWrite color emoji rendering + locally cached real country flag PNGs.
- **345 Kaomojis, 335 Symbols & 25 Fancy Text Styles**: Searchable catalogs with monochrome category tabs, section separators, persistent **Favorites** (middle-click or right-click), and **Custom user items** (`+` / `Ctrl+N`).
- **GIFs Picker**: Smooth animated GIF grid, decoded in the background, with an offline local GIF library plus optional online search via **KLIPY** or **GIPHY**.
- **Superscript & Subscript**: Type anything in **Fancy** and pick *Superscript*, *Subscript* or *Formula* (`x^2` → x², `H_2O` → H₂O, `e^{-x}` → e⁻ˣ), or grab single characters from **Symbols**.
- **Instagram-Style Hold-to-Zoom**: Hold left-click on any clipboard item, emoji, kaomoji, symbol, fancy style, or GIF to preview it enlarged outside the window; glide to preview neighbors, release to close without pasting.
- **Themes**: Built-in palettes (`SNAG Pop`, `System`, `Dark`, `Light`, `Midnight`, `Nord`, `Dracula`, `Warm Paper`), dynamic accent-colored vector SNAG logo (header, settings, and tray icon), custom thin scrollbars, pill toggle switches, and unified accent palette.
- **Privacy & Silent Background Mode**: Option to hide the system tray icon, click the app icon to pause/resume capture, skip password managers, ignore apps, and keep all data local on your PC.

## Build & Run

SNAG compiles into a single dependency-free `bin\SNAG.exe` using the built-in Windows .NET Framework C# compiler:

```powershell
# Build and run
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Run

# Dev watch mode (auto-rebuilds & restarts on src\*.cs changes)
powershell -ExecutionPolicy Bypass -File .\dev.ps1
```

## Credits & Attribution

SNAG was originally based on [YahiaKerroum/smartclipboard](https://github.com/YahiaKerroum/smartclipboard) (MIT License) and extended with `Win+V` replacement, full-color Unicode 16.0 emoji & flags pickers, kaomojis, symbols, fancy text, GIFs, hold-to-zoom previews, favorites/custom items, and a custom-themed Fluent UI.

## License

[MIT](LICENSE)
