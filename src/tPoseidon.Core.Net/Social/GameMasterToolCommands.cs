using System.Globalization;
using System.Text;

namespace tPoseidon.Core.Net.Social;

public sealed record GameMasterToolCommand(string Name, string Arguments, string Description, string Example, bool ExpectsReply);

public sealed record GameMasterToolRequest(ushort Opcode, byte[] Body);

public static class GameMasterToolCommands
{

    public static IReadOnlyList<GameMasterToolCommand> All { get; } = new[]
    {
        new GameMasterToolCommand("teleport-zone", "[who] <zoneId>", "Send a character (default: the GM character) to a zone, 1 to 999.", "tposeidon gm teleport-zone Friend 23 --gm Boss", true),
        new GameMasterToolCommand("teleport", "[who] <to>", "Send a character (default: the GM character) next to another online character.", "tposeidon gm teleport Friend Other --gm Boss", true),
        new GameMasterToolCommand("kick", "<name> [reason]", "Disconnect an online character. With a reason the player sees it first and is disconnected when his client confirms it (10 seconds), and his account is marked sanctioned.", "tposeidon gm kick Friend \"spamming\" --gm Boss", true),
        new GameMasterToolCommand("account-block", "on|off <name>", "Mark the account of a character as sanctioned (user authority 1), or back to normal.", "tposeidon gm account-block on Friend --gm Boss", true),
        new GameMasterToolCommand("game-flag", "on|off", "Log the GM character in or out as GM in the game: on sets the GM flag and shows the GM eagle and enables the @ chat commands without typing @login; off clears them. While the flag is on the character's class skills are replaced by the GM skills, and off gives them back. The character must be in the game.", "tposeidon gm game-flag on --gm Boss", true),
        new GameMasterToolCommand("learn-skill", "<name> <skillId> <level>", "Teach an online character a skill at a level (1 up to the skill's maximum, 11 is mastered), or raise a skill he already has. No TM points are spent and no card is used. A skill he already has at that level or higher is left as it is.", "tposeidon gm learn-skill Friend 1001 5 --gm Boss", true),
        new GameMasterToolCommand("profile-learn-skill", "<name> <skillId> <level>", "Teach a character a skill at a level (1 up to the skill's maximum, 11 is mastered), or raise a skill the character has. No TM points are spent. An online player's client is refreshed at once; an offline character gets it through the Master. A skill held at that level or higher is refused. It is logged.", "tposeidon gm profile-learn-skill Friend 1001 5 --gm Boss", true),
        new GameMasterToolCommand("profile-forget-skill", "<name> <skillId>", "Take a skill away from a character. No TM points are given back. An online player's skill list is refreshed at once. It is logged.", "tposeidon gm profile-forget-skill Friend 1001 --gm Boss", true),
        new GameMasterToolCommand("profile-unequip", "<name> <itemUid>", "Take a worn item off a character and put it into the bag. It is logged.", "tposeidon gm profile-unequip Friend 4521 --gm Boss", true),
        new GameMasterToolCommand("profile-delete-worn", "<name> <itemUid>", "Delete a worn item of a character. It is logged.", "tposeidon gm profile-delete-worn Friend 4521 --gm Boss", true),
        new GameMasterToolCommand("profile-equip", "<name> <itemUid> <itemId> <slot>", "Wear a bag item in an equipment slot; an item worn there goes back into the bag. The slot must be one the item's type belongs in. It is logged.", "tposeidon gm profile-equip Friend 4521 3012 1 --gm Boss", true),
        new GameMasterToolCommand("profile-give-worn", "<name> <itemId> <slot>", "Create an equipment item and put it on in a slot; an item worn there goes into the bag. It is logged.", "tposeidon gm profile-give-worn Friend 3012 1 --gm Boss", true),
        new GameMasterToolCommand("profile-take-card", "<name> <itemUid> <itemId> <count>", "Take a count of a card item from a character's bag. A count equal to the stack takes it whole. It is logged.", "tposeidon gm profile-take-card Friend 4521 20001 3 --gm Boss", true),
        new GameMasterToolCommand("profile-sort-cards", "<name>", "Arrange the card items in the bag of an offline character by item number. An online player arranges the bag in the client. It is logged.", "tposeidon gm profile-sort-cards Friend --gm Boss", true),
        new GameMasterToolCommand("profile-guardian-level", "<name> <guardianSlot> <level>", "Set the level of the guardian in a guardian slot (slots count from 1) to 1-200. The guardian exp starts again. It is logged.", "tposeidon gm profile-guardian-level Friend 1 50 --gm Boss", true),
        new GameMasterToolCommand("profile-guardian-points", "<name> <guardianSlot> <points>", "Set the skill points of the guardian in a guardian slot to 0-255. It is logged.", "tposeidon gm profile-guardian-points Friend 1 20 --gm Boss", true),
        new GameMasterToolCommand("profile-guardian-rune", "<name> <guardianSlot> <runeSlot> <runeSkillId> <guardianType>", "Put a rune in a rune slot (1-5) of a guardian, or empty the slot with rune 0. The rune must fit the slot of that guardian type. It is logged.", "tposeidon gm profile-guardian-rune Friend 1 2 13000 12 --gm Boss", true),
        new GameMasterToolCommand("profile-guardian-skill", "<name> <guardianSlot> <skillId> <level>", "Set a skill card skill of a guardian to a level 1-10, or take it away with level 0 (at most eight). It is logged.", "tposeidon gm profile-guardian-skill Friend 1 1001 5 --gm Boss", true),
        new GameMasterToolCommand("profile-lower-level", "<name> <level>", "Lower a character to a level below the current one. The exp starts at the beginning of that level, the stat points the automatic growth gave for the levels taken away are removed (never below 0) and so are 4 bonus points per level (never below 0). An online player is logged out right after the change so the client reads the new level at the next login. It is logged.", "tposeidon gm profile-lower-level Friend 40 --gm Boss", true),
        new GameMasterToolCommand("profile-lower-tm-level", "<name> <tmLevel>", "Lower a character to a TM level below the current one. The TM exp starts at the beginning of that TM level and one unspent TM point per level taken away is removed (never below 0); points already spent on skills are not touched. An online player is logged out right after the change. It is logged.", "tposeidon gm profile-lower-tm-level Friend 10 --gm Boss", true),
        new GameMasterToolCommand("set-level", "<name> <level>", "Raise an online character to a level (1 up to the server level cap). It does what that many natural level-ups do: 4 bonus points per level, the automatic stat growth, full HP and MP, the level-up gifts of every level passed, and the same frames to the client, so the client shows the new level, points and stats without a relog; the exp starts at the beginning of the new level. A lower level is refused: the original has no way to lower a level.", "tposeidon gm set-level Friend 50 --gm Boss", true),
        new GameMasterToolCommand("set-tm-level", "<name> <level>", "Raise an online character to a TM level. The TM points of every TM level on the way are given, the client shows the new TM level and points at once, and the TM exp starts at the beginning of the new TM level. A lower TM level is refused.", "tposeidon gm set-tm-level Friend 50 --gm Boss", true),
        new GameMasterToolCommand("give-guardian", "<name> <guardian> <grade> <skillPoints> [skill=<skill>:<level> ...] [rune=<slot 1-5>:<rune>|none ...]", "Give a character a new guardian, made like a hatched one. The guardian is a type id or name from the guardian table, the grade is 0 or plain, or a number or title of the grade table (for example Legendary), the skill points are 0 to 255, skill= puts a skill card skill (id or name) on it at a level 1 to 10 (at most 8), and rune= puts a rune in a rune slot 1 to 5 by rune skill id or name (none leaves the slot empty; a slot left out keeps the default rune of the guardian). The guardian takes the first free slot inside the character's guardian slots. An online player sees it at once, an offline character at the next login.", "tposeidon gm give-guardian Friend Digrimm Legendary 20 skill=1001:5 rune=2:13000 --gm Boss", true),
        new GameMasterToolCommand("remove-guardian", "<name> <slot>", "Remove the guardian in a guardian slot of a character (slots count from 1, the order of the guardian window), with its skills and rune stones. If the removed guardian was the one out, the next one takes its place; if it was the last one, the character is back to before the awakening, like the awakening reset. An online player sees it at once, an offline character at the next login.", "tposeidon gm remove-guardian Friend 2 --gm Boss", true),
        new GameMasterToolCommand("inspect-take-item", "<name> <bag|warehouse|bank> <itemUid> <count>", "Take a count of an item from a character's bag, warehouse (per character) or bank (per account). A count equal to the stack takes the whole item. An online player's bag is refreshed at once; a warehouse or bank is seen the next time it is opened. The take is logged.", "tposeidon gm inspect-take-item Friend bag 4521 3 --gm Boss", true),
        new GameMasterToolCommand("inspect-give-item", "<name> <bag|warehouse|bank> <itemId> <count>", "Put a count of an item into a character's bag, warehouse or bank. An offline character gets it through the Master. It is logged.", "tposeidon gm inspect-give-item Friend bank 1001 5 --gm Boss", true),
        new GameMasterToolCommand("inspect-sort", "<name> <warehouse|bank>", "Tidy a warehouse (each tab) or bank into the order of the item table. The bag is arranged by the player's own client.", "tposeidon gm inspect-sort Friend bank --gm Boss", true),
        new GameMasterToolCommand("inspect-galders", "<name> <bag|bank> <amount>", "Add galders (a positive amount) or take galders (a negative amount) from a character's bag or the account bank. The total never goes below 0. It is logged.", "tposeidon gm inspect-galders Friend bag -5000 --gm Boss", true),
        new GameMasterToolCommand("fly", "on|off", "Give the GM eagle its flying form (on) or its walking form with sword and shield (off). The GM flag must be set first (game-flag on); game-flag off returns the character to normal.", "tposeidon gm fly on --gm Boss", true),
        new GameMasterToolCommand("speed", "<1..4>", "Set the GM character's movement speed.", "tposeidon gm speed 3 --gm Boss", true),
        new GameMasterToolCommand("immortal", "on|off", "Turn the GM character's immortal mode on or off.", "tposeidon gm immortal on --gm Boss", true),
        new GameMasterToolCommand("invisible", "on|off", "Turn the GM character's invisible mode on or off.", "tposeidon gm invisible off --gm Boss", true),
        new GameMasterToolCommand("memo", "<name> <text>", "Send a memo to a character.", "tposeidon gm memo Friend \"Hello\" --gm Boss", false),
        new GameMasterToolCommand("super-notice", "<colour> <text>", "Show a notice to everyone in the chat lobby (colour is a number, 0 for the default).", "tposeidon gm super-notice 0 \"Maintenance at 8\" --gm Boss", false),
        new GameMasterToolCommand("megaphone-notice", "<header> <text>", "Queue an operator notice in the megaphone queue: every connected player sees it on the megaphone bar as [header] text, in the order of the queue and after the shouts already waiting (the line is at most 300 bytes). The header is the name the bar shows in front of the text, for example GM or Event.", "tposeidon gm megaphone-notice Event \"Double experience until 8\" --gm Boss", true),
        new GameMasterToolCommand("char-count", "<zoneId>", "Count the characters in a zone.", "tposeidon gm char-count 23 --gm Boss", true),
        new GameMasterToolCommand("zone-counts", "", "List every zone with characters in it and how many.", "tposeidon gm zone-counts --gm Boss", true),
        new GameMasterToolCommand("char-info", "<name>", "Show the account, id, zone, level and money of an online character.", "tposeidon gm char-info Friend --gm Boss", true),
        new GameMasterToolCommand("present-box", "<name> <itemId> [count] [hours]", "Put items in the cash box of a character who is in the game (count defaults to 1); a timed item arrives with its period in hours (0 or no value: the shop period of the item, or no limit when the shop has none). The player takes it out of the cash box like a bought item.", "tposeidon gm present-box Friend 1001 1 720 --gm Boss", true),
        new GameMasterToolCommand("present", "<name> <itemId> [count]", "Put items in the bag of a character who is in the game (count defaults to 1); the answer says whether they arrived.", "tposeidon gm present Friend 1001 5 --gm Boss", true),
        new GameMasterToolCommand("summon-monster", "<monsterType> [count] [mapId]", "Summon monsters (monster type 2000 to 16998; count defaults to 1). Without a map they appear at the GM character's position; with a map id (1 to 999) they appear at a random arrival point of that map and the GM stays where he is.", "tposeidon gm summon-monster 2001 3 23 --gm Boss", true),
        new GameMasterToolCommand("spawn-monsters", "<monsterType> <count> <radius> [mapId [x y]]", "Summon monsters spread over a circle of radius world units (0 for one spot). Without a map the circle is centred on the GM character; with only a map id on a random arrival point of that map; with a map id and x y on those coordinates (map id 0 means the GM character's map). The GM stays where he is, and the server remembers the monsters for remove-my-monsters.", "tposeidon gm spawn-monsters 2001 10 150 23 800 600 --gm Boss", true),
        new GameMasterToolCommand("remove-my-monsters", "", "Remove only the monsters this GM character summoned (with summon-monster or spawn-monsters) that are still alive.", "tposeidon gm remove-my-monsters --gm Boss", true),
        new GameMasterToolCommand("issue-item", "<npcObjectId> <itemId> <count>", "Let an NPC on the GM character's map hand out an item, one per talk, up to count times (NPC function 65).", "tposeidon gm issue-item 4100 1001 10 --gm Boss", true),
        new GameMasterToolCommand("set-music", "<fileName>", "Play a music file from data/music (name without .mp3) for everyone on the GM character's map.", "tposeidon gm set-music town --gm Boss", true),
        new GameMasterToolCommand("remove-monsters", "", "Remove every monster on the GM character's map.", "tposeidon gm remove-monsters --gm Boss", true),
        new GameMasterToolCommand("remove-object", "<objectId>", "Remove one monster from the GM character's map by its object id.", "tposeidon gm remove-object 4097 --gm Boss", true),
        new GameMasterToolCommand("npc-deactivate", "<objectId>", "Hide an NPC on the GM character's map by its object id.", "tposeidon gm npc-deactivate 4100 --gm Boss", true),
        new GameMasterToolCommand("npc-activate", "<index>", "Show a hidden NPC again, by its position in npc-list.", "tposeidon gm npc-activate 0 --gm Boss", true),
        new GameMasterToolCommand("npc-list", "", "List the NPCs hidden with npc-deactivate (position, zone, NPC type).", "tposeidon gm npc-list --gm Boss", true),
        new GameMasterToolCommand("npc-refresh", "<zoneId>", "Show every hidden NPC of a zone again.", "tposeidon gm npc-refresh 23 --gm Boss", true),
        new GameMasterToolCommand("remove-shop", "<name>", "Close the personal shop of an online character.", "tposeidon gm remove-shop Friend --gm Boss", false),
        new GameMasterToolCommand("remove-camp-id", "<characterId>", "Close the My Camp of a character by its id (decimal or 0x hex).", "tposeidon gm remove-camp-id 0x10000009 --gm Boss", false),
        new GameMasterToolCommand("summon-npc", "<npcType> [line ...]", "Put an NPC (type 1000 to 1449 or 17000 and up) at the GM character's position; the lines are kept with it.", "tposeidon gm summon-npc 1001 \"Welcome\" --gm Boss", true),
        new GameMasterToolCommand("remove-camp", "<name>", "Close the My Camp of an online character.", "tposeidon gm remove-camp Friend --gm Boss", false),
        new GameMasterToolCommand("remove-chat", "<name>", "Close the instant chat room of an online character (a room member is refused as the room master would be).", "tposeidon gm remove-chat Friend --gm Boss", true),
        new GameMasterToolCommand("ox-question", "<text>", "Start an OX quiz question on the GM character's map (plays the timer sound).", "tposeidon gm ox-question \"Is the sky blue?\" --gm Boss", false),
        new GameMasterToolCommand("ox-answer", "<0..255>", "Reveal an OX quiz answer on the GM character's map (plays the answer sound).", "tposeidon gm ox-answer 1 --gm Boss", false),
        new GameMasterToolCommand("block", "<type> <minutes> <name>", "Block a character (type 1 normal, 2 chat, 3 trade, 5 move, 6 My Camp, 7 personal shop, 8 chat room); types 2 to 8 also work on an offline character. The block is saved in the database.", "tposeidon gm block 2 30 Friend --gm Boss", true),
        new GameMasterToolCommand("block-cause", "<name> <minutes> <cause>", "Normal block of an online character with a cause; the player sees the cause and is disconnected when he confirms it.", "tposeidon gm block-cause Friend 60 \"spamming\" --gm Boss", true),
        new GameMasterToolCommand("unblock", "<type> <name>", "Lift a block (types 2 to 8 also for an offline character).", "tposeidon gm unblock 2 Friend --gm Boss", true),
        new GameMasterToolCommand("block-list", "[type]", "List the blocked characters of one type, or of all listed types.", "tposeidon gm block-list 2 --gm Boss", true),
        new GameMasterToolCommand("ox-give-item", "<itemId> <count>", "On an OX quiz map (47 or 218), hand count of an item from the GM character's bag to every other character on the map.", "tposeidon gm ox-give-item 1001 1 --gm Boss", true),
        new GameMasterToolCommand("guild-teleport-zone", "<guild> <zoneId>", "Send every online member of a guild to a zone.", "tposeidon gm guild-teleport-zone Wolves 23 --gm Boss", false),
        new GameMasterToolCommand("guild-teleport", "<guild> <character>", "Send every online member of a guild next to a character.", "tposeidon gm guild-teleport Wolves Friend --gm Boss", false),
        new GameMasterToolCommand("guild-info", "<guild>", "Show a guild's id, name, master, creation date and online members.", "tposeidon gm guild-info Wolves --gm Boss", true),
        new GameMasterToolCommand("guild-memo-grade", "<grade> <guild> <text>", "Send a memo to every member of a guild whose grade is 0 up to the given grade.", "tposeidon gm guild-memo-grade 2 Wolves \"Meeting at 8\" --gm Boss", true),
        new GameMasterToolCommand("guild-block", "<type> <minutes> <guild> [reason]", "Block every online member of a guild (block types as for block); the reason is sent as a memo.", "tposeidon gm guild-block 2 30 Wolves \"spamming\" --gm Boss", true),
        new GameMasterToolCommand("guild-dissolve", "<guild>", "Dissolve a guild.", "tposeidon gm guild-dissolve Wolves --gm Boss", true),
        new GameMasterToolCommand("guild-memo", "<guild> <text>", "Send a memo to a guild's master.", "tposeidon gm guild-memo Wolves \"Meeting at 8\" --gm Boss", false),
        new GameMasterToolCommand("guild-memo-all", "<text>", "Send a memo to every guild master.", "tposeidon gm guild-memo-all \"Maintenance at 8\" --gm Boss", false),
        new GameMasterToolCommand("exp-list", "", "Show the EXP events: the one applied now, the running ones and the waiting ones.", "tposeidon gm exp-list --gm Boss", true),
        new GameMasterToolCommand("exp-reserve", "<exp%> <tm%> <start> <end>", "Plan an EXP event: from start to end every player gets exp% more EXP and tm% more TM EXP (times as 2026-10-24T20:00 local time, or Unix seconds). Planning one with the start and end of an existing event changes that event.", "tposeidon gm exp-reserve 100 50 2026-10-24T20:00 2026-10-24T22:00 --gm Boss", true),
        new GameMasterToolCommand("exp-delete", "<exp%> <tm%> <start> <end>", "Delete a planned or running EXP event: the start and end must match the event; the percents may differ.", "tposeidon gm exp-delete 100 50 2026-10-24T20:00 2026-10-24T22:00 --gm Boss", true),
        new GameMasterToolCommand("exp-now", "<exp%> <tm%>", "Set the extra EXP and TM EXP percentages on every game server now, until the next change (0 0 turns it off).", "tposeidon gm exp-now 50 0 --gm Boss", false),
        new GameMasterToolCommand("exp-get", "", "Show the percentages last set with exp-now.", "tposeidon gm exp-get --gm Boss", true),
        new GameMasterToolCommand("guild-games", "[on|off|0..255]", "Show, or set for all three room lists, the flag that lets guilds make and join guild game rooms (0 closes them).", "tposeidon gm guild-games off --gm Boss", true),
        new GameMasterToolCommand("guild-room-flag", "<guildId> [0..255]", "Show or set the GM flag of the guild game room made by a guild (rooms start with 1; what the original servers do with it is not known).", "tposeidon gm guild-room-flag 120 0 --gm Boss", true),
        new GameMasterToolCommand("ability-list", "", "Show the ability events, running and waiting.", "tposeidon gm ability-list --gm Boss", true),
        new GameMasterToolCommand("ability-reserve", "<stat> <percent> <start> <end>", "Plan an ability event: from start to end every player's stat (ap, ac, dx, mp, ma, md, wt, da, lk, hp, dp, hv or 0..12) from his stat points is raised by percent (times as for exp-reserve).", "tposeidon gm ability-reserve hp 20 2026-10-24T20:00 2026-10-24T22:00 --gm Boss", true),
        new GameMasterToolCommand("ability-delete", "<stat> <percent> <start> <end>", "Delete a planned or running ability event; all four values must match. A deleted event that was already running stays applied, as on the original servers, until another event of the same stat ends.", "tposeidon gm ability-delete hp 20 2026-10-24T20:00 2026-10-24T22:00 --gm Boss", true),
    };

