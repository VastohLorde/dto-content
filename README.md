# Distrust Online content + launcher

Content packs for the Distrust Online Garry's Mod servers (a fallback for players who cannot use the Steam Workshop),
and the open-source **DTO-Launcher** that installs them and joins the server.

## Launcher

Download **DTO-Launcher.exe** from the [`installer` release](https://github.com/VastohLorde/dto-content/releases/tag/installer).

- Installs and updates the content packs into `garrysmod/addons/dto_<id>/` (packs you already get from the Workshop are skipped).
- Checks every pack against everything the game would load it from: its own install (right version AND no files missing),
  your Workshop subscriptions (including ones Steam is still downloading), the in-game `!packs` download, and the same
  files inside another addon (matched by files only the current version has, so an old version does not count).
  It re-checks when the window gets focus and every 15 minutes, and lists old packs the server no longer uses.
- Checks for pack updates and for a new launcher version every time it starts ("Check for updates" does it again).
- Leaves out the base animation files of packs 3839283085 and 3839283529 (and removes them from older installs): they
  hide the dances from the dance pack.
- **PLAY** joins the chosen hub with Steam's own `steam://connect/<address>` link.
- Imports `.gma` files you downloaded by hand (drop them on the window, or press "Import .gma...").
- English / 中文 toggle (top bar; Chinese by default on a Chinese Windows).

The exe is not code-signed, so Windows may say "Windows protected your PC": click **More info -> Run anyway**.
You can also build it yourself from `launcher/` (see below).

### What it does NOT do

This is an unofficial community tool. It is not made by, affiliated with or endorsed by Facepunch Studios or Valve.

- It does not start, patch or modify Garry's Mod or Steam. The game is started by Steam, which checks that you own it.
- It does not inject anything into the game, read its memory or change its files. It only writes inside `garrysmod/addons/`
  (and a small settings folder in `%APPDATA%\DTO-Installer`).
- It does not ship any Garry's Mod or Steam files, ask for your Steam login, or collect any data.
- It only talks to GitHub (this repository: manifest, packs, launcher updates) and the servers' public `status.json`
  (player counts).

### Self update

`launcher.json` holds the newest version, its download URL (a versioned asset, `DTO-Launcher-<version>.exe`, so a cached
old `launcher.json` never points at a newer file), sha256 and size, and the server list.
A newer version is downloaded, checked against the sha256, and swapped in (the old exe becomes `DTO-Launcher.exe.old`
and is deleted at the next start).

### Build

```
dotnet build launcher/DTO-Launcher.csproj -c Release -o out
```

Needs the .NET SDK (any recent one); the exe targets .NET Framework 4.8, which every Windows 10/11 has.
Every push that touches `launcher/` is also built by GitHub Actions (see the Actions tab).

## Installing packs by hand

The [`packs` release](https://github.com/VastohLorde/dto-content/releases/tag/packs) has one `.gma` per addon, named
`<Addon-Name>_<id>.gma`, so you can pick only the ones you want.

**Garry's Mod does not load a `.gma` file that is just dropped into `garrysmod/addons`.** It has to be unpacked into a folder.
Either:

1. Drop the `.gma` files on the launcher (or use "Import .gma..."): it checks and unpacks them for you, or
2. Unpack it with the `gmad.exe` that comes with Garry's Mod: drag the `.gma` onto
   `steamapps/common/GarrysMod/bin/gmad.exe`. It makes a folder with the same name next to the `.gma`.
   Move that folder into `garrysmod/addons/`, then restart Garry's Mod.

Packs bigger than 2 GB are split into two halves (`part 1 of 2` / `part 2 of 2`): you need both.

## Licence

The launcher source is MIT licensed (see `LICENSE`). The content packs belong to their original authors.
