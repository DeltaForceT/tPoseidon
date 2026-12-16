<p align="center">
  <img src=".github/assets/logo.png" alt="tPoseidon" width="480">
</p>

<p align="center"><strong>A server emulator for the Trickster Online KR 2014 client. Run your own world, the way it used to be.</strong></p>

<p align="center">
  <a href="https://github.com/DeltaForceT/tPoseidon/actions/workflows/ci.yml"><img alt="Build" src="https://github.com/DeltaForceT/tPoseidon/actions/workflows/ci.yml/badge.svg"></a>
  <a href="https://github.com/DeltaForceT/tPoseidon/releases"><img alt="Latest release" src="https://img.shields.io/github/v/release/DeltaForceT/tPoseidon?include_prereleases&label=release"></a>
  <a href="LICENSE"><img alt="License: GPL v3 or later" src="https://img.shields.io/badge/license-GPL--3.0--or--later-blue"></a>
  <img alt="Platforms: Windows, Linux" src="https://img.shields.io/badge/platforms-Windows%20%7C%20Linux-lightgrey">
  <a href="https://discord.gg/7nvdKhMhE"><img alt="Discord" src="https://img.shields.io/badge/Discord-join-5865F2?logo=discord&logoColor=white"></a>
</p>

<p align="center">
  <a href="https://github.com/DeltaForceT/tPoseidon/releases"><strong>Download</strong></a> &middot;
  <a href="https://github.com/DeltaForceT/tPoseidon/wiki"><strong>Wiki (guides)</strong></a> &middot;
  <a href="https://discord.gg/7nvdKhMhE"><strong>Discord</strong></a> &middot;
  <a href="#getting-started">Getting started</a> &middot;
  <a href="docs/beta/SYSTEMS.md">Systems status</a> &middot;
  <a href="https://github.com/DeltaForceT/tPoseidon/issues/new?template=bug_report.yml">Report a bug</a>
</p>

tPoseidon runs every server the game needs (login, channel, master, system, game) on your own computer, so you can play again and host for your friends. I aim for the original game: the same screens, the same flow, the same mechanics, and 1x rates out of the box. When you want your own world, the control panel has editors for nearly everything in it.

