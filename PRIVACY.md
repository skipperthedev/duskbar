# Privacy

Last changed: 23 December 2026

**Duskbar has no accounts, no ads, no tracking and no server of its own. The author receives nothing about you or your PC.**

## What stays on your PC

| What | Where |
|---|---|
| Settings, pinned apps, reminders, sites | `%APPDATA%\Duskbar` |
| Your AI key | Same folder, encrypted by Windows for your account. Never part of exported settings. |
| What you copy | In memory only, gone when Duskbar closes. Copies that password managers mark as private are skipped. |
| Notifications | Read from Windows and shown. Not saved. |
| What the Cleaner needs for Undo | `HKEY_LOCAL_MACHINE\SOFTWARE\Duskbar` |

## What goes online, and when

| When | Where to | What is sent |
|---|---|---|
| Updates are on **Automatic** or **Ask**, about once a day, or you press **Look now** | GitHub | A plain download request. No name, ID or details of your PC. |
| You type a town for the weather | open-meteo.com | The town, then its position |
| You turn on lyrics | lrclib.net | Song title and artist |
| You use Live help | The AI you chose: Google, OpenAI, Anthropic, or an address you entered | Your main screen, your questions, clicks, and your voice while the microphone is on |
| You search the web from Start | Google, in your browser | What you typed |
| You open a site, chat or download page | That site, in your browser | What your browser always sends |
| You install or update apps in the Cleaner | Microsoft's WinGet and the app's maker | What WinGet sends |

As with every internet connection, these services see your IP address. Their own privacy rules apply:
[GitHub](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement), [Open-Meteo](https://open-meteo.com/en/terms), [LRCLIB](https://lrclib.net), [Google](https://policies.google.com/privacy), [OpenAI](https://openai.com/policies/privacy-policy/), [Anthropic](https://www.anthropic.com/legal/privacy), [Microsoft](https://privacy.microsoft.com/privacystatement).

"To phone" on the shelf lends the files you picked to devices on your own network, for ten minutes, to whoever has the code. Nothing is uploaded.

## Live help

- It is off until you set up an AI and open it. It stops when you close it, and by itself after three quiet minutes.
- Duskbar doesn't save pictures or sound. It sends no pictures while a password program it recognizes is in front. It can't recognize every private window, so close those first.
- **With a free Gemini key, Google may use what is sent to improve its products, and people may review it.** Don't show anything private with a free key.
- With an AI that runs on your own PC, such as Ollama, nothing leaves it.

## Deleting everything

Quit Duskbar, then delete its files and the folder `%APPDATA%\Duskbar`. For the Cleaner, undo what you want undone first, then delete the registry key above. Delete AI keys on the page of the company that gave them to you.

## Issues on GitHub

What you write in an issue is public. Remove names, keys and private pictures first.
