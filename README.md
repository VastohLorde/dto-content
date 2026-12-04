# Distrust Online content packs

Direct downloads of the Distrust Online server content, for players who cannot or do not want to use the Steam Workshop.
The Workshop stays the normal way; this is the fallback. Content is shared with the permission of its creators; the
project makes no profit.

## Easiest: the installer

1. Download `DTO-Installer.bat` and `DTO-Installer.ps1` from the [installer release](../../releases/tag/installer) into one folder.
2. Close Garry's Mod, double-click `DTO-Installer.bat`.
3. It finds your Garry's Mod, lists every pack, and offers **Install** (missing), **Update** (a newer version exists)
   and **Reinstall** (download again). Packs go into `garrysmod/addons/` as `<id>.gma`.

## In game

Type `!packs` (or `st_packs` in the console) on the server. Small packs download from the menu; big ones use the installer.

## Files

- `manifest.json` - every pack: id, title, size, sha256, url (and `parts` for packs over GitHub's 2 GB file limit).
- Releases: tag `packs` holds the packs, tag `installer` the installer.
