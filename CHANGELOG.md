# What's new in Driftdock

Every version on GitHub is listed here, newest first. Downloads are on the [Releases page](https://github.com/doom37724-lab/Driftdock/releases).

## 0.7.1

### Added
- **Unpack archives** from the right-click menu of the file window: "Extract here", "Extract to" a folder of its own, and "Open with WinRAR". It uses WinRAR, or 7-Zip when WinRAR isn't there. Several archives at once work too.
- The menu key and Shift+F10 open the right-click menu in the file window.

### Fixed
- Opening a .zip in the file window opens it in WinRAR or 7-Zip when you have one of them, instead of in File Explorer.

### Changed
- "Windows' own menu..." is now called "Show more options", as in File Explorer.

## 0.7.0

### Added
- **Choose files with a box:** in the file window, hold the mouse button on an empty spot and pull a box over the files. Ctrl turns files in the box on or off, Shift adds them, and the list scrolls along at the edge.
- **Folders can open in Driftdock:** a switch in Settings makes folders, drives and Windows key + E open the file window instead of File Explorer. It is off until you switch it on, and switching it off puts everything back. "Show in folder" in other apps, the Recycle Bin and phones still use File Explorer. Windows key + E works while Driftdock is running, outside full-screen games.
- **Big icons** with small pictures of your photos and videos, in two sizes: the button next to the preview button, or Ctrl and the mouse wheel.
- **Windows' own right-click menu**, with everything other programs added to it, one click away.
- **Your own folders in the list on the left:** right-click a folder and choose "Keep in the list on the left".
- **New text file**, and a switch for **hidden files** (Ctrl+H), in the right-click menu of an empty spot.
- A small label next to the mouse shows what you are dragging.

### Changed
- A file that isn't chosen yet is dragged by its name or icon, as in File Explorer. The empty part of its line now starts a box.
- A second file window opens a little lower than the first.

### Fixed
- **Colours follow a new wallpaper within a few seconds**, also with Wallpaper Engine. Before, it could take a minute. A moving wallpaper no longer makes them wander.
- The file window always has the same colours as the dock.
- **The Start menu shows your own browser** first, instead of always Microsoft Edge.
- **Clicking an app on the dock no longer hides it** when Start, the panel or the settings were in front. It comes forward.
- **Windows' own Start menu is noticed every time it comes up.** In today's Windows 11 its search box is in front, and Driftdock only looked for the menu itself. And when it did notice, Windows didn't let it step in front. Then you were left with the menu of Windows and its own list of apps. Now that one is closed first.
- **The Start menu stays when it opens together with the one of Windows.** Before, both could disappear again at once. An app that is still starting doesn't push the menu away either.
- A list of apps that Windows gave only half of, for example right after signing in, is read again instead of being kept. New apps show up within a minute.
- An icon that Windows couldn't give at first is asked for again, instead of staying empty until the next start.
- Pins keep working after an app updates itself (Discord), and an app pinned from Start is the same one as its open window (also Steam).
- "Windows' own Start menu" on the dock really opens that one.
- The dock's search, quick controls and weather buttons close their page again.
- Starting an app never makes the dock wait. Task Manager comes back when it was minimized.
- **Settings are safer:** a power cut or a locked file no longer costs you your pins and reminders. There is always a spare copy.
- Reminders understand "on friday at 3pm", "next monday" and "in 1 hour 30 minutes". Before, these were set for the wrong time.
- Driftdock comes back after a shutdown that another program stopped.
- Files dropped on a tab in the file window arrive in that folder.
- An open file window no longer keeps other folders from being renamed, or a USB stick from being ejected.
- After a permanent delete that was stopped halfway, the file window says that files are gone, and Undo no longer takes back something older.
- A download of an update that stops halfway ends by itself, so you can try again.
- The song no longer gets stuck on "Nothing playing", and the Bluetooth mark follows your headset.

## 0.6.0

### Added
- **Music graphics:** waves inside the dock, and a big picture on the desktop that moves with the music: Bars, Glow or Ring. They rest in full-screen games, behind maximized windows and on battery.
- **A Graphics switch** in Settings, and in the right-click menu of Start on the dock. Off gives plain dark bars without glass or movement.
- **Works with [D6Deck](https://github.com/doom37724-lab/D6Deck):** keys on a Fifine D6 can open pages, switch graphics and turn one app up or down. It needs D6Deck 1.7 or newer.

### Fixed
- **Every slider can be dragged**, from anywhere on its line. Before, only the small dot itself could be dragged.
- **Windows' own Start menu no longer gets in the way.** When it comes up anyway, for example in a full-screen game or above an app that runs as administrator, Driftdock's own takes its place.
- The line that shows where the song is can be dragged too.

## 0.5.0

### Added
- **Weather:** type your ZIP code (or a town) in the new Weather tab, and the temperature sits next to the clock. Click it for today and the next five days. It is off until you type a place.
- **Volume of each app** in the Music tab: turn one app down or mute it without touching the rest.
- **Brightness** in Quick controls, for screens that let the PC set it.
- **Favourite websites:** type an address in search, press Enter to open it, or the star to keep it there. Up to 8.
- **Small bars that move with the music** in the pill. Settings has a switch for them.

## 0.4.1

### Added
- **Driftdock comes back by itself** when it crashes or another program ends it. After three times in a row it stays closed. Quit Driftdock in Settings still closes it for good.
- A note of every time Driftdock closed, and why: `closed.log` in `%LOCALAPPDATA%\Driftdock`. It stays on your PC.

## 0.4.0

### Added
- **Sums in search:** type *12\*4.5*, *(3+4)/2* or *20% of 80* in the pill or in Start, and press Enter to copy the answer.
- **Keep copied text:** the pin next to something you copied keeps it at the top of the list, also after a restart. Up to 10 texts. Only what you pin is saved.
- **Repeating reminders:** *vitamins every day at 9*, *stand up every weekday 10:30*, *bins every monday at 18:00*.

### Fixed
- An error when a music player closed at the moment Driftdock was looking at it.

## 0.3.1

### Added
- **End task** in the dock's right-click menu, for a program that hangs or won't close. It stops at once, like End task in Windows, so unsaved work in it is lost.

## 0.3.0

### Added
- **A file window:** instant search over your drives, folder sizes with the biggest first, two folders side by side, tabs, big previews with the Space key, and undo. File Explorer stays your default.
- **Files in the pill:** your newest downloads and other files, ready to open or drag.
- **Driftdock's own Start menu:** search, pinned apps, recent files, all apps and the power button, from the dock or the Windows key. Settings has a switch to go back to the one of Windows.
- **Bluetooth and Wi-Fi switches** in Quick controls, and a button on the dock that opens them.

### Better
- Search in the pill uses the new instant list when it's ready.
- Maximized windows now fill the whole screen, without an empty strip beside the dock. A new switch in Settings lets the dock slide away over them.

### Fixed
- The pill is always as wide as the song title.
- Opening and closing search quickly could cause an error while reading recent files.

## 0.2.0

### Added
- **Your own colours:** pick a gradient for the glass in Settings, from eight ready-made ones or any two colours you like. Text always stays readable.
- **A new Start animation:** the four tiles draw together and spring back out.

### Better
- **A closer match to your wallpaper:** the glass now uses two of its colours, gets stronger with strong pictures, and picks up the faint colours in nearly grey ones. A new live wallpaper is noticed within a minute.

### Fixed
- The Windows taskbar is now see-through as well as hidden, so it shouldn't flash when Start opens.

## 0.1.0

The first version.

- **The pill** at the top of the screen opens into music, search, clipboard and reminders, and quick controls.
- **The dock** at the bottom starts and switches between your apps, and takes the place of the Windows taskbar.
- **Glass in your wallpaper's colours**, live wallpapers included.
- **Video mode** hides private things while you record.
- **Updates** from inside Settings.
