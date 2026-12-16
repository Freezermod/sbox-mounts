# sbox-mounts
This is the home of the game mounts included with [s&box](https://sbox.game/).

Mounts let s&box load content from Steam games you own and have installed, converting their models, maps, materials, sounds, and more into s&box resources at runtime.
Players can then use that content in the Sandbox mode and other workshop games.

See the full [Mount API docs](https://sbox.game/dev/doc/game-mounts/) to learn more.

## Supported games

**We support 55 of the 152,290 games released on Steam. Only 152,235 to go.** ([SteamDB, 4 December 2026](https://steamdb.info/stats/releases/))

✅ supported · ⚠️ partial · ❌ not supported · ➖ not applicable · ❔ unverified

Games are ordered within each engine by the share of applicable features supported, with partial support breaking ties.

### Source 2

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Aperture Desk Job](https://store.steampowered.com/app/1902490) | `deskjob` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Artifact Classic](https://store.steampowered.com/app/583950) | `artifact` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Artifact Foundry](https://store.steampowered.com/app/1269260) | `artifactfoundry` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [CATLINES](https://store.steampowered.com/app/5300870) | `catlines` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Counter-Strike 2](https://store.steampowered.com/app/730) | `cs2` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Deadlock](https://store.steampowered.com/app/1422450) | `deadlock` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Dota 2](https://store.steampowered.com/app/570) | `dota2` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Dota Underlords](https://store.steampowered.com/app/1046930) | `underlords` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Half-Life: Alyx](https://store.steampowered.com/app/546560) | `hlalyx` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [SteamVR Home](https://store.steampowered.com/app/250820) | `steamvrhome` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [The Lab - Robot Repair](https://store.steampowered.com/app/450390) | `robotrepair` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |

### Source 1

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Counter-Strike: Source](https://store.steampowered.com/app/240) | `css` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Garry's Mod](https://store.steampowered.com/app/4000) | `gmod` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Half-Life&nbsp;2 (+&nbsp;Episodes)](https://store.steampowered.com/app/220) | `hl2` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Team Fortress 2](https://store.steampowered.com/app/440) | `tf2` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Day of Defeat: Source](https://store.steampowered.com/app/300) | `dods` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Titanfall 2](https://store.steampowered.com/app/1237970) | `r2` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Bloody Good Time](https://store.steampowered.com/app/2450) | `bgt` | ❔ | ✅ | ⚠️ | ✅ | ✅ | ✅ | ✅ |
| [Left 4 Dead](https://store.steampowered.com/app/500) | `l4d` | ⚠️ | ❌ | ✅ | ⚠️ | ⚠️ | ⚠️ | ⚠️ |
| [Counter-Strike: Global Offensive](https://store.steampowered.com/app/4465480) | `csgo` | ⚠️ | ⚠️ | ⚠️ | ⚠️ | ❔ | ❔ | ❔ |
| [Left 4 Dead 2](https://store.steampowered.com/app/550) | `l4d2` | ⚠️ | ❌ | ⚠️ | ⚠️ | ❔ | ❔ | ❔ |
| [Jabroni Brawl: Episode 3](https://store.steampowered.com/app/869480) | `jbep3` | ⚠️ | ❔ | ⚠️ | ⚠️ | ❔ | ❔ | ❔ |
| [Portal](https://store.steampowered.com/app/400) | `portal` | ⚠️ | ❌ | ⚠️ | ⚠️ | ❔ | ❔ | ❔ |
| [Alien Swarm](https://store.steampowered.com/app/630) | `alienswarm` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Black Mesa](https://store.steampowered.com/app/362890) | `bms` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Half-Life 2: Deathmatch](https://store.steampowered.com/app/320) | `hl2dm` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Half-Life 2: Episode One](https://store.steampowered.com/app/380) | `ep1` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Half-Life 2: Episode Two](https://store.steampowered.com/app/420) | `ep2` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Half-Life 2: Lost Coast](https://store.steampowered.com/app/340) | `lostcoast` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Half-Life Deathmatch: Source](https://store.steampowered.com/app/360) | `hldms` | ⚠️ | ❌ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Portal 2](https://store.steampowered.com/app/620) | `portal2` | ⚠️ | ⚠️ | ❔ | ⚠️ | ❔ | ❔ | ❔ |
| [Dota 2 (Source 1)](https://store.steampowered.com/app/570) | `dota` | ⚠️ | ❌ | ❔ | ❔ | ❔ | ❔ | ❔ |
| [Half-Life: Source](https://store.steampowered.com/app/280) | `hls` | ❔ | ❌ | ❔ | ❔ | ❔ | ❔ | ❔ |

### GoldSrc

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Half-Life](https://store.steampowered.com/app/70) | `hl1` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Counter-Strike: Condition&nbsp;Zero](https://store.steampowered.com/app/80) | `czero` | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Counter-Strike](https://store.steampowered.com/app/10) | `cstrike` | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Day of Defeat](https://store.steampowered.com/app/30) | `dod` | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Deathmatch Classic](https://store.steampowered.com/app/40) | `dmc` | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ |
| [Cry of Fear](https://store.steampowered.com/app/223710) | `cof` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Half-Life: Blue&nbsp;Shift](https://store.steampowered.com/app/130) | `bshift` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Half-Life: Opposing&nbsp;Force](https://store.steampowered.com/app/50) | `opfor` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Ricochet](https://store.steampowered.com/app/60) | `ricochet` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Sven Co-op](https://store.steampowered.com/app/225840) | `svencoop` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Team Fortress Classic](https://store.steampowered.com/app/20) | `tfc` | ✅ | ❌ | ❌ | ✅ | ✅ | ✅ | ✅ |
| [Counter-Strike Nexon](https://store.steampowered.com/app/273110) | `csnz` | ❌ | ⚠️ | ❌ | ⚠️ | ⚠️ | ⚠️ | ⚠️ |

### Phoenix

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Overgrowth](https://store.steampowered.com/app/25000) | `overgrowth` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

### Spark

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Natural Selection 2](https://store.steampowered.com/app/4920) | `ns2` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

### id Tech 1 (Doom engine)

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [DOOM + DOOM II](https://store.steampowered.com/app/2280) | `doom` | ✅ | ✅ | ✅ | ➖ | ✅ | ✅ | ✅ |

### Serious Engine 3

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Serious Sam HD: The First Encounter](https://store.steampowered.com/app/41000) | `ss_hd_tfe` | ✅ | ❌ | ❌ | ✅ | ❌ | ✅ | ✅ |
| [Serious Sam HD: The Second Encounter](https://store.steampowered.com/app/41010) | `ss_hd_tse` | ✅ | ❌ | ❌ | ✅ | ❌ | ✅ | ✅ |

### id Tech 2 (Quake engine)

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Quake](https://store.steampowered.com/app/2310) | `quake` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

### id Tech 3

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Quake III Arena](https://store.steampowered.com/app/2200) | `quake3` | ✅ | ❌ | ❌ | ⚠️ | ❌ | ✅ | ✅ |
| [Return to Castle Wolfenstein](https://store.steampowered.com/app/9010) | `rtcw` | ✅ | ❌ | ❌ | ⚠️ | ❌ | ✅ | ✅ |
| [Wolfenstein: Enemy&nbsp;Territory](https://store.steampowered.com/app/1873030) | `wolfet` | ✅ | ⚠️ | ❌ | ✅ | ⚠️ | ✅ | ✅ |

### Unreal Engine 2

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [POSTAL 2 (+ Paradise Lost and Share the Pain)](https://store.steampowered.com/app/223470) | `postal2` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |

### Unity

| Game | Ident | Maps | NPCs | Weapons | Models | Anims | Sounds | Materials |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| [Phasmophobia](https://store.steampowered.com/app/739630) | `phasmophobia` | ⚠️ | ❌ | ➖ | ⚠️ | ❌ | ⚠️ | ⚠️ |

The Phasmophobia mount loads the base locations, props, terrain, lights, and supported doors and switches from the local Steam installation. Authored movable props keep their map placements and are available in each map's `movable` folder in the spawn menu. Supported water planes use s&box water bodies at their authored elevations. Open water uses the source scene’s draw distance. Switches drive fixture emissive materials and use the source on and off lever poses where available. TV remotes and diner call bells stay in place and respond to use. Supported ceiling fans spin with the room switch. TVs show simulated static, and powered fixtures play their assigned idle loops. The mount uses the original ambient loops, localized sound effects, and door, tent, and switch clips from the installed game. Distant fog follows the scene profile. Local volumetric fog uses the authored volume bounds and cutouts, with scattering from supported fixtures. Nell’s Diner’s neon sign uses its original emission mask and switch sounds. Toilets and urinals with supported controls play their original flush sounds. Supported ambient particle systems use s&box emitters with the original sprites and models. The mount imports conventional baked color lightmaps and blends ground textures using Unity's terrain control maps and mesh vertex paint. Supported night scenes use the installed game’s moon, starfield and cloud textures, moon direction and ambient sky color. Cloud motion, moonlight intensity and indirect lighting are approximations. Adaptive Probe Volumes and seasonal scene overlays still need support. Start with `mount://phasmophobia/maps/tanglewood_street_house.scene`.

## Development
You will need a copy of s&box to develop mounts. You can get it on [Steam](https://store.steampowered.com/app/590830/sbox/) and switch to the [staging branch](https://sbox.game/dev/doc/getting-started/staging-branch), or  [build it from source](https://github.com/Facepunch/sbox-public).

The mounts in this repo are grouped by engine into projects. Open an `.sbproj` in the s&box editor to start working.

#### Testing in the client
To test changes in the game client, run `BuildMounts.bat` to build and package the contents of this repo.

The output will be copied to `game/mounts/` in your s&box installation directory, and the mounts will be available in your client. This is useful for testing the real user experience, like the mounting flow, or map selection.

## Contributing
Anyone can contribute. Pull requests adding support for new engines and games, improving import accuracy, or fixing bugs are welcome!

Please follow the s&box contribution and style [guidelines](https://github.com/Facepunch/sbox-public/blob/master/CONTRIBUTING.md), and review your own changes before opening a PR.

For help or to show off what you're working on, join the discussion on the s&box [discord](https://discord.gg/sbox) or on the [forums](https://sbox.game/f).
