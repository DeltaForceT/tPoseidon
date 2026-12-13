# Content packs

A content pack adds your own items, monsters, NPCs, shops, quests, maps and map points to the server, without touching the game data files. One pack is one JSON file. The server reads every pack at start, checks it, and merges the rows on top of the game data in memory. The game files on disk are never changed. Players get the client rows through the launcher, built on their own PC from their own game data.

What a pack can do:

- **Add rows** to any table of the game data (an item, a monster, a quest, a map row) and add whole new tables (`Mon_*`, `NpcTalk_*`, `NpcMsg_*`, `Shop_*`, `ShopItem_*`, `QuestResult_*` and so on).
- **Place things on maps**: points (NPCs, sellers, spawn places), regions and blocked cells, and move or remove the original ones.
- **Change or remove original rows only for map placement**: `NpcTalk_*`, `Mon_*` and `PortalInfo` rows. Items, monsters and quests are never changed, only added.

A pack that has an error is refused as a whole; the server keeps running without it and writes every error line in its log.

## Make a pack in the panel

Tools > Content packs is the page for packs. You never have to write JSON by hand.

1. **New pack.** Type an id (1 to 40 lower-case letters, digits or hyphens; it becomes the file name and cannot change later), a name, an author and a description. The id field tells you at once when the id is wrong or already taken.
2. **Id ranges.** A row added to a table that the game data already has needs a range of ids that only your pack owns. Type the table (for example `ItemParamEx2`) and how many ids you need, press **Find free ids**, then **Add the range**. The finder skips every id the game data uses, every id another pack owns, and the limits the client has (maps 1 to 803, monsters 1 to 17,525). Items are offered from 100,000 to 399,999, which the game data leaves free. Monsters and their `CharacterInfo` rows share one id space, and the four item tables share another. A new table (one the game data does not have) needs no range.
3. **Tables.** Type the table name and press **Add the table**. A table the game data has gets only new rows. For a new table, name an existing table in "Copy the columns of"; the new table takes its columns and key. The note under the box tells you which of the two cases it is.
4. **Rows.** Select a table, press **Add a row**. The new row gets the next free id of your range. Select the row to edit its columns: each column shows its type, the key column is marked, and **Add the column** lists the columns the row does not set yet. A column you leave out takes its value from the template row, or 0 or empty text when there is no template. To start from an existing row, type `Table:key` (for example `ItemParam2:14000`) in the template box and press **Use as template**; the template's values show in grey in the empty boxes.
5. **Check.** The panel runs the same check the server runs at start after every change, and lists every error and warning with its table, key and column. "The server will accept this pack" means it will load.
6. **Save** (or **Create the pack** the first time). The file is written to `server-data/content/<id>.tpack.json`.

Raise the **Version** after every change you publish. A version lower than one you already published is refused.

## Install, reload and remove

- **Install.** A pack is any `*.tpack.json` file in `server-data/content`. Copy a file there by hand or save one from the panel. Load order is the pack id in alphabetical order, or the order of `content/order.json` (`{"order": ["pack-a", "pack-b"]}`). A later pack sees the rows of the earlier ones, so it cannot take their ids.
- **Start.** Restart the game server. The log says how many rows each pack added or why a pack was refused. Items, monsters, quests, drops and new maps are read only at start.
- **Reload without a restart.** Press **Apply to test server** on the Content page (it saves first), run `tposeidon content reload [--wait <seconds>]`, or type `@content reload` as a game master. NPCs, shop and skill shop sellers, monster spawns, portals, points and blocked cells change in the world at once. The answer names the pack tables that need a restart.
- **Switch off.** **Switch off** renames the file to `<id>.tpack.json.off`. The server ignores it; **Switch on** brings it back.
- **Remove.** **Remove** deletes the file. A pack's items cannot disappear while players still hold them: the panel asks the database and refuses to remove or switch off a pack, or to save a pack without an item, while any of its item ids is in a character's bag, equipment, storage or guild depot, in My Camp, in an account's cash box, in mail, in an unclaimed gift, worn as a couple ring or dress, or in a cash shop goods set. The refusal says how many items are where. Take the items away first, or keep the pack. If the database cannot be asked, the pack stays too.

## Give the rows to your players

