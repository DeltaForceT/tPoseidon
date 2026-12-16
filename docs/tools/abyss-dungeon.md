# Abyss Dungeon

The shipwreck dungeon under the Abyss is a server option and is off by default. It was never released for the 2014 client, so it is rebuilt from the files of a newer client and needs a few files that a 2014 client doesn't have. tPoseidon doesn't include them.

## Where the files come from

Take them from a newer Korean client that contains the dungeon. The files must be unencrypted: `libconfig_ext.dat` starts with the bytes `DAT` and the server can't read an encrypted copy. Clients whose `libconfig` files are encrypted usually encrypt this file too, so pick one whose files are readable.

## Switch it on

1. Find tPoseidon's own copy of the game data: `server-data\client-data` inside the tPoseidon install folder. The game servers read the `libconfig` from this folder, not from the client folder.
2. Put `libconfig_ext.dat` in that `server-data\client-data` folder, next to the `libconfig` file already there.
3. Put the newer `map_dg21*.md3` files in the `data\map` folder of the client that tPoseidon is set to. A floor whose map file is missing is left out.
4. Tick **Abyss Dungeon** in the panel's server options (`Features.AbyssDungeon` in `server_rates.json`).
5. Restart the game servers.

The server log shows whether it worked:

- `Abyss Dungeon: on, reading libconfig_ext.dat` and a line with the number of tables and rows added: it is on.
- `Abyss Dungeon: on, but libconfig_ext.dat is not beside the libconfig`: the file is not in `server-data\client-data`.

Without the option or without `libconfig_ext.dat` nothing changes.

When the client's `libconfig` changes (another client folder, a game data restore, another client language), tPoseidon refreshes `server-data\client-data` but keeps `libconfig_ext.dat`: it only replaces the files it copied itself. If `libconfig_ext.dat` is also in the client's `data` folder next to the `libconfig`, tPoseidon copies it along by itself; a file you placed in `server-data\client-data` is never overwritten. Restart the game servers after a change.

## What is in it

- Floors 450 to 452, 463 to 465 and 467 to 473, with their drops.
- Monsters 3345 to 3348, the dungeon items, the NPC dialogues, a shop, quests 4856 to 4866 and monster quest 30007.
- The way in is the portal on the fourth Abyss field (map 434). The exit of floor 450 leads back there.

Left out: floors 466 and 474, the trials, Khaldra and her quests, the training dummies, the broom shortcut and the Platonia potions.

## What every player needs

Files no 2014 client has:

- `data/map/sign/sign_dg21.nri`
- `data/monster/mon1401.nri`, `mon1402.nri`, `mon1404.nri`, `mon1405.nri`
- `data/npc/npc445.nri`, `npc445_illu.nri`
- `data/item/itm_cm_qabyss.nri`, `itm_cm_qabyss_illu.nri`

Files the 2014 client has, but in an older version:

- `data/map/map_dg21a.md3` to `map_dg21n.md3`, except `dg21g1` and `dg21g12`
- `data/map/map_fd21d.md3` (adds the entrance)
- `data/item/itm003.nri` and `data/item/itm_ear_068.nri` (two item icons)

The client's libconfig must carry the same rows the server adds. tPoseidon has no tool yet that adds them to a 2014 client, and playing the dungeon from a 2014 client is still being checked. The Abyss fields themselves (maps 429 to 434 and 526) are part of the 2014 game and work without any of this.
