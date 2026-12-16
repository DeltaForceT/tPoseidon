# The Shops and My Shop sections of the game data editor

This window is for server owners. It lets you change what every NPC shop and skill shop sells, on any map, without touching the game data files. It also edits the goods of the My Shop (the cash shop).

Open it from the panel's top bar: **Tools**, then **Game data editor**, then the section **Shops** or **My Shop** in the list on the left. It is also in the bubble (the **Tools** button) and needs the first-time setup to be done, because it reads the game data of your client.

**Shops** (NPC sellers and goods) and **My Shop** are two sections of the same editor and keep their own save buttons, files and database rows exactly as before; what you saved with the old Shops and My Shop pages shows up in the sections unchanged. In the **Items** section, the list of where an item is used shows the NPCs that sell it and the My Shop goods that contain it, each with a button that opens the right section on that seller or goods row.

## What it can do

- Show every map that has a shop or a skill shop. Type part of a map name, or its number, in the search box to find it.
- Show the sellers of the chosen map (shops and skill shops), with their goods table, purchase rate, selling rate and script.
- Show the goods of the chosen seller. You can add an item, remove an item, change its purchase rate or selling rate, and mark it out of stock. A rate of 0 means the seller's own rate. Press **Apply the goods edits** after you change rates or the out-of-stock boxes.
- Add an item by searching: type part of its name or its number under **Add an item**, pick it from the list, press **Add the item to the seller's goods**.
- Change the price rate of a map (**Set the rate**). It multiplies every price in the shops of that map. The game data has 1 on 60 maps and 0 on the rest; 0 counts as 1, like in the original server.
- Change a seller: its goods table, its rates, its script (**Apply the seller**).
- Remove a seller (**Remove the seller**), or put it back the way the game data has it (**Back to the libconfig row**). A single goods row has **Remove** and **Restore** too.
- Add a new seller, see below.
- List the sellers that have no map point, see below.

Rows you changed are marked "edited" or "new".

## Pictures and the shop window preview

The window shows the pictures of the game, read from your own client folder while the window runs. Nothing is copied or shipped: the panel opens the client's own picture files the same way the GM window does. If the client folder is not set, the picture slots stay empty, as in the GM window, and everything else works.

- **Item icons** are next to every goods row, in the results of the item search, and in the My Shop goods list. The icon is the icon file and frame of the item's row in the game data (the same columns the GM item pickers use).
- **The seller** shows its standing picture: the NPC type of the seller links to the character row that names the picture file.
- **The shop window preview** (section **The seller and its shop window**) draws the NPC shop window with the client's own pictures: the window frame and body, the six tabs (Use, Equip, Drill, Pet, Card, Others), the sort header (View, Name, Price, Own, Number), the list and the status strip with the weight and Galder fields. The window size comes from the client's `ShopUI.ucf`; the column widths, the list position and the tab strip height are the numbers the client's shop window code uses. One row per goods, with the price players pay: the item value times the price rate of the map times the goods' own purchase rate or, where that is 0, the seller's purchase rate, rounded as the game server does it. Goods marked out of stock are shown as "not sold" and are not sent to players. A skill shop has a window of its own; the preview lists its goods in the set order without prices.
- **The game shows the goods of an NPC shop sorted by price, cheapest first.** The client sorts the list by the Price column when the window opens, and goods with the same price keep the order the server sent them in. The preview shows exactly that, so the order you set decides only between goods with the same price.
- Without a client folder the preview is an empty placeholder. What the preview does not draw or decide, because the client's code does not give it in a form the panel could confirm: the Buy and Cancel buttons, the width of each tab, the split of the goods over the six tabs (the preview lists all goods under the first tab) and the height of a list row.

### Arranging the goods of a seller

Drag a row of the preview onto another row to change the set order; hold Ctrl while you drop to swap the two rows instead. You can also drop a row below the last row to put it last. Press **Save and apply** to keep the order. The order is stored per goods table in `shop_overrides.json` (`goodsOrder`), and the game server sends the goods to the client in that order. Because the game shows NPC goods sorted by price, the set order only decides the places of goods that cost the same; the preview does not move a row on screen when you drag it between different prices. **Back to the libconfig order** removes your order.

## My Shop window preview

The My Shop page has the section **The My Shop window**: the goods of the database laid out as cards in the My Shop window, with the group buttons (character goods and My Camp goods), the tabs and the sub-tabs. The tab names come from `data/libcmgds_cat.dat` of your client folder; without it the preview has one plain tab per group. Drag a card onto another card to put it there, hold Ctrl to swap the two, or drop a card on a tab or sub-tab button to move it into that tab. A My Camp goods can only go to My Camp tabs and a character goods to character tabs. Select a card to see it in the list below.

