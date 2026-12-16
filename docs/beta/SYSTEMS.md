# tPoseidon 1.0: system status

Last updated: 2026-12-13 (1.0.0)

This page tells you what works, what still needs play testing and what is missing. The target is the KR 2014 "Original" variant: tPoseidon should behave like the original server, not invent new rules. "The KR Server" below means the original server.

Every system has one status:

- **Works**: I have seen it work in live play with a real client.
- **Built**: finished and passing the project's tests, but little or no live play yet. These are the ones I most want you to try. Expect rough edges.
- **Missing or partial**: something is not there, or not complete. The entry says what exactly. No need to report these as bugs.

**Reconstructed** marks a feature the KR Server has no code for, or whose code is incomplete for the 2014 client. I rebuilt it from the client's own data and texts, so it may differ from the original.

The Abyss Dungeon and Jump Up are server options and are off by default.

How to report a problem: see [how-to-report-a-bug.md](how-to-report-a-bug.md).

---

## Characters and accounts

| System | Status | What to know |
|---|---|---|
| Login, server select, character list, create, delete, select | Works | |
| Entering the world from character select | Works | |
| Stat points after a level-up, HP and TM EXP kept across relogs | Built | Spend points, relog, check they stuck. |
| Second password (the padlock) | Built | Create, change, lock and unlock it at character select and in game. Deleting a character asks for it while it is on. Try it with a fresh account. |
| Login refusals, penalties, chat, trade and move blocks | Built | A wrong password, a blocked or penalized account and a second login of the same account get the original answers. |
| Character slots and slot coupons | Built | **Reconstructed**: the 2014 client asks for a slot coupon count and the data has no coupon items, so it is always 0. |
| Time capsule (putting a character to sleep) | Built | **Reconstructed**. The host fills the coupon table. A sleeping character is hidden from every list. |
| Making an account from the client's "new id" window | Built | **Reconstructed**. Off unless the host switches open registration on. |
| Account membership (20 percent speed and the PC-room rates) | Built | Only for accounts the host marks as members. |

## World and movement

| System | Status | What to know |
|---|---|---|
| Walking, running, click to move | Works | |
| Portals and map changes | Works | |
| Zone changes between game servers, with buffs kept | Works | Confirmed in play, including buffs that do not change a stat. |
| Other players, NPCs and monsters appearing around you, map chat | Works | |
| Sitting and lying down, time-of-day colours, crowded maps | Built | |
| Teleport NPCs, memory port, portable and emergency ports, broomstick, friend finder | Built | |
| World map window | Built | |
| Copies of one map (player or party instances) | Built | Pets, drops and monster fights stay in their own copy. |
| Fiesta (tickets, notices, banquet hall portals) | Built | |
| Boss spawn tables and boss areas | Built | **Reconstructed** spawn timing. Boss areas warn and move players like the KR Server. |
| Timer monsters (monsters that appear on a schedule) | Built | The stock data has no rows, so nothing appears until a content pack adds some. |
| Line of fire for guns | Built | Needs a world snapshot built by this version. |
| Shadow World (monsters and NPCs only Third Eye sees) | Built | |
| Shadow Sanctuary statue event | Built | Played only in tests. Setup adds the missing rows to the client's libconfig and keeps a copy of the original. |
| Abyss region (maps 429 to 434 and 526) | Built | Part of the 2014 data. |
| Abyss Dungeon (the shipwreck floors) | Built | **Reconstructed** server option, off by default ([guide](../tools/abyss-dungeon.md)). It needs a `libconfig_ext.dat` next to the libconfig and the newer client's dungeon files. Trials, Khaldra and the lobby maps are left out. |

## Combat and skills

| System | Status | What to know |
|---|---|---|
| Melee attacks, damage, monster death, EXP, level-up | Works | |
| Dying and restarting in town | Works | |
| Throw skills | Works | |
| Weapon property skills | Works | |
| Stat buffs, scroll buffs and passives | Built | Every job's buffs were checked rule by rule against the KR Server. |
| Elemental shields, counters, guards and barriers | Built | |
| Stuns, binds, fear, slows, silence and other debuffs, with resists | Built | |
| Ground, field, mine and area skills | Built | Casting a field again replaces the old one. |
| Movement, charge, stealth and transform skills | Built | |
| Summons, objects and chain hits | Built | |
| Guns, bullets and thrown items | Built | |
| Polar Bear skills (hammer gauge, Crazy mode, Quake Hammer) | Built | Some details are my reading of the client data: the speed of Double Crazy, the free start of Crazy mode, the paralysis of Quake Hammer. |
| Skill level-up, skill cards, skill reset item | Built | |
| Skills against other players | Built | Debuffs, direct attacks and area skills hit players in PK zones. |
| Critical hit effect, sound and screen shake | Built | |
| Elemental blessing counter hits | Built | **Reconstructed** from the KR Server's blessing code. |
| GM skill set (four GM buffs) | Built | An addition of mine, not original behaviour. |

## Monsters and bosses

