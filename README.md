# HKMP.List

[![HKMP addon](docs/badges/addon.svg)](https://github.com/Extremelyd1/HKMP)
![UI in English and Russian](docs/badges/languages.svg)
[![GitHub release](https://img.shields.io/github/v/release/aristocrat27/HKMP.List)](https://github.com/aristocrat27/HKMP.List/releases)
[![GitHub downloads](https://img.shields.io/github/downloads/aristocrat27/HKMP.List/total)](https://github.com/aristocrat27/HKMP.List/releases)

An in-game menu for players, skins, teams and server rules in Hollow Knight Multiplayer.

<p align="center">
  <a href="docs/screenshots/skins.png"><img src="docs/screenshots/skins.png" width="49%" alt="Skin gallery with numbered previews and the selected skin"></a>
  <a href="docs/screenshots/server.png"><img src="docs/screenshots/server.png" width="49%" alt="Server rules for PvP, map icons, teams, skins and parries"></a>
</p>

## Features

| Menu | Functions |
| --- | --- |
| **Players** | Online players, IDs, teams and skins. Search by name, ID or team. Sort by ID or team. Player profiles with private and shared notes. |
| **Skins** | [Skin pack](https://drive.google.com/file/d/1dQDtsAniA12knZOt2vaiSQZopbN9mw3s/view) download, validation, ID conflict handling and backups. Side and bench previews. In-game selection and local overrides saved across sessions. |
| **Teams** | Rosters, transfers, team leaders and locked team skins. Restrictions on joining, switching and leaving teams. |
| **Server** | PvP, contact damage, parries, names, teams, skins and map icons. Separate damage values for nail attacks, Nail Arts, spells and charms. Offline configuration and resets. |
| **Access & bans** | Administrator roles and permissions. Direct changes or proposals for host approval. Kick, ban and unban. Authorization keys, shared notes and identity transfer. |
| **Protection** | Personal and server-wide profiles, 11 invincibility conditions and an adjustable grace period. Requires [InvincibilityMonitor](https://github.com/flibber-hk/HollowKnight.InvincibilityMonitor). |
| **Player trail** | Server permission, personal toggle, color, width and duration. |

### Event settings

- Bench saves without healing
- Warrior Dream and Mantis Lords encounters on approach
- Passage through closed arena gates
- Levers and switches through walls within nail or Nail Art reach
- Boss survival at 1 HP

### Fun features

- 45° rotation for player names, Dash Slash, Howling Wraiths, Abyss Shriek, Desolate Dive and Descending Dark
- Spell parries with Heavy Blow
- Mid-flight switching between spirit projectiles and Flukenest
- White fluke bursts on player hits
- Pogo on surfaces and Glowing Womb flies, with height from 3 to 300 (default 12)
- Nail pulls toward surfaces and summons

## Gallery

| Players | Player profile |
| :---: | :---: |
| [![Player search, sorting and inline notes](docs/screenshots/players.png)](docs/screenshots/players.png) | [![Skin override, private notes and admin notes](docs/screenshots/profile.png)](docs/screenshots/profile.png) |
| **Event settings** | **Fun features** |
| [![Bench, boss, gate and lever settings](docs/screenshots/events.png)](docs/screenshots/events.png) | [![Spell switching, parries and pogo height](docs/screenshots/fun.png)](docs/screenshots/fun.png) |
| **Protection** | **Settings** |
| [![Invincibility conditions and extra protection time](docs/screenshots/protection.png)](docs/screenshots/protection.png) | [![Key bindings, hosting, language and window settings](docs/screenshots/settings.png)](docs/screenshots/settings.png) |

## Controls

| Action | Default | Change in |
| --- | :---: | --- |
| Open or close the menu | <kbd>F7</kbd> | Settings → Keyboard |
| Open HKMP chat | <kbd>T</kbd> | Settings → Keyboard |
| Swap a spell in flight | <kbd>V</kbd> | Fun features → Swap spell · keyboard or mouse |

**Settings** also includes auto-host, retry hosting, auto-join, English and Russian, window layout reset and local preference reset. Drag the title bar to move the window or the bottom-right corner to resize it.

## Credits

- [HKMP](https://github.com/Extremelyd1/HKMP) — multiplayer framework
- [TheHuntIsOn](https://github.com/dplochcoder/TheHuntIsOn) — boss triggers and gate identification (MIT)

<details>
<summary>TheHuntIsOn — MIT license</summary>

The following notice applies to portions of `GatePass.cs` and `HuntRuntime.cs` adapted from [TheHuntIsOn at cd95d21](https://github.com/dplochcoder/TheHuntIsOn/tree/cd95d21ff61629e540f0ea371bf3c85e8b580468).

MIT License

Copyright (c) 2024 Korz

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

</details>
