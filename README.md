# DeskPilot

[![App](https://github.com/M15UK/DeskPilot/actions/workflows/app.yml/badge.svg)](https://github.com/M15UK/DeskPilot/actions/workflows/app.yml)
[![PC app](https://github.com/M15UK/DeskPilot/actions/workflows/agent.yml/badge.svg)](https://github.com/M15UK/DeskPilot/actions/workflows/agent.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**Status: step 5 of 8 is under way. Your phone shows a deck of buttons you set up yourself, live PC
stats with FPS, and a live Assetto Corsa dashboard. Follow along in the [build plan](docs/PLAN.md).**

DeskPilot turns your phone into a control deck for your gaming PC. Tap buttons to control music,
Discord and your games, and see live PC stats like temperature and FPS. It is made for gamers and
sim racers, with a live dashboard for Assetto Corsa.

## What it will do

* **Buttons:** a grid of buttons on your phone, in pages you set up yourself.
  * Key combos and macros that also work inside games
  * Open apps, games and websites
  * Music, volume for each app, and Discord mute and deafen
* **PC stats:** CPU and graphics card load and temperature, memory, and the FPS of the game you are
  playing.
* **Sim racing:** a live dashboard with speed, RPM, gear, lap times, fuel and tyre temperatures
  from Assetto Corsa.
* **Game pages:** ready made button pages for each game that open by themselves when the game
  starts.
* **Game launcher:** start your Steam, Epic and other games from your phone.

## How it will work

1. A small app runs on your PC, with an icon in the taskbar.
2. You pair your phone once by scanning a QR code on the PC. After that they talk over your home
   network, or over a USB cable on Android.
3. The PC app sends live stats to your phone, and your phone sends button presses back.

Everything stays on your own network, with no account and no cloud service. The connection is
encrypted, and only phones you paired can control your PC. For games, DeskPilot only presses keys
the normal way and reads data that games share on purpose, so it never touches a game's memory.

## Plan

1. First connection: one working Play and Pause button
2. Safe pairing with a QR code
3. The button deck
4. PC stats and FPS
5. Gaming: Assetto Corsa dashboard, game pages, game launcher and Discord
6. iPhone app
7. PC app for Mac and Linux
8. Installers and releases

The details are in the [build plan](docs/PLAN.md).

## Built with

Flutter (one app for Android and iPhone) · C# and .NET (the PC app) · GitHub Actions

## Run it on your computer

DeskPilot has two parts: the PC app on your Windows PC, and the app on your Android phone or tablet. Both
need to be on the same home network, or joined by a USB cable.

### On your Windows PC

1. Download **DeskPilot-Setup.exe** from the [latest release](https://github.com/M15UK/DeskPilot/releases/latest)
   and open it. Windows may say it protected your PC, because the installer isn't signed yet: click
   **More info**, then **Run anyway**.
2. Pick whether DeskPilot starts with Windows. Keep **PawnIO** ticked for the CPU temperature: its own
   installer opens, so click through it too. Then finish. DeskPilot opens with a QR code. It works
   once, for 5 minutes.

DeskPilot lives by the clock. Click its icon to open its window: pair another phone, link Discord, set up
USB, check FPS, or forget every phone. Closing the window keeps it running; right click the icon to quit.

### On your Android phone or tablet

1. Download **DeskPilot.apk** from the same release on the phone and open it. Android asks to allow
   installing apps from your browser; allow it once.
2. Open DeskPilot, tap **Scan the QR code** and point the camera at the QR code on your PC.

The app remembers your PC and connects by itself the next time you open it.

### Use a USB cable

A cable works without Wi-Fi.

1. In DeskPilot on the PC, click **Set up USB**. It downloads Android's USB tool from Google, once.
2. On your phone or tablet, open **Settings**, then **About phone** (or **About tablet**), then
   **Software information**, and tap **Build number** seven times. Then in **Developer options**, turn
   on **USB debugging**.
3. Plug it into the PC and tap **Allow** when it asks. The app connects over the cable by itself from
   then on.

### Updates

DeskPilot checks for a new version by itself. When one is out, an **Update** button shows in its window:
click it and DeskPilot downloads the update, checks it, installs it and starts again.

In **Settings** in the window you choose how: update by itself, checking every 6 hours, every 12 hours or
once a day; tell me and I click **Update** (the default); or off, so it only checks when you click
**Check now**. Windows asks you to allow each update.

The phone and tablet app updates the same way. Open **Settings** and look under **Updates**. When a new version
is out, tap **Update**, then **Install** on the screen Android shows. The first time, Android asks you
to allow updates from DeskPilot.

### Make the deck yours

Tap the pencil at the top. Then:

* Tap **Add button** and pick from the list. It's grouped by plugin, and the search box finds any
  action. A button that needs more, like a key shortcut, opens its settings next:
  * **Media:** play or pause, next, previous, volume up, volume down or mute.
  * **Keys:** a key combo like `Ctrl+Shift+M`. Type several with commas, like `Ctrl+C, Alt+Tab, Ctrl+V`,
    and they run one after another as a macro.
  * **Open:** an app, file, folder or website, like `C:\Games\game.exe` or `steam://rungameid/244210`.
  * **Stat:** a live reading of CPU or GPU load, RAM, CPU or GPU temperature, or the FPS of the game in
    front, shown as a number, a gauge or a chart of the last minute.
  * **Stat** with a **Sim** reading: while you drive in Assetto Corsa, your speed, RPM, gear, lap
    times, position, fuel and tyre temperatures, updated 30 times a second. The RPM gauge fills to your
    car's rev limit. Put them on a page of their own for a race dash.
  * **PC tools:** a screenshot, snipping an area, Task Manager, the desktop, closing the app in front,
    and saving an AMD or Xbox Game Bar instant replay.
  * **Volume per app:** a mixer tile with a slider and mute for each app making sound, like the game,
    Discord and the browser.
  * **Audio device:** a sound output tile. Tap your headset or speakers to play through it.
* Tap a button to change it, move it, or delete it.
* Use **Add page** and **Page settings** to make pages, like one for music and one per game.

Tap the check mark when you're done. The deck lives on your PC, so every paired phone shows the same
buttons.

### YouTube Music: queue, playlists, shuffle and repeat

The music card can move the song with any player: drag its progress bar. For YouTube Music in Brave,
Chrome or Edge, the DeskPilot extension adds shuffle, repeat, the song queue and your playlists. Tap the
list button on the music card, then tap a song or a playlist to play it.

The PC app installs the extension's folder. To add it to your browser, click **Music extension** in the
DeskPilot window on your PC:

1. Click your browser. It opens, and the address of its extensions page is copied: click the address
   bar, press Ctrl+V, then Enter.
2. Turn on **Developer mode**.
3. Click **Copy the folder**. In the browser, click **Load unpacked**, press Ctrl+V, then **Select Folder**.
4. Open <https://music.youtube.com> and play something. The Music extension window says when it works.

Using DeskPilot.exe without the installer? Download `DeskPilot-extension.zip` from the release, unzip it
and pick that folder in step 3.

The extension only talks to DeskPilot on the same PC. Your playlists show when you're signed in to
YouTube Music in that browser.

### Discord buttons

The Discord plugin has mute and deafen buttons that light up while on, and a button to leave voice. Discord
only lets an app control your voice when it's your own app, so link it once:

1. Open <https://discord.com/developers/applications>, click **New Application** and name it DeskPilot.
2. On its **OAuth2** page, add `http://127.0.0.1` under **Redirects** and save. Copy the **Client ID**, then
   click **Reset Secret** and copy the **Client Secret**.
3. In the DeskPilot window on your PC, click **Link Discord**, then paste the two. The secret stays
   hidden and is saved where only your Windows user can read it.
4. Discord asks if DeskPilot may control your voice. Click **Authorize**.

DeskPilot remembers the sign in. Discord lets only one app change your voice settings at a time.

### CPU temperature and FPS

Both need a one time setup on your PC.

**FPS** comes with DeskPilot. It counts the frames Windows itself reports, without touching the game, so
anti cheat isn't involved. Windows only allows this for users in the Performance Log Users group, so open
PowerShell as administrator and run this, then sign out of Windows and back in:

```powershell
Add-LocalGroupMember -SID S-1-5-32-559 -Member $env:USERNAME
```

**CPU temperature** needs LibreHardwareMonitor, because reading it takes a driver that Windows doesn't
have:

1. Install it in PowerShell:

   ```powershell
   winget install LibreHardwareMonitor.LibreHardwareMonitor
   ```

2. Open it and let it run as administrator. In its **Options** menu, turn on **Remote Web Server**, then
   **Run**. **Start Minimized** and **Run On Windows Startup** keep it going.
3. In its **Hardware** menu, untick everything except **CPU**. DeskPilot reads the GPU from Windows, so
   this keeps LibreHardwareMonitor's work as small as possible.

Then start DeskPilot again and add **Stat** tiles for CPU temperature and FPS.

If a tile stays empty, the DeskPilot window says why. Two checks help:

* Open <http://127.0.0.1:8085/data.json> in a browser on the PC. It should show a long list of sensors.
* Type `fps` in the DeskPilot window and press Enter, then switch to your game. After 5 seconds it shows
  the app in front and every app that is drawing frames.

Until a tool is ready, its tile shows a dash and the DeskPilot window says what is missing.

To run the tests, use `dotnet test agent/DeskPilot.slnx` (239 tests) and `flutter test` in the app
folder (126 tests).

## Limits

* Media and key buttons and the readings work on Windows only for now. Open buttons also work on a Mac.
* CPU temperature needs LibreHardwareMonitor running. FPS needs your Windows user in the Performance Log
  Users group.
* LibreHardwareMonitor's web server can be seen by other devices on your network, not just this PC.
* Key buttons can't reach a game or app that runs as administrator, unless DeskPilot runs as
  administrator too.
* A paired phone can make buttons that open any app on your PC, so only pair your own phones.
* If your PC's address on the network changes, scan a new QR code.
* **Forget this PC** in the app only removes the PC from your phone. To lock a phone out of your PC,
  type `forget` in the PC window.
* Windows comes first. Mac and Linux get the PC app later, without the game features.
* FPS and the Assetto Corsa dashboard work on Windows only. The dashboard shows dashes in menus and
  replays, and while the game is paused.
* The iPhone app needs a paid Apple developer account to go on the App Store.

## Credits

* [PhoneBox](https://github.com/ersinkoc/phonebox) (MIT license) for ideas on pairing and on
  reading PC stats. DeskPilot has its own code.
* [DeskHub](https://github.com/zacharyinserra/deskhub) (MIT license) for the idea of a desk screen
  that runs things on your PC.
* [PhoneBox Games Tab](https://github.com/lucasaz/phonebox-games-tab) (MIT license) for the idea of
  counting frames from Windows' own events.
* Not connected to Discord, Assetto Corsa, Steam or Epic Games.

## License

[MIT](LICENSE)