**New here?** The [wiki](https://github.com/DeltaForceT/tPoseidon/wiki) has step-by-step guides: installing, hosting for friends, accounts, the launcher, GM tools, backups and troubleshooting. Questions: the [Discord](https://discord.gg/7nvdKhMhE).

<p align="center">
  <img src=".github/assets/panel.png" alt="The control panel with every server running" width="720">
</p>

## What you get

- **An installer.** Download one file, answer a few questions, and your server is running.
- **A control panel** in English, Korean, Simplified Chinese, Japanese and Brazilian Portuguese. Start, stop, back up, read logs, look after players, update tPoseidon itself.
- **Editors, no code needed:** maps, NPC dialogues, quests, shops, drops, seasonal events and clothes. What you make is saved as content packs you can share, switch off or remove.
- **A launcher for your players** with your name, your pictures, your news and automatic updates.
- **The game itself:** all jobs and skills, quests, pets, guardians, guilds, parties, couples, card battle, My Camp, PvP, the item shop and more. [What works](docs/beta/SYSTEMS.md) lists every system.

| | |
|---|---|
| ![Change what an NPC says and offers](.github/assets/npc-dialogue.gif) | ![Dress a character and change the colours](.github/assets/fashion.gif) |
| **Map and NPC editor.** Move NPCs, add monsters and portals, paint tiles, write dialogues and quests. | **Dressing room.** Recolour the game's clothes or draw your own, then wear them in the game. |
| ![Draw your own hat on the character](.github/assets/drawing.gif) | ![Start a seasonal event](.github/assets/events.gif) |
| **Drawing room.** Paint hats, capes, weapons and shields right on the character. | **Events.** Halloween, Christmas, New Year, Valentine's Day, or one of your own. |

## The rules that matter

- **Free software.** tPoseidon is licensed under the [GNU GPL v3 or later](LICENSE). Run it, change it, host it and share it, modified or not. If you hand out copies, pass on the source and the same license with them.
- **No wipes.** Your accounts and characters live in your own database. Updates migrate it. Back up before every update.
- **Bring your own unmodified KR 2014 client (2014.01.28).** I don't ship it. Use a clean copy straight from the original installer or archive: clients changed by other servers or tools (translations, patched exes, other data files) break tPoseidon in ways that are hard to see. Never share client or game files in this project's spaces.
- **tPoseidon changes your game client.** When the game starts, tPoseidon changes a few bytes in your own KR 2014 client and some of its data files: server addresses, text handling and small fixes. Every change is checked against the original bytes first, nothing is written if the client is not the original KR 2014 build, the untouched program is kept as `Trickster.bin.tposeidon-original`, and **Restore originals** puts it back. The installers show the license and this notice and ask you to confirm them. [What tPoseidon changes in your game client](docs/client-changes.md) lists all of it.
- **Put your version in every bug report**, for example `1.1.0`. `tposeidon status` prints it.
- **Report security problems privately.** See [SECURITY.md](SECURITY.md). Don't post them in issues or on the forum.
- **Be respectful.** Everyone follows the [Code of Conduct](CODE_OF_CONDUCT.md).

## Where it stands

**Latest release: [1.1.0](https://github.com/DeltaForceT/tPoseidon/releases/tag/v1.1.0).** Play in English, Brazilian Portuguese, Japanese or Simplified Chinese, and change almost everything the game knows in the new Game data editor. This release adds two small tables to the database, so back it up before you update. Every change is in the [CHANGELOG](CHANGELOG.md).

Out of beta does not mean free of bugs. Many systems are finished and tested with my own test clients but have few hours of real play behind them. [docs/beta/SYSTEMS.md](docs/beta/SYSTEMS.md) says for every system whether I have seen it work in play. When something breaks, [How to report a bug](docs/beta/how-to-report-a-bug.md) explains what I need from you.

Next: the language of the game client, then a full play-through of items and equipment.

## Requirements

| You need | Notes |
|---|---|
| **Windows 10 or 11, 64-bit, or Linux x64** | The Linux package runs the servers and the `tposeidon` command; players confirmed it works. The control panel on Linux and the game client under Wine are less tested. There is no macOS package yet: I have not been able to test it. |
| **PostgreSQL 14 or newer** | Installed by you, or run in Docker. It holds the accounts and characters. Steps: [Installing](https://github.com/DeltaForceT/tPoseidon/wiki/Installing). |
| **Your own unmodified KR 2014 client (2014.01.28)** | Not included, and never shared here. Every player uses their own clean copy, not one changed by another server or tool. |

Nothing else: the release packages carry their own .NET runtime.

**What tPoseidon does with your client folder**

This is a short version. The full list is in [What tPoseidon changes in your game client](docs/client-changes.md).

- Reads the game data it needs from it. Nothing is downloaded.
- Points the client at your server when you press Play, and keeps the original file next to it (`.tposeidon-original`).
- Picks Korean or English mode from the client's own data. You can change it in the panel under **Tools**, **Translation studio**, **Client language**.
- Checks the folder during setup and offers a **Fix** for what the server needs (with backups and **Restore originals**).

**The game client on Linux** needs Wine. When you press Play, tPoseidon writes the window settings into your Wine prefix (`WINEPREFIX`, or `~/.wine`) and keeps Wine's output in `log/client-wine.log`; if the client closes within ten seconds of starting, the panel and `tposeidon play` say so and point to that log. If the screen still flickers, run `winecfg`, open **Graphics** and enable **Emulate a virtual desktop**.

The details are in the wiki: [Client check](https://github.com/DeltaForceT/tPoseidon/wiki/Client-check) and [Playing and the launcher](https://github.com/DeltaForceT/tPoseidon/wiki/Playing-and-the-launcher).

## Getting started

1. Install PostgreSQL if you don't have it yet. Note the admin login and its password.
2. **Windows:** download `tposeidon-setup-<version>-win-x64.exe` from the [Releases](https://github.com/DeltaForceT/tPoseidon/releases) page and open it. Pick a language and a folder; the setup of your server opens by itself. It needs no administrator rights. Prefer a plain folder? Take the zip, unpack it somewhere you can write to and open `tposeidon-panel.cmd`.
   **Linux:** download the `.tar.gz`, unpack it in your home folder and run `./tposeidon setup` in a terminal there.
3. Setup asks where your client is, who is going to play (this PC, your LAN or the internet), how to reach PostgreSQL, a name and password for your game account, and which account Play logs in with (the one you just made, unless you pick another that already exists). It also asks for the rules of your server: the item shop, guild coins, character slots and, in the panel, the EXP, TM, Galder and drop rates. It then reads the game data it needs from your client and creates the database tables. The PostgreSQL admin password is only used for that and isn't saved.
4. Finish setup with the box ticked and your servers start and the panel opens. In a terminal it is:

   ```
   tposeidon start
   tposeidon status
   ```

5. Press **Play** in the panel, or run `tposeidon play`, to start your client pointed at your server. It logs in by itself with your Play account. To use another account, pick it behind the arrow beside **Play**, or run `tposeidon play --account <name>`.

### Let friends play

- **Accounts.** Setup makes one account, yours. Make one for every other player with `tposeidon account add <name>`, or in the panel under **Security**, **Player accounts**. [Accounts and character slots](https://github.com/DeltaForceT/tPoseidon/wiki/Accounts-and-character-slots) has the rest.
- **Who can connect.** Only you, your home network or the internet. [Choosing who plays](https://github.com/DeltaForceT/tPoseidon/wiki/Choosing-who-plays) lists the ports to open.
- **The launcher.** Friends need their own KR 2014 client and the launcher, not the server package. Give them `tposeidon-launcher-<version>-win-x64.zip` and the server file from the panel's **Launcher**, **Share server file**. [Playing and the launcher](https://github.com/DeltaForceT/tPoseidon/wiki/Playing-and-the-launcher) walks you through it.
- **Your own launcher.** The panel builds an installer with your server's name, logo, colours and news: [Making your own launcher](https://github.com/DeltaForceT/tPoseidon/wiki/Making-your-own-launcher).

Opening your server to the internet? Read [Hosting securely](docs/install/hosting-securely.md) first: which ports to open, why floods need protection in front of the server, and how the connection guard works.

### Update tPoseidon

The panel tells you when there is a new release. Click **Update now** and it warns your players, stops the servers, backs up the database, replaces the program, starts everything again and checks that it works. If the new version does not start, it puts the old one and your backup back. I sign every release, and the panel refuses a download whose signature or checksum does not match.

On Linux or a headless server use `tposeidon update check` and `tposeidon update install`. You can also run a newer installer over your folder, or unpack the new release over it. [Updating tPoseidon](docs/install/updating.md) has the whole story.

## The control panel

| Button | What is behind it |
|---|---|
| **Play** | Your game client, logged in and pointed at your server. The arrow picks the account, the client language and the window size. |
| **GM** | Find, move, kick, block or reward players, set levels, spawn monsters, send notices, run events and quizzes, look after guilds. |
| **Tools** | Map editor, Game data editor (with Shops and My Shop), Fashion, Drops, Events and Content packs. Each opens in its own window and can show you around. |
| **Launcher** | Build a launcher, share a server file, write news, publish updates. |
| **Security** | The connection guard, player accounts and GM accounts. |
| **Settings** | Rates and rules, network and ports, game client, updates, language, maintenance. |

Minimise the panel and it becomes a small bubble that shows the state of your servers and opens the same tools. The guides are in [docs/tools/panel.md](docs/tools/panel.md) and in the wiki: [The control panel](https://github.com/DeltaForceT/tPoseidon/wiki/The-control-panel), [Making your own content](https://github.com/DeltaForceT/tPoseidon/wiki/Making-your-own-content), [Game master tools](https://github.com/DeltaForceT/tPoseidon/wiki/Game-master-tools).

Everything the panel does to run a server works from the command line too: `tposeidon --help` lists the commands.

## NPC scripting

You can add NPCs, quests and events without touching C#. Scripts are plain text files (`.tscript`) that the game server loads at start-up and reloads while it runs. Check them with `tposeidon scripts check` and reload with `tposeidon scripts reload`.

The [scripting reference](docs/scripting/README.md) has the language, and [four examples](docs/scripting/examples) show a greeter, a daily login reward, a fetch quest and a GM event.

## Community

Join the tPoseidon Discord: **https://discord.gg/7nvdKhMhE**

- `#announcements`: every new release, posted automatically.
- `#help-setup`: questions about installing and hosting.
- `#bug-reports`: report a problem with the template in the channel. Complete reports are copied to the GitHub issue tracker, and the bot tells you in your thread when the fix is out.
- `#suggestions`, `#general` and `#screenshots`.

Game and server files are not allowed there, or anywhere else in this project's spaces: posts that share or ask for them are removed.

## Reporting bugs and ideas

- **Bug:** use the [Bug report form](https://github.com/DeltaForceT/tPoseidon/issues/new?template=bug_report.yml), or post on the forum with [the forum template](docs/beta/forum-bug-report-template.md). Include your version, your system, the steps and the server logs.
- **Idea:** use the [Feature request form](https://github.com/DeltaForceT/tPoseidon/issues/new?template=feature_request.yml).
- **Stuck on setup?** Ask in the `#help-setup` channel on [Discord](https://discord.gg/7nvdKhMhE), on the forum or in [Discussions](https://github.com/DeltaForceT/tPoseidon/discussions). The issue tracker is for bugs.
- **Security problem?** See [SECURITY.md](SECURITY.md).

## Building from source

You need the .NET 8 SDK.

```
dotnet build tPoseidon.sln
```

You can fork it, change it and build your own version. If you want a change in tPoseidon itself, send a pull request; see [CONTRIBUTING.md](CONTRIBUTING.md).

## How it was made

tPoseidon was built through reverse engineering and my own packet captures. No original code, binaries or game files are included in this repository or in the release packages.

## License

tPoseidon is free software: you can redistribute it and modify it under the terms of the GNU General Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. The full text is in [LICENSE](LICENSE). It comes with no warranty.

During the beta tPoseidon had its own license that did not allow forks or modified copies, and the plan was to move to the AGPL at 1.0. I chose the GPL instead because I want to give the community freedom: you can run a modified server without having to publish your changes. Only when you give copies of it to someone else do they get the source too.

Trickster Online, its client, art, music, data and trademarks belong to their owners. They aren't part of this project and the license doesn't cover them; see [NOTICE](NOTICE). tPoseidon is a fan project and has nothing to do with the game's owners.
