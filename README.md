<div align="center">

# Duskbar

**A notch, a dock and a calmer Windows.**

Music, files, clipboard, widgets and an AI that shows you where to click,<br>in one quiet black look for Windows 10 and 11.

[![Download](https://img.shields.io/github/v/release/acemakesgames/duskbar?label=Download&style=for-the-badge&color=c4606a)](https://github.com/acemakesgames/duskbar/releases/latest)
[![Checked](https://img.shields.io/github/actions/workflow/status/acemakesgames/duskbar/check.yml?branch=main&label=Build&style=for-the-badge&color=583670)](https://github.com/acemakesgames/duskbar/actions/workflows/check.yml)
[![Free](https://img.shields.io/badge/Price-free,_not_for_sale-1b183a?style=for-the-badge)](LICENSE.md)

[Install](#install) &nbsp;&nbsp; [Features](#what-it-does) &nbsp;&nbsp; [Guide](docs/GUIDE.md) &nbsp;&nbsp; [Safety](#is-it-safe) &nbsp;&nbsp; [Questions](docs/FAQ.md)

<img src="docs/images/hero.jpg" alt="Duskbar on a desktop: the notch open with music, a large clock and the dock" width="100%">

</div>

## What you get

| Program | What it is for |
|---|---|
| **Duskbar.exe** | The notch, dock, Start menu, settings, desktop clock and Live help |
| **DuskbarCleaner.exe** | Removes what slows Windows down and uninstalls programs completely |

Each is one small file. Nothing to install, no account, no ads, no tracking. They work separately, so use one or both.

## Install

**You need** Windows 11, or Windows 10 version 1903 or newer, 64-bit.

1. Open the **[newest release](https://github.com/acemakesgames/duskbar/releases/latest)** and download **`Duskbar-x.y.z.zip`** under *Assets*.
2. Right-click the zip, choose **Extract All**, and put the folder where it can stay, for example in Documents.
3. Open **`Duskbar.exe`**.
4. Read the first window, choose whether Duskbar starts with Windows and updates itself, and press **Agree and start**.

> [!NOTE]
> **"Windows protected your PC"?** Duskbar has no paid signing certificate, so Windows doesn't know it yet. Make sure you downloaded it from this page, and [check the file](.github/SECURITY.md#check-a-download-yourself) if you like. Then press **More info** and **Run anyway**.

**To remove it:** Settings > General, turn off *Start with Windows*, press **Quit**, and delete the folder. The Windows taskbar comes back when Duskbar closes.

## What it does

### The notch

Rest the pointer on it to open it. Scroll on it for volume, middle-click to play or pause.

<img src="docs/images/tabs.jpg" alt="Six tabs of the notch: music, widgets, clipboard, quick controls, reminders and file shelf" width="100%">

Music with synced lyrics, favourite sites, notifications, stream chat, a shelf for files, clipboard history, widgets with a focus timer, reminders you type in plain words, quick controls, apps and sound output. Turn off any tab, or change their order.

### Live help

Say or type what you want to do. An AI looks at your screen, explains each step and points at the right button. Click the wrong thing and it tells you. Jump ahead and it follows. **It never clicks or types for you.**

<img src="docs/images/live-help.jpg" alt="Live help: a virtual cursor points at Display in search and says to click it" width="100%">

Works with your own key for Gemini (has a free tier), ChatGPT or Claude, with other services that use the OpenAI format, or with an AI on your own PC. [How to set it up](docs/GUIDE.md#live-help)

### Dock and Start

Your taskbar apps in a dock that moves away when a window needs the space. Start opens with the Windows key and finds apps, settings and files, searches the web and works out sums.

<img src="docs/images/start.jpg" alt="The Start menu above the dock" width="100%">

### Themes and settings

Eight themes that also colour the title bars of other programs, any accent colour, and Windows' most used settings in the same window.

<img src="docs/images/settings.jpg" alt="The Look and Notch pages in Settings" width="100%">

### Duskbar Cleaner

One **Optimize** button, with every change listed before you press it. Remove preinstalled apps, uninstall programs including what they leave behind, stop startup apps, repair Windows, and install apps in one go. Switches show how your PC is really set, and turning one off puts the old value back.

<img src="docs/images/cleaner.jpg" alt="Duskbar Cleaner with the Optimize button and the list of tweaks" width="100%">

> [!IMPORTANT]
> The Cleaner changes Windows. Make a backup first. Restore points and Undo help, but removed programs and deleted files don't come back.

*The pictures were drawn by the programs themselves, with made-up music and files, on an illustrated background.*

## Light on your PC

- Drawn without the graphics card, so games keep it to themselves
- Steps aside in fullscreen games
- No services, no drivers, and no packages beyond what Windows has
- Live help sends pictures only when something changed, and stops by itself after three quiet minutes

You can measure it on your own PC: `Duskbar.exe --bench result.txt`

## Is it safe?

Don't take my word for it: **all of the source code is here for anyone to read, check and build.**

- **Nothing is sent to me.** There is no server of mine. [What goes online, and when](PRIVACY.md)
- **Updates are signed.** Duskbar installs an update only if it is signed with a key that isn't stored on GitHub. You choose *Automatic*, *Ask* or *Off*. [How it works](.github/SECURITY.md#how-updates-are-protected)
- **Your AI key** is encrypted by Windows and only sent to the AI you chose.
- **If something goes wrong**, a small guard puts the Windows taskbar back.

## Documentation

| | |
|---|---|
| [Guide](docs/GUIDE.md) | Every part, shortcuts, and setting up Live help |
| [Questions and problems](docs/FAQ.md) | Warnings, limits and fixes |
| [Building](docs/BUILDING.md) | From source, tests and how the code is laid out |
| [What's new](CHANGELOG.md) | Changes in each version |
| [Contributing](.github/CONTRIBUTING.md) | Ideas and fixes are welcome |

## License

Copyright (c) 2026 **Tristan Liebenberg**. [Full license](LICENSE.md), [terms of use](TERMS.md), [third-party notices](THIRD-PARTY-NOTICES.md).

| You may | You may not |
|---|---|
| Use it for free, also at work | Sell it, or anything made from it |
| Read, check and change the code | Say that you made Duskbar or that its code is yours |
| Share it for free, changed or not | Remove the credit or the license |
| Call the parts you add your own | Share your version as just "Duskbar" |

Sharing your own version? Name it **"Duskbar - Your Name Edition"**, publish its source, and keep this line in it:

> Based on Duskbar by Tristan Liebenberg - https://github.com/acemakesgames/duskbar

The code is open for everyone to read. Because selling isn't allowed, the exact word for this license is *source-available*.

**Duskbar comes without any warranty, and you use it at your own risk.** It is an independent project, not connected to or endorsed by Microsoft, Google, OpenAI, Anthropic or any other company named here. Many of the Cleaner's tweaks and its app list come from [WinUtil](https://github.com/ChrisTitusTech/winutil) (MIT license), which doesn't endorse Duskbar either.
