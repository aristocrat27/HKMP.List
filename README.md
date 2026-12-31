# HKMP.List

[![HKMP addon](docs/badges/addon.svg)](https://github.com/Extremelyd1/HKMP)
![UI in English and Russian](docs/badges/languages.svg)
[![GitHub release](https://img.shields.io/github/v/release/aristocrat27/HKMP.List)](https://github.com/aristocrat27/HKMP.List/releases)
[![GitHub downloads](https://img.shields.io/github/downloads/aristocrat27/HKMP.List/total)](https://github.com/aristocrat27/HKMP.List/releases)

An in-game menu for players, skins, teams and server rules in Hollow Knight Multiplayer.

Requires HKMP and Satchel. Use the same version of HKMP.List on the host and all clients.

<details>
<summary>Screenshots</summary>

| Skins | Event settings |
| :---: | :---: |
| [![Skin gallery with numbered previews and page controls](docs/screenshots/skins.png)](docs/screenshots/skins.png) | [![Arena gates that lock after a player's first hit against a boss](docs/screenshots/events.png)](docs/screenshots/events.png) |
| **Players** | **Server** |
| [![Player search, sorting and inline notes](docs/screenshots/players.png)](docs/screenshots/players.png) | [![Server rules for PvP, map icons, teams, skins and parries](docs/screenshots/server.png)](docs/screenshots/server.png) |
| **Fun features** | **Protection** |
| [![Spell switching, parries and pogo height](docs/screenshots/fun.png)](docs/screenshots/fun.png) | [![Invincibility conditions and extra protection time](docs/screenshots/protection.png)](docs/screenshots/protection.png) |

**Player trail**

[![Trail layer, color palette, RGB sliders, length, width, roundness and animation selector](docs/screenshots/trail.png)](docs/screenshots/trail.png)

</details>

## Features

| Menu | Functions |
| --- | --- |
| **Players** | Online players, IDs, teams and skins. Search by name, ID or team. Sort by ID or team. Player profiles with private and shared notes. |
| **Skins** | [Skin pack](https://drive.google.com/file/d/1dQDtsAniA12knZOt2vaiSQZopbN9mw3s/view) download, validation, ID conflict handling and backups. Side and bench previews. In-game selection and local overrides saved across sessions. |
| **Teams** | Rosters, transfers, team leaders and locked team skins. Hosts and team administrators can allow each leader to manage the team's skin. Restrictions on joining, switching and leaving teams. |
| **Server** | PvP, contact damage, parries, names, teams, skins and map icons. Separate damage values for nail attacks, Nail Arts, spells and charms. Offline configuration and resets. |
| **Access & bans** | Administrator roles and permissions. Direct changes or proposals for host approval. Kick, ban and unban. Authorization keys, shared notes and identity transfer. |
| **Protection** | Personal and server-wide profiles, 11 invincibility conditions and an adjustable grace period. Requires [InvincibilityMonitor](https://github.com/flibber-hk/HollowKnight.InvincibilityMonitor). |
| **Player trail** | Server permission, personal toggle, front or back layer, color presets, RGB sliders, HEX input, width, duration and roundness. Hide another player's trail locally from their profile. |

Drag the marker on the skin preview to choose where your trail starts. Place it inside the silhouette or beside it. **Behind character** hides the part covered by your character. The marker follows the chosen detail across animation frames. When a pose hides that detail, the tracker estimates its position from the frame bounds.

With a save loaded, open the arrow above the character to browse pages of animations. Pause or use the lower arrows to inspect individual frames. **Edit point** returns to the starting pose. **Roundness** smooths bends along the whole trail, from the original path at 0 to the widest curves at 12.

List prepares both skin previews during installation and saves them by skin ID across sessions. Use **Refresh previews** to rebuild them after replacing a skin. Clear the skin ID field in a player profile to remove an override.

### Event settings

- Bench saves without healing
- Warrior Dream and Mantis Lords encounters on approach
- Passage through closed arena gates. By default, each player loses passage on their first damaging hit against the boss. Turn off **Lock gates after the first hit** for unrestricted passage, especially when bosses are kept alive at 1 HP.
- Levers and switches through walls within nail or Nail Art reach
- Boss survival at 1 HP

### Fun features

- 45° rotation for player names, Dash Slash, Howling Wraiths, Abyss Shriek, Desolate Dive and Descending Dark
- Spell parries with Heavy Blow
- Mid-flight switching between spirit projectiles and Flukenest
- White fluke bursts on player hits
- Pogo on surfaces and Glowing Womb flies, with height from 3 to 300 (default 12)
- Nail pulls toward surfaces and summons

## Controls

| Action | Default | Change in |
| --- | :---: | --- |
| Open or close the menu | <kbd>F7</kbd> | Mods → HKMP.List |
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
