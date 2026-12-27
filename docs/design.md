# Driftdock design (approved 2026-12-19)

A glass pill at the top of the screen and a floating glass dock at the bottom, for Windows 11.
For the owner first, friends later. It has to look good on video, feel quick, and stay light.

## Approaches
| Way | For | Against |
|---|---|---|
| **WPF + Windows' own compositor (picked)** | Real blurred glass; opening and closing is animated by Windows itself, not by the app | More work to make pretty |
| Web page in an app (PitStop) | Quick to style | Animations cost PitStop about 25% of a core; 200+ MB |
| Python (D6Deck) | Simple | Poor at glass and smooth movement. Ruled out by the owner |

## Pill
- Closed: song title, or the time when nothing plays. Opens by click or shortcut, never by hovering. Esc or a click elsewhere closes it.
- Over a maximized window it tucks into a thin handle so it doesn't cover browser tabs.
- Tabs: Music, Search, Clipboard + reminders, Quick controls. No lyrics.
- Clipboard is kept in memory only and skips anything a password manager marks private. Reminders are saved.

## Dock
- Start, search, pinned and running apps with dots, arrow (shows the real taskbar for a moment), mic, battery (laptops), time and date.
- No unread badges: Windows has no dependable way to read them.
- It reserves its strip of screen, so maximized windows stop above it.

## Taskbar safety
- DriftdockGuard.exe is a separate program. It writes down how the taskbar was, waits for Driftdock to end for any reason, and puts it back.
- When Driftdock did not close on purpose, the guard opens it again: at most 3 times in a row, counted from new once it has run for 10 minutes. Every closing and its reason goes in closed.log, next to the settings.
- Driftdock restarts the guard if the guard dies. If there is no guard, the taskbar is never hidden.
- "Bring back my taskbar" is in the Start menu as a last resort.

## Look
Blurred glass tinted from the wallpaper's colours; follows wallpaper changes. Switch for the Windows accent colour instead.

## Manners
- Both bars disappear while another program is full screen. Reminders wait until it ends.
- Never takes keyboard focus unless the owner opens the pill.
- Video mode hides clipboard, recent files, reminders and window titles.
- Nothing is sent online except the update check, and the weather question once a place was typed (0.5).

## Updates
Settings has Check now, then Download and install. The installer comes only from this repository's releases over https, and its
SHA-256 must match before it is run. An automatic daily check is off until switched on.

## Limits for "done"
- Resting (both bars showing, nothing open): under 0.5% of one core, under 120 MB.
- Music tab open with the wave moving: under 5% of one core.
- Killing Driftdock brings the taskbar back within 2 seconds.

## Not in the first version
Lyrics, unread badges, several screens, Windows 10.

# File explorer (0.3, layout approved 2026-12-19)
- **Where:** a Files tab in the pill for quick things, and its own glass window with tabs and one or two folders side by side.
- **Safety:** copy, move, rename and delete all go through Windows' own file engine, so conflicts and protected places ask the usual questions. Delete means Recycle Bin; Windows asks first where there is none. Undo takes back the last move, rename or delete. Nothing is ever replaced silently.
- **Search:** Driftdock keeps its own list of names and sizes per drive, in files on this PC only. A separate low-priority run of Driftdock makes it, so the app itself stays light. Results are checked against the disk before they are shown, and new files are added as they appear.
- **Sizes:** the remembered size shows at once, then the visible folders are counted again in the background.
- **Previews:** pictures, video, music, text and PDF, with Windows' own parts. A file is only read, never changed or run.
- **Tests** use made-up files in a temporary folder only.

- **Like File Explorer (0.7):** a box chooses files; it works with places, not with lines on the screen, so scrolled-away files count too. Big icons are only made while they can be seen. Windows' own menu runs in the file window's program; rename, delete, copy and cut are taken over so Undo keeps working.
- **Opening folders (0.7, off by default):** adds an "open" for the classes Directory and Drive and for Windows key + E, in the person's own part of the registry only. The class Folder is left alone, because it also covers places that aren't on a disk. If another program already took that spot, nothing is changed. The uninstaller switches it off first.

### Start menu (added during 0.3)
Its own glass window above the dock, 680 wide: search, up to 24 pinned apps, 6 recent files, all apps by letter, name, files, settings and power. Windows' pinned apps can't be read dependably, so it begins with common apps and the owner's own pins take over. The Windows key alone opens it: a keyboard hook on its own thread notices the key, sends an unused key so Windows' own Start stays closed, and never holds anything back. The hook is removed while something is full screen. Restart and shut down are never forced, so unsaved work can still stop them.
