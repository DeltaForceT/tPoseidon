# The control panel

The panel has one main window that runs the server. **GM**, **Launcher**, **Security**, **Settings** and **Help** open a window with a list of pages on the left. **Tools** is a menu: every tool in it opens in its own window, so several can be open at once.

## Main window

- **Start all, Stop all, Restart all**, and one row per service with its own start, stop, restart and log button.
- **Play** starts the game client. The arrow beside it holds the account Play signs in with, the client language (it opens Tools > Translation studio) and the game window (800 x 600, 1024 x 768, full screen).
- **GM, Launcher, Security, Settings, Help** open the group windows below, and **Tools** opens its menu.
- The strip under the list shows the recent activity with **Logs** (Ctrl+L), **Back up** and **Data folder**.
- The status bar shows how many servers run, the **GM link** (click it to connect a GM or disconnect), CPU and memory.

## Groups

| Window | Pages |
|---|---|
| GM | Players, Blocks and penalties, Guilds, Spawns, Events (EXP events, ability events, OX quiz, Jump Up), Announcements, Map tools, My GM |
| Tools (a menu, each in its own window) | Map editor, Game data editor (with Shops and My Shop), Translation studio (client language and wording), Fashion, Drops, Events, Content packs |
| Launcher | Build a launcher, Share server file, News, Banner, Maintenance, Client files, Publish, History |
| Security | Connection guard, Player accounts, GM accounts |
| Settings | Rules, Network, Game client, tPoseidon updates, Panel and language, Maintenance |
| Help | What's new, Changelog history, GM commands, About |

"Launcher" is everything for your players' downloads and updates. "Updates" means only tPoseidon updating itself ("tPoseidon updates").

## The GM window

Each page on the left has tabs, one per function, so nothing is below the fold.

- **Find a function** above the pages searches every tab and button. Type `teach`, `kick` or `invisible` and press Enter to go there.
- **Players** and **Blocks and penalties** share one player bar at the top. Type part of a character or account name, press **Find** and choose the player; every tab then works on that player. Typing another name clears the account and the character id, so a penalty cannot land on the player you chose before.

- **Levels** can also be set from the command line and in chat: `tposeidon gm set-tm-level` and `@tmlevel` set the TM level.

- **Give a guardian** (Players page) opens a window where you pick the guardian, its grade, skill points, skills and rune stones for the player. It also works from the command line and in chat: `tposeidon gm give-guardian` and `@giveguardian`. A guardian takes the first free guardian slot, and a player who is in the game sees it at once.

- **Remove a guardian** is in the same window: name the character and the slot (counted from 1, in the order of the guardian window) and confirm. The guardian goes with its skills and rune stones; the next guardian takes its place if it was the one out, and the character is back to before the awakening if it was the last. From the command line and in chat: `tposeidon gm remove-guardian` and `@removeguardian`.

## Guided tours

The bigger tools ask the first time you open them whether you want to be shown around. The tour points at each part and waits for you. The **?** button of the window starts it again.

## Language

The globe button at the end of the top bar changes the language of the panel: English, Japanese, Korean, Brazilian Portuguese, Simplified Chinese, or the language of your system. The same choice is on **Settings**, **Panel and language**.

## The GM link

GM, Security, GM commands and the update countdown notice share one GM link. Connect once from the status bar of the main window or from the line at the bottom of any page that needs it. The windows show **Last result** next to it and a results list under the page.

## Settings

Everything that only first-time setup could change is here:

- **Rules**: the EXP, TM, Galder and item drop rates (players get a change right away), guild coins per win, character slots per account, item shop cash, the bank limit, and whether guild members can hurt each other in PvP (off by default).
- **Network**: the database connection (host, port, name, login, password; **Test connection** runs when you save), the ports of every server, and who will play with the public address. Stop the servers before saving a change here.
- **Game client**: the client folder with the scan, the Play account and the game window.
- **tPoseidon updates**: how and when to update, the channel, the countdown minutes, and whether the countdown notice is sent as the GM connected in the status bar.
- **Panel and language**: the language of the panel, the bubble, reduced animations, the notes after an update, and the startup intro.
- **Maintenance**: back up now, open the data folder, put the original game data back into your client, run the first-time setup again.

Each page saves with its **Save** button, validates what you typed first and keeps the old file when something is wrong.

## Look

The panel is drawn in the game's own style: a light warm body, a periwinkle frame with a title strip, cream buttons, a pink selected page and an orange main button. Everything is drawn by the panel itself; no game file is copied or shipped. Frames keep the operating system's resize and edge snapping. Text is crisp at 100 percent display scaling and smooth above it.

## Startup intro