Press **Save the layout** to write the order and the tabs into `my_shop_layout.json` in the server data folder (the database has no column for them, so nothing is added to it). **Build the client file** saves the layout first and then writes it into the generated `data/libcmgds.dat`: the goods of your list take the places they already hold in the file in your order, and each goods gets its tab and sub-tab (`goods_category0` and `goods_category1`). The goods of the client's own file that are not in your list keep their places and tabs. **Back to the database order** removes the layout.

The preview draws the My Shop window of the client at its own size (800 by 600, shown whole and unscaled; it only shrinks if the window is narrower) with the client's own pictures: the background, the group, main tab and sub-tab buttons, the cards and the page buttons sit at the positions of the client's My Shop code, six cards per page in two columns and three rows. Without a client folder it is an empty placeholder. What the preview does not decide, because the client's code does not give it in a form the panel could confirm: the order of the goods inside a tab (it is the order of the file), which main tab picture belongs to which category, what the three lines beside the icon of a card hold, how the client scales the item picture inside the card (the preview centres it at its own size), the text of the price unit (the client's coin picture is drawn), which mode button picture marks the chosen group (the chosen group shows the background's own title, the other one its button picture) and the look of a selected button. The goods of a tab beyond the first six main buttons are not shown.

There is no undo for a move. **Discard the changes** (NPC sellers) and **Back to the database order** (My Shop) return to the stored state.

## Saving

Press **Save and apply**. The window writes `shop_overrides.json` in the server data folder (the `server-data` folder of the install) and waits for the running game servers to report that they reloaded it. The line next to the buttons tells you the result:

- Applied: the servers use the new data. Goods and prices apply the next time a player opens that shop window. A seller you added or removed shows up for a player when that player enters the map again.
- Not confirmed or failed: look at the game server log. A broken file never stops a server; it keeps the last good data and logs `[shops] failed to load`.
- No game server is running: the changes load at the next start.

**Discard the changes** goes back to the saved file. **Load again** reads the game data and your file again.

Your changes live only in `shop_overrides.json`. The shipped `libconfig.dat` is never edited, so the launcher does not make every player download it again. Delete the file to go back to the stock shops.

## Adding a seller

The client draws a seller only where its own map file has a point for it. The window can therefore add a seller only on a map whose file has a free point of the right kind (a shop point for a shop, a skill shop point for a skill shop). The free points are offered in a list. If the map has none, the window says so, and you can still edit the sellers that exist.

You also need an NPC type, the number of the character picture the client already knows (use the type of an existing seller if you only want another copy), and a goods table name. A new table name is fine; fill it with the item search.

## Sellers without a map point

Some rows in the game data point at a place that the map file does not have. The server does not put such a seller at a made-up spot; it leaves it out and writes a line in the game server log (`not placed, no map point`). The window lists them under **Sellers without a map point**, and the map list says "(no map point)" next to the map. Two rows of the original data are known to be like this and keep the place the original server gave them.

## My Shop goods

Open **My Shop** in the list on the left. It edits the goods in the database, so the database must run: the code, name, items, price in cash, duration in hours, and whether it is a character or a My Camp item. You can take goods off sale, put them back, or remove them. Goods that were already sold stay in the players' history.

The goods the client shows come from its own file, `data/libcmgds.dat`. Press **Build the client file** to make a new one in the updates folder from your client's own file and your goods: goods on sale are switched on, the price follows the database, and new goods are added (character goods in the New Items tab, My Camp goods in the My Camp tab). Then publish the launcher update as usual, and every player gets the file like any other data file. The launcher publish step also builds it, when the shop is on, the database is set up and at least one goods row exists.

The client you start yourself (`tposeidon play`, the panel's play button) gets the same file: at every start the goods in the database are written into `data/libcmgds.dat` of your client folder. The first time, the client's own file is kept next to it as `libcmgds.dat.tposeidon-original`; every build starts from that original, so goods you take out of the list disappear again, and with no goods left the original is put back. Close the client before pressing play again, the file cannot be replaced while the client runs. A My Shop with no goods rows in the database shows nothing: add the goods first (code, name, items, price, on sale), then start the client.

## Good to know

- The window does not change what the client shows for a shop window: names, art and texts of the shop windows belong to the client's data.
- The server keeps the list at most 128 goods per table, the same as the original; extra rows are not shown.

## Server options (Jump Up and the bank limit)

Jump Up is on **GM**, **Events** and the bank limit is on **Settings**, **Rules**. They edit two options in `server_rates.json` of the server data folder and keep every other setting of that file:

- **Jump Up**: places GM Adler in Megalopolis Square. Off by default. The game servers read it when they start, so restart them after saving.
- **Most galder a bank can hold**: 0 means the original limit of 99,999,999. The running game servers pick up a change within a moment when the file already existed; a brand new file is read at the next start.