| System | Status | What to know |
|---|---|---|
| Monsters chasing, fighting back and using skills | Built | Routes around trees and rocks, a limit on how many attack one player. |
| Monster Guard, Dark Barrier, counters, Vampiric | Built | Every way of hitting a monster goes through them. |
| Boss HP bars, resist growth, summoned minions | Built | **Reconstructed** from the original's boss code. |
| Boss kill items and the notice for the top ten damage dealers | Built | **Reconstructed**. |
| Doppelganger | Built | **Reconstructed**. |
| Party boss rooms | Built | A party keeps together across the zone change and the room closes by itself after the last boss. |
| Monsters that flee, speak or wander and keep their place when you leave | Built | |
| Harcon Defence monster types 14 to 18 and turrets | Built | **Reconstructed**: the KR Server cannot create them. |
| Leviathan quest NPC skill | Missing or partial | It shows the effect only. No program I have says how the buffed player may hurt those monsters, so anyone can. |

## Items

| System | Status | What to know |
|---|---|---|
| Gift boxes, maturing compound, picking up drops | Works | |
| Equipping and unequipping | Works | |
| Absolute unique items | Works | |
| Unique items, boss seals, duty expiry notices | Built | |
| Potions, stat scrolls, Galder coupons, throwing items on the ground | Built | |
| Special use items: hair dye, gender change, skill reset, point back, storage permit, rename, megaphone | Built | The megaphone queues shouts as the KR Server does. Rename uses the host's forbidden name list, which starts empty. |
| Key boxes, gift boxes of the newer kind, EXP and TM potions | Built | |
| Imprints | Built | **Reconstructed** from the 2014 client data. |
| Timed items, time recharge, cash item box | Built | |
| Level-up gift boxes by mail | Built | |
| Monster money and item drops, legend monster drops, event drops | Built | |
| Account bank and character storage | Built | |
| Recycling coupons, recycling of equipment and My Camp items | Built | |
| Soul seed window | Works | |
| Soul seed growth, aura, awakening, charge, craft, reinforce | Built | The aura now stays counted in max HP after a zone change. Checked in tests, not yet in play. |
| Secret map and card identification rewards | Built | |

## Equipment

| System | Status | What to know |
|---|---|---|
| Refine window | Works | Opens and runs. Every outcome still needs play. |
| Equipment decomposing window | Works | |
| Melting window (Tower of Chaos) | Works | |
| Soul anvil windows (soul weapon craft and reinforce) | Works | Some soul weapon rules are **reconstructed**. |
| Ghost exchange | Works | |
| Repair, Neo equipment, growth stones, mix reset | Built | |
| Equipment reform, composing, slot extend, tempering, chaos fusion | Built | Bring spare gear. |
| Set bonuses, item properties, element and resist slots | Built | |
| Speed charms | Built | |
| Look change and disguise kits | Built | |
| Inspecting another player | Built | Shows what that player shares in the options window. |
| Remove all equipment button | Built | |

## Pets and guardians

| System | Status | What to know |
|---|---|---|
| Pets: follow, emote, recovery, speech | Built | |
| Pet training, reinforce, reinforce reset, evolve, merge, composing | Built | |
| Pet collection | Built | **Reconstructed**. A 3-star pet eats food and collects items from the map. |
| Guardians: appear, follow, rename, cards, lock-on, casting, experience | Built | The Guardian Secret Resonance points are included. |
| Harcon Guardian Battle window | Works | |

## Quests and NPCs

| System | Status | What to know |
|---|---|---|
| Talking to NPCs | Works | |
| Quests: take, progress, turn in | Works | |
| NPC shops, buy and sell | Works | |
| Teleport NPCs, limited teleports, zone entrance NPCs | Built | |
| Quest rewards with a choice of amount, random reward tables, skill rewards | Built | **Reconstructed** from the original's completion code. |
| Quest log of up to 30 general quests | Built | **Reconstructed** from veteran reports. The KR Server of 2012 stopped at 6. |
| Skill shop, skill masters, job change and job quests | Built | Each player gets a trial gate of their own. |
| Honor titles | Built | |
| Antares missions | Built | **Reconstructed**. One run per party. |
| Tutorial course | Built | **Reconstructed** from the 2014 data. |
| Territory missions, monster quest ranking | Built | |
| Event NPCs with day and night talk | Built | |

## Guilds

| System | Status | What to know |
|---|---|---|
| Create, apply, answer, members, leave, force out, dissolve, rename, change master | Built | The guild windows show points, members and history. |
| Guild notices, guild chat, member login notices | Built | |
| Guild SMS and member detail | Built | **Reconstructed**: the 2012 server has no code for them. |
| Guild depot | Built | **Reconstructed**. |
| Guild shop and guild emblem | Built | **Reconstructed**. Guild coins per win is a host setting of my own (default 100). |
| Guild game: rooms, Team Match, Monster Match, watching | Built | The 2014 room window is **reconstructed**. |
| Guild league window and ladder | Built | **Reconstructed** ladder settlement. |
| Weekly guild rank bonus EXP | Built | |

