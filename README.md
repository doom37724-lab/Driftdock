<p align="center"><img src="art/driftdock.png" width="128" alt="Driftdock icon"></p>

<h1 align="center">Driftdock</h1>
<p align="center"><b>A glass pill at the top of your screen and a floating dock at the bottom.</b><br>For Windows 11. Free, open source, and very light.</p>

<p align="center"><a href="../../releases/latest"><b>⬇ Download the installer</b></a></p>

![The open pill with the music tab](docs/screenshots/music.png)

## The pill
It shows the song that's playing, or the time. Click it, or press **Ctrl + Alt + Space**, and it opens into six tabs:

| | |
|---|---|
| **Music** | Cover, title, play, pause and skip, volume, and a wavy line that shows how far the song is, and the volume of each app. Works with Spotify and any other player Windows knows about. |
| **Search** | Type to find and open apps and files. Your recent files are there before you type. Type a sum, like *12\*4.5* or *20% of 80*, and Enter copies the answer. Type a website, like *twitch.tv*, and keep it with the star. |
| **Files** | The newest things in Downloads, Desktop, Documents and Videos. Click to open, or drag them out. |
| **Clipboard and reminders** | The last 25 things you copied, one click to copy again, and a pin for texts you want to keep. Type reminders in plain words: *pizza in 12 min*, *call mum at 6pm*, *bins every monday at 18:00*. |
| **Quick controls** | Bluetooth, Wi-Fi, volume, brightness, microphone, speakers, screenshot, lock, sleep and video mode. |
| **Weather** | Type your ZIP code or town: today, the next five days, and the temperature on the dock. Weather data by [Open-Meteo.com](https://open-meteo.com/). |

![Clipboard and reminders](docs/screenshots/notes.png)

## The dock
![The dock](docs/screenshots/dock.png)

Your pinned and open apps. Click to open, switch or minimize, middle-click for another window, right-click for more. It takes the place of the Windows taskbar (you can switch that off), and the small arrow shows the real one for a moment. Maximized windows fill the whole screen and the dock floats on top. If it covers something, Settings can make it slide away instead.

**Your taskbar always comes back.** A tiny separate helper waits in the background and shows it again if Driftdock closes or crashes. After a crash it also opens Driftdock again and writes down why it closed. There's also **Bring back my taskbar** in the Start menu.

## Start
Driftdock has its own Start menu, in the same glass: search, your pinned apps, recent files, all apps, and the power button. It opens from the dock and with the Windows key. Right-click an app to pin it. You can go back to Windows' own Start menu in Settings.

![The Start menu](docs/screenshots/start.png)

## Files
A file window of its own, next to File Explorer. A switch in Settings makes folders and Windows key + E open here instead:
- **Instant search** over the drives inside your PC.
- **Folder sizes**, biggest first, so you see what fills your disk.
- **Two folders side by side**, tabs, and dragging between them.
- **Big previews** with the Space key: pictures, video, sound, PDF and text.
- **Undo** for moving, renaming and deleting. Deleted files go to the Recycle Bin.

![The file window with two folders](docs/screenshots/files.png)

## Good manners
- **Your colours.** The glass matches your wallpaper, live ones like Wallpaper Engine too. Or pick your own gradient in Settings.
- **Out of the way.** Both bars leave when a game or video is full screen. Over a maximized window the pill shrinks to a thin line.
- **Video mode** hides your clipboard, files, reminders and window names while you record.
- **Light.** At rest it used about 0.01% of the processor on the PC it was made on (a 16-core Ryzen 9 5950X) and about 120 MB of memory. While music moves the waves and the picture on the desktop it used about 2 to 4% of one core, around 0.1% of the whole processor.
- **Private.** The list for instant search holds the names, sizes and places of your files. It stays on your PC, takes roughly 80 MB per million files, and is deleted when you switch it off. For the Windows key (and Windows key + E, when folders open in Driftdock), Driftdock only checks whether a pressed key is that key; what you type is not kept. Nothing is sent online, except a question to GitHub for the newest version when you press Check now or switch on the daily check, and, only if you type a place for the weather, that place to Open-Meteo. Everything that moves with the music only follows how loud the PC is; the sound is never listened to. D6Deck talks to Driftdock inside the PC, not over the network, and only with a fixed list of orders. The clipboard list is never saved, except the texts you pin yourself, and skips what password managers mark as private.

![Your own gradient](docs/screenshots/own-colours.png)

## Installing
1. Download `Driftdock-Setup-x.y.z.exe` from [Releases](../../releases/latest). Everything it needs is included, and it needs no admin rights.
2. Windows may say **"Windows protected your PC"**. That happens with any app without a paid signing certificate: click **More info**, then **Run anyway**.

**Updating:** open Settings (the gear in the pill) and press **Check now**, then **Download and install**.

**Check the download (optional):** the release also has a `.sha256.txt` file. In the folder with your download, run `Get-FileHash .\Driftdock-Setup-x.y.z.exe` in PowerShell and compare.

## Good to know
- The list for instant search is made again about once a day. That took under two minutes for 2.9 million files on the PC it was made on. It waits while something is full screen or the PC runs on battery.
- Very big folders show the size from that list, so it can be up to a day old.
- It uses your main screen only.
- It can't show unread counts on icons: Windows gives other apps no dependable way to read them.
- Tested on one Windows 11 PC so far. Laptops and other screen scales have not been tried.
- Brightness works on screens that take it over their cable (many monitors do; most laptop screens do not).
- Reminders wait while something is full screen, and show up right after.

## Building it yourself
Needs the .NET 10 SDK and Inno Setup 6.
```powershell
dotnet test tests\Driftdock.Tests
powershell -ExecutionPolicy Bypass -File tests\ui\run.ps1             # clicks through the app on an invisible desktop (publish first)
powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1    # makes dist\Driftdock-Setup-*.exe
```
Made with C# and WPF. Windows' own compositor draws and animates the glass, which is why it costs almost nothing. How it was planned: [docs/design.md](docs/design.md). What changed: [CHANGELOG.md](CHANGELOG.md).

## Taking part
Ideas and bug reports are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md), the [Code of Conduct](CODE_OF_CONDUCT.md) and [ACCESSIBILITY.md](ACCESSIBILITY.md). Driftdock was made with Claude Code.

## License
[MIT](LICENSE). Found a security problem? See [SECURITY.md](SECURITY.md).
