# Guide

[Back to the main page](../README.md)

- [Shortcuts](#shortcuts)
- [The notch](#the-notch)
- [Dock and Start](#dock-and-start)
- [Live help](#live-help)
- [Updates](#updates)
- [Duskbar Cleaner](#duskbar-cleaner)
- [Commands](#commands)

## Shortcuts

| Do this | To |
|---|---|
| Rest the pointer on the notch | Open it |
| Scroll on the notch | Change the volume |
| Middle-click the notch | Play or pause |
| Right-click the notch, or <kbd>Win</kbd>+<kbd>I</kbd> | Open Settings |
| <kbd>Win</kbd>, or <kbd>Win</kbd>+<kbd>S</kbd> | Open Start |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>H</kbd> | Open or close Live help (turn on in Settings > Live help) |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>M</kbd> | Mute the microphone everywhere (turn on in Settings > Extras) |

## The notch

| Tab | What it does |
|---|---|
| Music | Shows and controls what is playing. Lyrics if you turn them on. |
| Sites | Your favourite pages |
| Notifications | What Windows shows, in one list |
| Stream chat | Keeps a Twitch chat on top |
| File shelf | Drop files here and drag them out somewhere else. **To phone** shares them on your own network for ten minutes. |
| Clipboard | What you copied since Duskbar started. Nothing is saved to the drive. |
| Widgets | Clock, processor, memory, drive, weather, a second clock and a focus timer. While the timer runs, the notch counts down. |
| Reminders | Type `Tea in 10 min`, `call Sam 17:30` or `stretch every day 9:00` |
| Quick controls | Volume, microphone, Wi-Fi, Bluetooth, dark mode, full power, keep awake |
| Apps | Find and open any app |
| Sound output | Switch between speakers and headphones |

Settings > Notch changes its shape, place and size. Settings > Tabs turns tabs off or moves them.

## Dock and Start

- What you pin to the taskbar in Windows also appears on the dock. Right-click an app to take it off or keep it.
- The dock hides when a window needs the space. Settings > Dock has *Smart*, *Always* and *Never*.
- In Start, type a name, a setting, a file or a sum such as `12*19`. Right-click an app to pin it.
- While a program that runs as administrator is in front, or in fullscreen games, the Windows key works as usual.

## Live help

1. Press the **Live help** button on the dock, then **Set up an AI**.
2. Choose an AI. Duskbar opens the page where that company gives you a key.
3. Sign in there, make a key and press copy next to it. Duskbar notices it, tests it and connects.

| AI | How it helps | Cost |
|---|---|---|
| Gemini | Live: sees the screen as it changes, hears you and talks back | Free tier with limits |
| ChatGPT | Live voice, with a new picture when you speak, click or the screen changes | Paid by use |
| Claude | Looks after every click. Windows reads the answers aloud. | Paid by use |
| Other | Any address with the OpenAI chat format, or an AI on your own PC such as Ollama | Depends |

**Use of your AI's limit** starts on *Light*, which lasts longest. *Normal* and *Full* look more often. **Think before each step** makes it slower and more careful.

Good to know:

- It sees everything on your **main screen**. Close private things first. With a free Gemini key, Google may use what is sent to improve its products.
- It can be wrong. Read before you pay, delete or send.
- It never clicks or types for you.

## Updates

Settings > General > **Get new versions**:

- **Automatic**: downloads new versions, checks their signature and restarts Duskbar while you aren't using the PC.
- **Ask**: tells you and waits.
- **Off**: never asks GitHub.

If a new version doesn't start, the old one comes back.

## Duskbar Cleaner

Windows asks for administrator rights, because it changes Windows itself.

| Page | What it does |
|---|---|
| Home | The **Optimize** button, with everything it will do and the numbers before and after |
| Debloat | Removes preinstalled apps, or gets them back |
| Uninstall | Runs a program's own uninstaller, then lists what it left behind |
| Startup | Chooses what opens with Windows |
| Tweaks | Switches for speed, privacy and looks. Off puts back what was there before. |
| Apps | Installs and updates apps through Microsoft's WinGet |
| Repair | Windows files, Windows Update, network and more |
| More | Update mode, Windows features, a Windows 11 installer, saved choices |

No tool makes every PC ten times faster. Slower PCs with little memory and many startup apps gain the most.

## Commands

| Command | What it does |
|---|---|
| `Duskbar.exe --quit` | Closes Duskbar and brings the taskbar back |
| `Duskbar.exe --settings` | Starts with Settings open |
| `Duskbar.exe --bench result.txt` | Measures processor and memory use |
| `DuskbarCleaner.exe --practice` | Shows everything working without changing the PC |
