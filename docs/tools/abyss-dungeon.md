# Abyss Dungeon

The shipwreck dungeon under the Abyss is a server option and is off by default. It was never released for the 2014 client, so it is rebuilt from the files of a newer client and needs a few files that a 2014 client doesn't have. tPoseidon doesn't include them.

## Switch it on

1. Put `libconfig_ext.dat` next to the game's `libconfig` on the server.
2. Put the newer dungeon map files in the server's client map folder. A map whose file is missing is left out.
3. Tick **Abyss Dungeon** in the panel's server options (`Features.AbyssDungeon` in `server_rates.json`).
4. Restart the game servers.

Without the option or without `libconfig_ext.dat` nothing changes.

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

The client's libconfig must carry the same rows the server adds. The Abyss fields themselves (maps 429 to 434 and 526) are part of the 2014 game and work without any of this.
