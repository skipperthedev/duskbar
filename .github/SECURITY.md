# Security

## Reporting a problem

Please **don't open a public issue** for a security problem. Use **[Report a vulnerability](https://github.com/acemakesgames/duskbar/security/advisories/new)**, which only the author can read. Say which version, what happens, and how to repeat it.

This is a free project by one person, so there is no reward and no promised answer time, but reports are read and taken seriously. Only the newest version gets fixes. Test only on your own PC.

## How updates are protected

- Updates come only from this project's GitHub releases, over HTTPS. There is no server of the author's to attack or to collect anything.
- Every release has a list with the SHA-256 of each program. The list is signed with an RSA-3072 key, whose private half exists only offline from GitHub, encrypted on the author's PC.
- Duskbar holds the public half. It refuses a list that isn't signed by that key, a program that doesn't match the list, any other file name, and any version that isn't newer. Someone who took over the GitHub account still couldn't send you a changed program through the updater.
- If a new version closes right after starting, the one before it comes back.

## Check a download yourself

Each release has `SHA256SUMS.txt`. Compare it with:

```powershell
Get-FileHash .\Duskbar.exe
```

The programs don't have a paid Windows code-signing certificate, so Windows may warn you the first time. You can read every line of the source here and [build it yourself](../docs/BUILDING.md).