The tP icon turns upside down, spins up like a drill and bores out of sight. Then it breaks through the ceiling of the panel, drops inside and hops to its place. A click or key press skips it; with reduced animations on, a simple fade is shown instead.

## Content packs

Tools > Content packs lists the content packs of the server, checks them, and lets you make and edit a pack without writing JSON: a wizard for the id and the id ranges (with the free-id finder), tables, a row editor with column help, a live check, Apply to test server, Publish, Switch off and a guarded Remove. See `docs/tools/content-packs.md`.

## Translation studio

Tools > Translation studio has a section list on the left. **Client language** is the first section: pick English, Brazilian Portuguese, Japanese or Simplified Chinese (or Korean), press **Apply** to translate your client, or **Restore original**; it shows how much is translated and warns when the client is not an unmodified KR 2014 client. The other sections are **Windows** (the client's windows drawn with your text), **Lines** (search and edit every line) and **Test and share** (write your wording into the client, export or import your lines). The arrow beside **Play** opens it at **Client language**.

## Fashion

Tools > Fashion is a dressing room: put the game's clothes on a character, recolour them or draw your own, save them as new items and choose where players get them. See `docs/tools/fashion.md`.

## Drops

The old Tools > Drops page is gone. What it did now lives where the thing it changes lives, and everything you saved with the old page is still there (same file, `zone_drops.json`).

- Tools > Game data editor > Monsters has a card **What it drops on your server** for the monster you picked, also for a monster you cloned. The list shows every item with its chance for one kill, as it follows the drop number you set in Rewards, before you even save. Search for an item, set the chance and the count, and press **Add**. A drop can have a first and a last date, and it can count on every map or on one map you choose. **Change** or **Turn off** an original drop; **Put the original back** undoes it. In the Items section, the where-used list of an item opens the monster that drops it, right on this card.
- Tools > Map editor has a **Drops** button. It opens the drops of the map you have open: what drilling finds there, and the drops that reach every monster on that map. It follows the map you open next.
- These changes are saved at once in the drop file of your server and the running servers use them right away. They are not part of the Save of the Game data editor.
- Drops that belong only to an event are still edited in Tools > Events.

## Events

Tools > Events starts and stops Halloween, Christmas, New Year and Valentine's Day, or an event of your own. A ready-made event comes with its characters, quests, monsters, drops and dates, and you can change all of it. Start it by hand, or let it follow the calendar every year. Megalopolis can wear its Halloween or Christmas decorations while the event runs; your players get the decorated map through the launcher, so keep the panel open when the event starts by date, and Play shows it in your own client.

## Map editor: apply and publish

Tools > Map editor draws the full layered map art and lets you move NPCs, add spawns and portals, and paint blocked cells.

- **Save** writes the edits as a content pack in `server-data/content` and checks it. The client files are never changed.
- **Apply to test server** saves the pack if needed and asks the running game server to reload it. NPCs, monster spawns, portals, points and blocked cells change in the world without a restart. The new world is built in the background while the game keeps running; only the swap runs on the game loop. NPCs, shop and skill shop sellers that moved or changed are removed and placed again, the others stay, so players on the map see the change at once and later logins see the same places. The game client places NPC and shop figures from the position the server sends, so they move without any client file change; the minimap shop marker reads the client's own map file and keeps its old place until that file is patched. A point removal in a pack names the point type as well (`{"id": 1, "type": 5}`); a bare id removes the points of every type with that id, and the reload warns when that is more than one. A pack the server refuses leaves the world as it was and the status bar shows why.
- **Publish** puts the pack rows and the client recipes into the launcher channel, the same as the Launcher > Publish page.

The same reload is available outside the panel:

- `tposeidon content reload [--wait <seconds>]` asks the running server and prints its answer.
- A game master can type `@content reload` in chat.
- Both work through a request file (`content-reload.request`) in the server data folder and an answer file (`content-reload-result.json`), the same idea as `tposeidon scripts reload`.

Items, monsters, quests and new maps are read only at start; the reload message names the pack tables that need a restart.

A new portal shows a gate in the client when the launcher applies the pack's recipes: the gate picture is copied from another map's sprite bank into the player's own copy of this map's bank. No game file is ever shipped.

## Map editor: NPC dialogue

Click an NPC on the map. The right side shows its picture, name, type and a preview of the dialogue as the game client shows it (lines of a page joined with a space, menu options in script order).

- Easy mode needs no typing beyond the speech. Tick what the NPC offers (shop, bank, storage and the other windows), add a reward or a quest, or drag blocks from the palette into the conversation. Blocks nest inside menu options and conditions and can be moved by dragging.
- Script mode shows the generated `.tscript`. Edit it freely. The real script compiler checks it as you type and lists errors with line and column. A script that uses something blocks cannot express opens in script mode only, with the line named.
- Save script writes `scripts/npc/mapedit/m<map>_n<type>_<x>_<y>.tscript` in the server data folder. Apply to test server saves unsaved scripts, asks the running game server to reload scripts and then applies the content changes. The original dialogue is never changed; Use original dialogue deletes the script.
- The shop block needs a seller NPC of that type placed on the same map.

## Map editor: new maps and art objects

New map. The Maps list has a **New map...** button. Pick a base map (an original map), then give the new map an ID, a name and a file name. The form checks what the client reads: the ID must be 1 to 803 (the client skips every other ID), the file name has at most 63 characters, counting any folder part of the base row, and ends in `.md3`. The form suggests the next free ID and a free file name.

The new map opens with the base map's art, blocked cells, regions and points, and none of its NPCs or spawns. Paint and erase blocked cells, add portals (from an existing map into the new map and back), NPCs and spawns as on any map. Save writes one pack: a `MapInfoEx` row (a copy of the base row with the new ID, name and file name, and no shops or bosses), a `tposeidon-new-map` recipe, a `tposeidon-md3-attribute-diff` recipe for the blocked cells, and the geometry. The pack holds no game files. The launcher builds the new map files on each player's PC from that player's own base map files; the server reads the base map's file under the new name (a file alias made when the pack is loaded) and applies the same blocked cells.

The game server loads a new map when it starts. Apply to test server cannot add a map; restart the game server after saving. The editor says so in the status bar.

Art objects. In the Library, the Objects tab lists the art objects of the map's sprite bank. Drag one onto the map, or click it and then click the map. It snaps to the grid and shows at once. Select it to move it by dragging or delete it with Delete; undo and redo work. Only objects you place can be moved or deleted. Save writes them as a `tposeidon-lyr-object-diff` recipe for the main art layer, together with any portal gates.

Tile painting. The Library has a Tiles tab with every tile of the map's own tile sets. Pick the layer to paint on (the tile layer by default), a tile set filter, and flip options, then click a tile. The Paint tiles tool paints that tile on the map: click or drag, and a drag paints a straight line of tiles. Pick tile copies the tile under the cursor into the brush. The painted area is drawn at once (the cached picture of that area is redrawn, nothing else), and undo and redo work. Painting a tile back to its original value leaves no change. Save writes one `tposeidon-lyr-tile-diff` recipe per painted layer: base layer file, layer index and name, the grid size and runs of cells with the old and the new value. The launcher checks every old value against the player's own file before it writes, and refuses the recipe if one differs. The recipe holds no game file and no tile picture.

Point recipe. Moving, adding or removing a point on a map also writes a `tposeidon-md3-point-diff` recipe, so the minimap markers on the player's PC follow the move. The launcher patches the player's own md3 point list.

## Map editor: quests and the flow chart

Quests are script quests: the game saves their state on the character and a kill counter per monster, so they work next to the original quests without touching them (an original quest can only be required, never started).

- Add quest on an NPC opens the quest editor. A quest has a title, an offer text with accept and decline buttons, requirements (minimum level, other script quests finished, original quests finished), and one or more steps. Each step has the text shown when it starts, the text while it is in progress, the text when it is turned in, monsters to defeat with counts and items to bring with counts. Monsters and items are picked from the game data by name or id. Rewards are gelder, EXP, TM EXP and items. If the bag cannot take every reward item, nothing is given and the quest stays open.
- Save writes `scripts/npc/mapedit/quests/<id>.quest.json` and the generated `<id>.tscript` (one function `quest_<id>()` and one `on kill` hook per monster). The NPC gets a menu option that runs the quest. An already saved quest can be attached to other NPCs from the NPC panel. If the generated script is edited by hand, the form locks and says so.
- The editor lists every problem before it saves: an empty text, an unknown item or monster, a count out of range, a requirement loop. The checks run the real script compiler too.
- Try it plays the quest with the real script machine: talk, accept, defeat monsters, hold items, talk again, see the pages, the quest state and the counters.
- Flow shows the NPC's dialogue as a chart (pages, choices, conditions, actions, services) with every quest expanded into its steps and reward. Red boxes need attention: an option that does nothing, an empty page, a quest that is missing. The Quest chart button shows every quest with the NPCs that offer it, the monsters and items it needs and gives, and flags quests nobody offers and requirement loops. Clicking a quest box opens its editor.
- Apply to test server saves the NPC scripts and asks the game server to reload scripts, so new and changed quests are live without a restart. Kill hooks and quest functions load with the other scripts.