## Party

| System | Status | What to know |
|---|---|---|
| Create, invite, leave, type bonus, EXP share | Built | |
| Party quests and the party quest record | Built | |
| Party recruit board, member bars, member follow | Built | |
| Party after a crash or relog | Built | An offline member is kept for 10 minutes. |
| Parties and friends across game servers | Built | |

## Couple and angels

| System | Status | What to know |
|---|---|---|
| Couple making, wedding, divorce, couple memos | Built | |
| Angel system: call, accept, warp, graduation at level 31 | Built | |

## PvP

| System | Status | What to know |
|---|---|---|
| PK zones, skirmish, peace toggle, PK score and kills | Built | Try with two characters. |
| 1-on-1 duel with its ladder and winner reward | Built | **Reconstructed** reward frames. |

## Mail, friends and chat

| System | Status | What to know |
|---|---|---|
| Chat lobby, whispers | Built | |
| Instant chat rooms and channel chat rooms | Built | |
| Mail box and gifts | Built | |
| Friend list | Built | |
| Megaphone and microphone | Built | |
| Reporting a player to the GMs | Built | |

## Shops and My Shop

| System | Status | What to know |
|---|---|---|
| NPC shops | Works | |
| Player shops, shop signs, search and buy | Built | |
| My Shop: opening it and listing goods | Works | Goods come from the My Shop section of the game data editor. |
| My Shop: buying a goods row | Works | The item lands in the cash box and from there in the bag. |
| Price board and the find-shop helper | Built | |
| Purchase events, coupons, Drill Egg gacha | Missing or partial | Not included. The web shop catalogue starts empty. |

## My Camp

| System | Status | What to know |
|---|---|---|
| Opening and leaving the camp, camp items, camp warehouse | Built | |
| Camp shop and the camp purchase window | Built | |
| Camp item expiry notices | Built | |
| Camp starter set | Built | **Reconstructed**. |

## Card battle

| System | Status | What to know |
|---|---|---|
| Card battle rank window | Works | |
| Invite, rules, deck, drops, winner copy, extra cards | Built | |
| Card battle EXP, special sets and snatched cards | Built | |
| Card identification game | Built | |
| Fortune system (card house, awards, daily value) | Built | |

## Events and dungeons

| System | Status | What to know |
|---|---|---|
| Drilling and surprise spots, treasure maps | Built | |
| Harcon Defence | Built | **Reconstructed**: lobby, rooms, maps and the coin shop. |
| Memory puzzle map | Built | Statues cannot be hit by skills, only by normal strikes. **Reconstructed**. |
| Slide puzzle map | Built | **Reconstructed**. |
| Jump Up at GM Adler | Built | **Reconstructed** server option, off by default. One jump per account. |
| Seasonal events (Halloween, Christmas, New Year, Valentine's Day, your own) | Built | **Reconstructed** from the client's data. Off until you start one. |
| OX quiz, event emotes, anniversary events | Built | |
| Party zones (entrance limits and closing) | Built | |

## GM and hosting tools

| System | Status | What to know |
|---|---|---|
| Windows installer | Built | Installs, updates and removes tPoseidon and leads into the first setup. |
| Control panel, with updating from signed releases | Built | Updates download only the files that changed. |
| Panel and tools in English, Korean, Chinese, Japanese and Portuguese | Built | Machine translated. If a text is wrong, tell me and I will fix it. |
| Client folder scan, launcher, Play with game window choice | Built | |
| Shops and My Shop sections of the game data editor for NPC shops and My Shop goods | Built | |
| Server rates (EXP, TM, Galder, item drops) | Built | Settings, Rules. Also in `data/server_rates.json`, section `Global`. `1` is the original. |
| Drops editor (monsters and drilling) | Built | |
| Fashion: recoloured and drawn clothes | Built | Proven in the real client. Body clothes can only be recoloured. |
| Content packs (add items, monsters, NPCs, maps and quests as data) | Built | The panel's Content page checks a pack before it goes live. |
| Map, NPC and quest editor | Built | New maps and painted tiles have had little testing in a real client. |
| GM tools: command line, panel window and `@` chat commands | Built | Teleport, kick, blocks, items, spawns, EXP and ability events, quizzes and more. |
| Windows and Linux x64 releases | Built | The panel is less tested on Linux. |
| macOS package | Missing or partial | There is none. I cannot test it. |

## Value limits

The server stores damage, HP, MP, EXP and Galder as 64-bit numbers, but the client cannot read above 2,147,483,647, so the server sends that and keeps the real value. Stat points and item stacks stop at 65,535, and the client's level tables stop at level 400. Optional limits are in the `Caps` section of `data/server_rates.json`. `0` means no limit, except for carried Galder (2,100,000,000) and the bank (99,999,999), where it means the original limit.

---

See [how-to-report-a-bug.md](how-to-report-a-bug.md) and the [forum template](forum-bug-report-template.md).