**Publish** on the Content page (or Launcher > Publish) puts the client rows into the launcher update channel as one file, `content-client.tpack`, listed in the manifest in its own `packs` section. It holds only your pack's rows and the recipes, never a game file. The launcher merges them into the player's own game data after the normal update, keeps the originals and can undo the merge (Options > Restore game data). A player who has no pack, or whose merge failed, only gets a warning and can still play. The launcher refuses to merge while the game runs.

## The pack file

```
{
  "format": "tposeidon-content", "formatVersion": 1,
  "id": "market-town", "name": "Market Town", "version": 3,
  "author": "...", "description": "...",
  "claims": { "ItemParamEx2": [[500000, 500999]] },
  "tables": { ... },
  "rowLike": { "ItemParamEx2:500001": "ItemParam2:14000" },
  "geometry": { "23": { ... } },
  "files": [ { "path": "files/new-map-349.json", "size": 123, "sha256": "..." } ]
}
```

- UTF-8 JSON, no comments, at most 8 MB and 50,000 rows. A syntax or schema error is reported with its line and column.
- `claims`: per table, the ranges `[from, to]` the pack owns. Every key a pack adds to an existing table must lie in a claim, and a claim must not contain an original key or another pack's claim.
- `rowLike`: `"Table:key": "SourceTable:sourceKey"`. Columns the row leaves out are copied from the source row (the source can be an original row or a row of an earlier pack). Without a source a missing column is 0 or empty text.
- Row values are strings or numbers. Column names are checked against the table, so a typo is an error, not a silent blank.

### tables

```
"tables": {
  "ItemParamEx2":    { "rows": [ { "ID": 500001, "Name": "Market Blade", "Type": 1 } ] },
  "NpcTalk_Market":  { "like": "NpcTalk_Square", "rows": [ { "PosId": 1, "Type": 17000, "MsgTable": "NpcMsg_Market" } ] },
  "NpcTalk_Square":  { "override": [ { "PosId": 12, "Type": 1011 } ], "remove": [ 13 ] }
}
```

- `rows`: new rows. In a table the game data has, only new keys are allowed. In a new table, `like` names an existing table whose columns and key the new table copies; a new table name must not exist yet.
- `override`: rows whose key exists; only the columns you give change. `remove`: keys to delete. Both are allowed only in `NpcTalk_*`, `Mon_*` and `PortalInfo`, and only for rows no other pack already changed. They apply on the server and, through the rows file, on the player's PC, and the launcher's undo restores the originals.
- `Mon_*` rows are told apart by monster and area: the same `MonsterID` may have one row per `Region`, also when the map already has that monster in another area. `override` and `remove` still go by `MonsterID`.
- The table a map uses is named in its `MapInfoEx` row (`MonsterTable`, `NpcTable`, `ShopTable`, `SkillShopTable`, `ItemTable`, `BossMonsterTable`), so a new map points at your new tables.

### New items, monsters, NPCs, sellers and quests

- **Item**: a row in `ItemParamEx2` with the item id as `ID`, plus its icon name and name. The id can be above 65,535; 100,000 to 399,999 is free.
- **Monster**: rows with the same id in `MonsterParamEx2` (stats, drop table index) and `CharacterInfo` (sprite files), then a row in the map's `Mon_*` table (`MonsterID`, `Ratio`, `Avr`, `Max`, `Region`). Drops are rows in `MonItemDropInfo` (and `MonItemTable_DropInfo`). The region is a type 2 region on the map and the spawn places are type 6 points (see geometry).
- **NPC**: a row in the map's `NpcTalk_*` table: `PosId` (the point id on the map) and `Type` (a `CharacterInfo` id). `MsgTable` names an `NpcMsg_*` table with the lines the NPC says; the server sends them, the client never reads them. An NPC needs a point (type 4) with that `PosId` on the map: it is in the map file, or in the pack's `geometry`.
- **Seller** (a shop NPC): the NPC row above, plus a row in the map's `Shop_*` table (`NpcType` is the NPC's `Type`, `PosId` is the same point id, `ItemTable` names the goods table, and `PurchaseRate`, `SellingRate` and `Script` are optional), plus a `ShopItem_*` goods table (`ItemId`, `Name`, `PurchaseRate`, `SellingRate`, `OutOfStock`). A skill shop works the same way with `SkillShopTalk_*`. A seller stands on a point of type 5 (shop) or 10 (skill shop). Moved or added sellers appear for players on the map after **Apply to test server**.
- **Quest**: a row in `QuestInfo` (or its sibling quest tables) and a `QuestResult_<n>` table named by its `ResultTable`. Keep quest ids at or below 65,535; larger ones give a warning, because a legacy packet carries 16 bits.

