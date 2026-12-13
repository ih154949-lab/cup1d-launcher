<p align="center"><img src="logo_1024.png" width="160" alt="cup1d logo"></p>

<h1 align="center">cup1d Launcher</h1>

<p align="center">The launcher for <b>bunnii</b>, a Gorilla Tag mod. Keeps bunnii up to date, turns mods on and off, and shows when your friends are online.</p>

## Download

1. Go to **[Releases](../../releases/latest)**.
2. Download **`cup1d-Launcher.exe`** (and **`bunnii.dll`** if it's there).
3. Double-click `cup1d-Launcher.exe`. It installs itself and puts a **cup1d Launcher** shortcut on your Desktop and in the Start menu (no admin needed). You can delete the downloaded file after.

To uninstall: Windows **Settings → Apps → Installed apps → cup1d Launcher → Uninstall**.

> Windows may say **"Windows protected your PC"** because the app isn't signed.
> Click **More info → Run anyway**.

## What it does

- **Update**: gets the newest bunnii and puts it in Gorilla Tag. The button turns grey when you're up to date.
- **Your mods**: turn BepInEx mods on and off, or remove them.
- **Friends**: share your friend code, add friends, see who's online or playing.
- **People's posts**: mods other people posted with the launcher.
- **Settings**: your Gorilla Tag folder, and a background with 1-3 blended colors.

You need [BepInEx](https://github.com/BepInEx/BepInEx) installed in Gorilla Tag.
Use mods in private / modded lobbies only.

## For the owner: making a release

1. On GitHub: **Releases → Draft a new release**, pick a new tag like `v1.0.1`.
2. Drag in the newest **`bunnii.dll`** (from `Gorilla Tag\BepInEx\plugins\bunnii`).
3. **Publish release.** GitHub builds `cup1d-Launcher.exe` and adds it to the release in a couple of minutes (see the Actions tab).

Every launcher built by GitHub checks this repo's newest release for `bunnii.dll`, so friends' **Update** button picks it up by itself.