    public static IReadOnlyList<string> StatNames { get; } = new[] { "ap", "ac", "dx", "mp", "ma", "md", "wt", "da", "lk", "hp", "dp", "hv" };

    public static GameMasterToolCommand? Find(string name) =>
        All.FirstOrDefault(command => string.Equals(command.Name, name, StringComparison.Ordinal));

    public static bool TryParseCharacterId(string text, out ulong characterId)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? ulong.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out characterId)
            : ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out characterId);
    }

    public static Encoding ClientText() => tPoseidon.Core.Common.ClientText.Encoding;

    private static GameMasterToolRequest PresentRequest(string name, uint itemId, ushort count, PresentDelivery delivery, Encoding text)
    {
        var w = new PacketWriter(sizeof(uint) + sizeof(ushort) + name.Length + 1 + GameMasterFrames.PresentDeliveryLength);
        w.WriteUInt32(itemId);
        w.WriteUInt16(count);
        w.WriteNulTerminated(name, text);
        if (delivery.IsCashBox)
        {
            w.WriteByte(GameMasterFrames.PresentToCashBox);
            w.WriteUInt16(delivery.Hours);
        }
        return new(GameMasterFrames.PresentItem, w.ToArray());
    }

    public static GameMasterToolRequest? Build(string command, IReadOnlyList<string> args, Encoding text)
    {
        var w = new PacketWriter(64);
        switch (command)
        {
            case "teleport-zone" when args.Count is 1 or 2 && ushort.TryParse(args[^1], out var zone):
                w.WriteNulTerminated(args.Count == 2 ? args[0] : string.Empty, text);
                w.WriteUInt16(zone);
                return new(GameMasterFrames.TeleportToZone, w.ToArray());
            case "teleport" when args.Count is 1 or 2:
                w.WriteNulTerminated(args.Count == 2 ? args[0] : string.Empty, text);
                w.WriteNulTerminated(args[^1], text);
                return new(GameMasterFrames.TeleportToChr, w.ToArray());
            case "kick" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.KickRequest, w.ToArray());
            case "kick" when args.Count == 2:
                w.WriteNulTerminated(args[0], text);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.KickWithCause, w.ToArray());
            case "account-block" when args.Count == 2 && GameMasterChat.TryParseSwitch(args[0], out var sanctioned):
                w.WriteByte(sanctioned ? GameMasterFrames.AccountBlockOn : (byte)0);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.AccountBlock, w.ToArray());
            case "super-notice" when args.Count == 2 && ushort.TryParse(args[0], out var noticeColour):
                return new(GameMasterFrames.SuperNotice, GameMasterFrames.SuperNoticeRequest(noticeColour, args[1], text));
            case "megaphone-notice" when args.Count == 2:
                return new(GameMasterFrames.MegaphoneNotice, GameMasterFrames.MegaphoneNoticeRequest(args[0], args[1], text));
            case "char-count" when args.Count == 1 && ushort.TryParse(args[0], out var countedZone):
                w.WriteUInt16(countedZone);
                return new(GameMasterFrames.CharCount, w.ToArray());
            case "zone-counts" when args.Count == 0:
                return new(GameMasterFrames.ZoneCounts, Array.Empty<byte>());
            case "remove-camp-id" when args.Count == 1 && TryParseCharacterId(args[0], out var campOwner):
                return new(GameMasterFrames.RemoveMyCampById, GameMasterFrames.CharacterId(campOwner));
            case "summon-npc" when args.Count >= 1 && args.Count <= byte.MaxValue + 1 && uint.TryParse(args[0], out var npcType):
                return new(GameMasterFrames.SummonNpc, GameMasterFrames.SummonNpcRequest(npcType, args.Skip(1).ToArray(), text));
            case "char-info" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.CharInfo, w.ToArray());
            case "present" when args.Count is >= 2 and <= 4 && uint.TryParse(args[1], out var item)
                && (args.Count < 3 || ushort.TryParse(args[2], out _)) && (args.Count < 4 || ushort.TryParse(args[3], out _)):
                return PresentRequest(
                    args[0],
                    item,
                    args.Count >= 3 ? ushort.Parse(args[2], CultureInfo.InvariantCulture) : (ushort)1,
                    PresentDelivery.BagFor(args.Count == 4 ? ushort.Parse(args[3], CultureInfo.InvariantCulture) : (ushort)0),
                    text);
            case "present-box" when args.Count is >= 2 and <= 4 && uint.TryParse(args[1], out var boxItem)
                && (args.Count < 3 || ushort.TryParse(args[2], out _)) && (args.Count < 4 || ushort.TryParse(args[3], out _)):
                return PresentRequest(
                    args[0],
                    boxItem,
                    args.Count >= 3 ? ushort.Parse(args[2], CultureInfo.InvariantCulture) : (ushort)1,
                    PresentDelivery.CashBox(args.Count == 4 ? ushort.Parse(args[3], CultureInfo.InvariantCulture) : (ushort)0),
                    text);
            case "summon-monster" when args.Count is >= 1 and <= 3 && uint.TryParse(args[0], out var monsterType) && (args.Count < 2 || byte.TryParse(args[1], out _)) && (args.Count < 3 || ushort.TryParse(args[2], out _)):
                w.WriteUInt32(monsterType);
                w.WriteUInt32(args.Count == 3 ? uint.Parse(args[2], CultureInfo.InvariantCulture) : 0);
                w.WriteByte(args.Count >= 2 ? byte.Parse(args[1], CultureInfo.InvariantCulture) : (byte)1);
                return new(GameMasterFrames.SummonMonster, w.ToArray());
            case "spawn-monsters" when args.Count is 3 or 4 or 6 && uint.TryParse(args[0], out var areaType) && byte.TryParse(args[1], out var areaCount) && ushort.TryParse(args[2], out var areaRadius)
                && (args.Count < 4 || ushort.TryParse(args[3], out _)) && (args.Count < 6 || (ushort.TryParse(args[4], out _) && ushort.TryParse(args[5], out _))):
                var areaMap = args.Count >= 4 ? ushort.Parse(args[3], CultureInfo.InvariantCulture) : (ushort)0;
                var anchor = args.Count == 6 ? SummonAnchor.Coordinates : args.Count == 4 ? SummonAnchor.MapArrival : SummonAnchor.GameMaster;
                var areaX = args.Count == 6 ? ushort.Parse(args[4], CultureInfo.InvariantCulture) : (ushort)0;
                var areaY = args.Count == 6 ? ushort.Parse(args[5], CultureInfo.InvariantCulture) : (ushort)0;
                return new(GameMasterFrames.SummonMonsterArea, GameMasterFrames.SummonArea(new SummonAreaRequest(areaType, areaCount, areaRadius, anchor, areaMap, areaX, areaY)));
            case "set-level" when args.Count == 2 && ushort.TryParse(args[1], out var targetLevel) && targetLevel != 0:
                return new(GameMasterFrames.SetLevel, GameMasterFrames.SetLevelRequest(args[0], targetLevel, text));
            case "set-tm-level" when args.Count == 2 && ushort.TryParse(args[1], out var targetTmLevel) && targetTmLevel != 0:
                return new(GameMasterFrames.SetTmLevel, GameMasterFrames.SetLevelRequest(args[0], targetTmLevel, text));
            case "give-guardian" when args.Count >= GuardianGiftDesk.FixedArguments && args.Count <= byte.MaxValue:
                return new(GameMasterFrames.GiveGuardian, GameMasterFrames.GuardianArguments(args, text));
            case "remove-guardian" when args.Count == GuardianGiftDesk.RemoveArguments:
                return new(GameMasterFrames.RemoveGuardian, GameMasterFrames.GuardianArguments(args, text));
            case "inspect-take-item" when args.Count == 4:
                return new(GameMasterFrames.Inspect, GameMasterFrames.GuardianArguments([PlayerInspectDesk.TakeWord, .. args], text));
            case "inspect-give-item" when args.Count == 4:
                return new(GameMasterFrames.Inspect, GameMasterFrames.GuardianArguments([PlayerInspectDesk.GiveWord, .. args], text));
            case "inspect-sort" when args.Count == 2:
                return new(GameMasterFrames.Inspect, GameMasterFrames.GuardianArguments([PlayerInspectDesk.SortWord, .. args], text));
            case "inspect-galders" when args.Count == 3:
                return new(GameMasterFrames.Inspect, GameMasterFrames.GuardianArguments([PlayerInspectDesk.GaldersWord, .. args], text));
            case "game-flag" when args.Count == 1 && GameMasterChat.TryParseSwitch(args[0], out var flagOn):
                return new(GameMasterFrames.GameFlag, GameMasterFrames.Toggle(flagOn));
            case "learn-skill" when args.Count == 3 && ushort.TryParse(args[1], out var skillId) && skillId != 0 && byte.TryParse(args[2], out var skillLevel) && skillLevel != 0:
                return new(GameMasterFrames.LearnSkill, GameMasterFrames.LearnSkillRequest(args[0], skillId, skillLevel, text));
            case var profileName when profileName.StartsWith("profile-", StringComparison.Ordinal) && tPoseidon.Core.Data.ProfileRules.TryParseWord(profileName["profile-".Length..], out var profileOp):
                return new(GameMasterProfileFrames.Profile, GameMasterFrames.GuardianArguments([tPoseidon.Core.Data.ProfileRules.Word(profileOp), .. args], text));
            case "fly" when args.Count == 1 && GameMasterChat.TryParseSwitch(args[0], out var flying):
                return new(GameMasterFrames.Fly, GameMasterFrames.Toggle(flying));
            case "remove-my-monsters" when args.Count == 0:
                return new(GameMasterFrames.RemoveOwnMonsters, Array.Empty<byte>());
            case "issue-item" when args.Count == 3 && ushort.TryParse(args[0], out var issuer) && issuer != 0 && uint.TryParse(args[1], out var issuedItem) && ushort.TryParse(args[2], out var issuedCount):
                w.WriteBytes(GameMasterFrames.IssueItem(issuer, issuedItem, issuedCount));
                return new(GameMasterFrames.SetIssueItem, w.ToArray());
            case "set-music" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.SetMusic, w.ToArray());
            case "remove-monsters" when args.Count == 0:
                return new(GameMasterFrames.RemoveMonsters, Array.Empty<byte>());
            case "remove-object" when args.Count == 1 && ushort.TryParse(args[0], out var objectId) && objectId != 0:
                w.WriteUInt16(objectId);
                return new(GameMasterFrames.RemoveObject, w.ToArray());
            case "npc-deactivate" when args.Count == 1 && ushort.TryParse(args[0], out var hiddenNpc) && hiddenNpc != 0:
                w.WriteUInt16(hiddenNpc);
                return new(GameMasterFrames.NpcDeactivate, w.ToArray());
            case "npc-activate" when args.Count == 1 && ushort.TryParse(args[0], out var shownIndex):
                w.WriteUInt16(shownIndex);
                return new(GameMasterFrames.NpcActivate, w.ToArray());
            case "npc-list" when args.Count == 0:
                return new(GameMasterFrames.NpcList, Array.Empty<byte>());
            case "npc-refresh" when args.Count == 1 && uint.TryParse(args[0], out var refreshZone):
                w.WriteUInt32(refreshZone);
                return new(GameMasterFrames.NpcRefresh, w.ToArray());
            case "remove-shop" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.RemovePersonalShop, w.ToArray());
            case "remove-chat" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.RemoveInstantChat, w.ToArray());
            case "remove-camp" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.RemoveMyCampByName, w.ToArray());
            case "ox-question" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.OxQuestion, w.ToArray());
            case "ox-answer" when args.Count == 1 && byte.TryParse(args[0], out var answer):
                w.WriteByte(answer);
                return new(GameMasterFrames.OxAnswer, w.ToArray());
            case "block" when args.Count == 3 && ushort.TryParse(args[0], out var blockType) && uint.TryParse(args[1], out var blockMinutes):
                w.WriteUInt16(blockType);
                w.WriteUInt32(blockMinutes);
                w.WriteNulTerminated(args[2], text);
                return new(GameMasterFrames.Block, w.ToArray());
            case "block-cause" when args.Count == 3 && uint.TryParse(args[1], out var causeMinutes):
                w.WriteNulTerminated(args[0], text);
                w.WriteUInt32(causeMinutes);
                w.WriteNulTerminated(args[2], text);
                return new(GameMasterFrames.BlockWithCause, w.ToArray());
            case "unblock" when args.Count == 2 && ushort.TryParse(args[0], out var unblockType):
                w.WriteUInt16(unblockType);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.Unblock, w.ToArray());
            case "block-list" when args.Count == 1 && ushort.TryParse(args[0], out var listedType):
                w.WriteUInt16(listedType);
                return new(GameMasterFrames.BlockList, w.ToArray());
            case "block-list" when args.Count == 0:
                return new(GameMasterFrames.BlockListAll, Array.Empty<byte>());
            case "ox-give-item" when args.Count == 2 && uint.TryParse(args[0], out var giftItem) && byte.TryParse(args[1], out var giftCount) && giftCount != 0:
                w.WriteBytes(GameMasterFrames.OxGift(giftItem, giftCount));
                return new(GameMasterFrames.OxGiveItem, w.ToArray());
            case "guild-teleport-zone" when args.Count == 2 && ushort.TryParse(args[1], out var guildZone):
                w.WriteNulTerminated(args[0], text);
                w.WriteUInt16(guildZone);
                return new(GameMasterFrames.GuildToZone, w.ToArray());
            case "guild-teleport" when args.Count == 2:
                w.WriteNulTerminated(args[0], text);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.GuildToChr, w.ToArray());
            case "guild-info" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.GuildInfo, w.ToArray());
            case "guild-memo-grade" when args.Count == 3 && byte.TryParse(args[0], out var memoGrade):
                w.WriteByte(memoGrade);
                w.WriteNulTerminated(args[1], text);
                w.WriteNulTerminated(args[2], text);
                return new(GameMasterFrames.GuildGradeMemo, w.ToArray());
            case "guild-block" when args.Count is 3 or 4 && ushort.TryParse(args[0], out var guildBlockType) && uint.TryParse(args[1], out var guildBlockMinutes):
                w.WriteUInt16(guildBlockType);
                w.WriteUInt32(guildBlockMinutes);
                w.WriteNulTerminated(args[2], text);
                w.WriteNulTerminated(args.Count == 4 ? args[3] : string.Empty, text);
                return new(GameMasterFrames.GuildBlock, w.ToArray());
            case "guild-dissolve" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.GuildDissolve, w.ToArray());
            case "guild-memo" when args.Count == 2:
                w.WriteNulTerminated(args[0], text);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.GuildMemoToMaster, w.ToArray());
            case "guild-memo-all" when args.Count == 1:
                w.WriteNulTerminated(args[0], text);
                return new(GameMasterFrames.GuildMemoToAllMasters, w.ToArray());
            case "memo" when args.Count == 2:
                w.WriteNulTerminated(args[0], text);
                w.WriteNulTerminated(args[1], text);
                return new(GameMasterFrames.Memo, w.ToArray());
            case "speed" when args.Count == 1 && byte.TryParse(args[0], out var speed):
                w.WriteByte(speed);
                return new(GameMasterFrames.Speed, w.ToArray());
            case "immortal" when args.Count == 1 && GameMasterChat.TryParseSwitch(args[0], out var immortal):
                w.WriteBytes(GameMasterFrames.Toggle(immortal));
                return new(GameMasterFrames.Immortal, w.ToArray());
            case "invisible" when args.Count == 1 && GameMasterChat.TryParseSwitch(args[0], out var invisible):
                w.WriteBytes(GameMasterFrames.Toggle(invisible));
                return new(GameMasterFrames.Invisible, w.ToArray());
            case "exp-list" when args.Count == 0:
                return new(GameMasterEventFrames.ExpList, Array.Empty<byte>());
            case "exp-reserve" or "exp-delete" when args.Count == 4 && TryReadExpEvent(args, out var expEvent):
                expEvent.WriteTo(w);
                return new(command == "exp-reserve" ? GameMasterEventFrames.ExpReserve : GameMasterEventFrames.ExpDelete, w.ToArray());
            case "exp-now" when args.Count == 2 && ushort.TryParse(args[0], out var expNow) && ushort.TryParse(args[1], out var tmNow):
                return new(GameMasterEventFrames.ExpApply, GameMasterEventFrames.ExpPair(expNow, tmNow));
            case "exp-get" when args.Count == 0:
                return new(GameMasterEventFrames.ExpQuery, Array.Empty<byte>());
            case "guild-games" when args.Count == 0:
                return new(GameMasterFrames.GuildGameFlag, Array.Empty<byte>());
            case "guild-games" when args.Count == 1 && TryParseFlag(args[0], out var gamesFlag):
                w.WriteByte(gamesFlag);
                return new(GameMasterFrames.SetGuildGameFlag, w.ToArray());
            case "guild-room-flag" when args.Count is 1 or 2 && uint.TryParse(args[0], out var roomGuild) && (args.Count == 1 || byte.TryParse(args[1], out _)):
                w.WriteUInt32(roomGuild);
                if (args.Count == 1) return new(GameMasterFrames.GuildRoomFlag, w.ToArray());
                w.WriteByte(byte.Parse(args[1], CultureInfo.InvariantCulture));
                return new(GameMasterFrames.SetGuildRoomFlag, w.ToArray());
            case "ability-list" when args.Count == 0:
                return new(GameMasterEventFrames.AbilityList, Array.Empty<byte>());
            case "ability-reserve" or "ability-delete" when args.Count == 4 && TryReadAbilityEvent(args, out var abilityEvent):
                abilityEvent.WriteTo(w);
                return new(command == "ability-reserve" ? GameMasterEventFrames.AbilityReserve : GameMasterEventFrames.AbilityDelete, w.ToArray());
            default:
                return null;
        }
    }

    public static bool TryParseTime(string text, out long unixSeconds)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out unixSeconds)) return true;
        if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local))
        {
            unixSeconds = new DateTimeOffset(local).ToUnixTimeSeconds();
            return true;
        }
        unixSeconds = 0;
        return false;
    }

    private static bool TryParseFlag(string text, out byte flag)
    {
        if (GameMasterChat.TryParseSwitch(text, out var on))
        {
            flag = on ? GuildGameRooms.RoomListOpen : (byte)0;
            return true;
        }
        return byte.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out flag);
    }

    public static bool TryParseStat(string text, out byte stat)
    {
        ArgumentNullException.ThrowIfNull(text);
        var named = StatNames.ToList().IndexOf(text.ToLowerInvariant());
        if (named >= 0)
        {
            stat = (byte)named;
            return true;
        }
        return byte.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out stat) && stat < GameMasterRates.AbilitySlots;
    }

    public static string StatName(byte stat) => stat < StatNames.Count ? StatNames[stat].ToUpperInvariant() : $"stat {stat}";

    private static bool TryReadAbilityEvent(IReadOnlyList<string> args, out GameMasterAbilityEvent entry)
    {
        entry = default;
        if (!TryParseStat(args[0], out var stat) || !ushort.TryParse(args[1], out var percent)) return false;
        if (!TryParseTime(args[2], out var startTime) || !TryParseTime(args[3], out var endTime) || endTime <= startTime) return false;
        entry = new GameMasterAbilityEvent(stat, percent, startTime, endTime);
        return true;
    }

    private static bool TryReadExpEvent(IReadOnlyList<string> args, out GameMasterExpEvent entry)
    {
        entry = default;
        if (!ushort.TryParse(args[0], out var expPercent) || !ushort.TryParse(args[1], out var tmPercent)) return false;
        if (!TryParseTime(args[2], out var startTime) || !TryParseTime(args[3], out var endTime) || endTime <= startTime) return false;
        entry = new GameMasterExpEvent(expPercent, tmPercent, startTime, endTime);
        return true;
    }
}