### geometry

Geometry is the pack's changes to the map files, per map id. The server reads it where it normally reads the map's `.md3`.

```
"geometry": {
  "23": {
    "points":  [ { "id": 70, "type": 4, "param": 0, "x": 800, "y": 600 } ],
    "regions": [ { "id": 4, "type": 2, "param": 0, "x1": 100, "y1": 100, "x2": 400, "y2": 300 } ],
    "removePoints":  [ { "id": 13, "type": 4 } ],
    "removeRegions": [ 9 ]
  }
}
```

- `points`: new points. `id` and `type` together must be unique on the map. Types used by the server: 4 NPC, 5 shop, 10 skill shop, 6 monster spawn place.
- `regions`: new regions (type 2 is a spawn region); `x1,y1` must not be larger than `x2,y2`.
- `removePoints`: original points to remove. **Name the type**: `{ "id": 13, "type": 4 }`, because one id can exist in several point types on a map. A bare number (`13`) removes the points of every type with that id, and the reload warns when that is more than one point. `removeRegions` removes original regions by id.
- A pack-only map (no `.md3` file) works from its points and regions alone. Coordinates are 0 to 65,535.

### files and map recipes

`files` lists the pack's own files with size and SHA-256. They live in `server-data/content/<pack-id>/` (a path like `files/new-map-349.json` is that folder plus the path). A pack never carries a game file. JSON files in `files` that name a recipe format tell the launcher how to change the player's own map files:

| `format` | What it does | Fields |
|---|---|---|
| `tposeidon-new-map` | Builds a new map's files from a base map | `baseName`, `newName` (file stems), `extensions` (`.md3 .bac .lyr .til`, optional `.eff`), optional `hashes` per extension |
| `tposeidon-md3-attribute-diff` | Paints blocked or free cells in an `.md3` | `base` (`.md3` name), `cellsX`, `cellsY`, `runs` of `{x, y, count, from, to}` |
| `tposeidon-md3-point-diff` | Removes and adds points in an `.md3` (the minimap marks read them) | `base` (`.md3` name), `remove` and `add` lists of `{id, type, param, x, y}` |
| `tposeidon-lyr-object-diff` | Adds objects to a map layer | `base` (`.lyr` name), `layer`, `layerName`, `objects` of `{x, y, name}` |
| `tposeidon-bac-transplant` | Copies an animation (a portal gate) from another map's sprite bank | `base`, `donor` (`.bac` names), `animation` |

Every recipe has `"recipeVersion": "1"`; `baseSha256` (the hash of the original file) is optional, filled in at publish time, and a recipe whose base file is missing or different on the player's PC is refused with a message.

**A new map** has three parts: a `MapInfoEx` row with a free id (at most 803), the `FileName` `<newName>.md3` and the usual table names; a `rowLike` entry `"MapInfoEx:349": "MapInfoEx:33"` naming the base map's row; and a `tposeidon-new-map` recipe in `files`. The server reads the base map's file under the new name; the launcher builds the new files on each player's PC from that player's own copy of the base map. The map editor (Tools > Map editor) writes all of this for you, including the attribute, point and gate recipes.

## Check a pack from the command line

```
tposeidon content check <file|folder> [--libconfig <file>] [--maps <folder>] [--supplements off] [--json]
```

Exit code 0 means every pack is accepted, 1 means at least one is refused. Without options it uses the game data and the map folder of your set-up. A folder is checked in load order.

## Common errors

- "The key 500001 of ItemParamEx2 is outside the claimed ranges", "The table X has rows but the pack claims no key range for it" and "The claim ... overlaps a claim of pack ...": add or move a range with **Find free ids**.
- "Row 500001 of ItemParamEx2 already comes from ...": the id is used by the game data or by an earlier pack (the message names the owner).
- "... points to ... '...', which does not exist": a column names a table or id that neither the game data nor a pack has, for example a `MonsterTable` name.
- "The NPC position ... of ... has no point on map ...": an NPC `PosId` has no point on the map; add the point under `geometry`.
- "The pack version ... is lower than the published version ...": raise the version.
