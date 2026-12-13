# Fashion

Tools > Fashion is a dressing room. You dress a character in the game's own clothes, change the colours until you like them, and save the result as new items of your server. The original clothes stay as they are.

You need the client folder set in the settings. The pictures come from your own game client and stay on your PC.

## Dress the character

1. Choose a character of your Play account under the preview, or pick an animal, a job stage and a hair colour. **Surprise me** puts on a random outfit.
2. Open a tab of the wardrobe and click a piece, or drag it onto the character. You only see clothes this character can wear. Clicking a piece on the character opens its tab.
3. Turn the character with the two arrows and choose Stand, Walk, Run, Sit or Cheer to see the clothes move.

## Change the colours

- Click a colour, type an exact one such as `#3E74D1`, or press **Pick from the character** and click any spot of the character.
- **Roll the dice** tries a random colour. **Original colours** goes back.
- The three bars change the shade, the strength and the brightness.
- With **Colour the whole outfit together** on, every piece that can be coloured changes at once.

## Draw your own

Hats, head and face pieces, capes, weapons and shields can be more than a new colour.

1. Under **Draw your own**, click what you want to make. The drawing room opens with the piece on your character. If it has none on, it starts from a piece of the game.
2. Paint on the character, turn it around and look at the piece from every side.
3. Close the drawing room, then give the piece a name and save it. If you drew nothing, the character looks as it did before.

Prefer your own paint program? Put a piece on and press **Save the template**. It writes a picture with every view of the piece. Paint over it, keep the size of the picture and the place of each view, and use **Load my drawing**.

Body clothes can only be recoloured, because every animal has its own cut.

## Save

Give the piece a name, a level and a price, then press **Save**. Every changed piece on the character becomes an item. Save again to change it; **Save as a new item** keeps the old one and adds another.

**Wear it now** restarts the servers, opens your game and puts the clothes in the bag of the character you chose. Players who are online are disconnected, so do it while nobody plays.

**Publish to players** sends the clothes out through the launcher. Until you publish, other players cannot see them.

## Where players get it

Choose one piece or the whole outfit, then one or more of these:

| Way | What happens |
|---|---|
| My Shop | Sold for cash. A whole outfit is sold as one set. |
| NPC seller | Sold for galder by a seller you choose. |
| Prize machine | An NPC that gives a random piece per try. A player only wins what their character can wear. There is one machine for all your clothes. |
| Login gift | Every character gets it once at the next login, if it fits. |

Restart the servers afterwards.

## Delete

**Delete** takes the piece off sale everywhere first. If a player already owns it, the item itself stays in the game so nobody loses anything.

## Where it is kept

Your clothes are a normal content pack in `server-data/content`, so they appear on Tools > Content packs too. The prize machine and the gifts are in `server-data/fashion-sales.json`, and the panel writes `server-data/scripts/npc/fashion.tscript` from it. Back up both together with the rest of `server-data`.
