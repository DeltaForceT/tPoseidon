using System.Text;
using tPoseidon.Core.Common;
using tPoseidon.Core.Data;
using tPoseidon.Core.Net;

namespace tPoseidon.Core.InterServer;

public sealed record PostListMessage(uint AccountId, byte ListType, long Cursor, byte Rows);

public sealed record PostSyncMessage(uint AccountId, long Cursor);

public sealed record PostDetailMessage(uint AccountId, uint PostUid, byte PostType);

public sealed record PostDeleteMessage(uint AccountId, uint PostUid, long LastDateSeq, long DelDateSeq = 0);

public static class PostMessages
{
    public const int TitleField = 33;
    public const int ContentField = 301;
    public const int NameField = 32;
    public const int SendStructSize = 0x1AA;
    public const int ReceiveStructSize = 0x18E;
    public const int MaxSendItems = 7;
    public const int ListClassOffset = 16;
    public const byte MailKind = 0;
    public const byte GiftKind = 1;

    private const long FileTimeEpochTicks = 504911232000000000L;
    private const int ReceiveKindOffset = 0x16;

    private static Encoding Text => ClientText.Encoding;

    public static byte[] EncodeList(ulong charUid, PostListMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var w = new PacketWriter(26);
        w.WriteUInt64(message.AccountId);
        w.WriteUInt64(charUid);
        w.WriteByte(message.ListType);
        w.WriteUInt64((ulong)message.Cursor);
        w.WriteByte(message.Rows);
        return w.ToArray();
    }

    public static PostListMessage DecodeList(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        var listType = r.ReadByte();
        var cursor = r.ReadInt64();
        return new PostListMessage(account, listType, cursor, r.ReadByte());
    }

    public static byte[] EncodeSync(ulong charUid, PostSyncMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var w = new PacketWriter(24);
        w.WriteUInt64(message.AccountId);
        w.WriteUInt64(charUid);
        w.WriteInt64(message.Cursor);
        return w.ToArray();
    }

    public static PostSyncMessage DecodeSync(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        return new PostSyncMessage(account, r.ReadInt64());
    }

    public static byte[] EncodeDetail(ulong charUid, PostDetailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var w = new PacketWriter(21);
        w.WriteUInt64(message.AccountId);
        w.WriteUInt64(charUid);
        w.WriteUInt32(message.PostUid);
        w.WriteByte(message.PostType);
        return w.ToArray();
    }

    public static PostDetailMessage DecodeDetail(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        return new PostDetailMessage(account, r.ReadUInt32(), r.ReadByte());
    }

    public static byte[] EncodeDelete(ulong charUid, PostDeleteMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var w = new PacketWriter(36);
        w.WriteUInt32(message.PostUid);
        w.WriteInt64(message.DelDateSeq);
        w.WriteInt64(message.LastDateSeq);
        w.WriteUInt64(message.AccountId);
        w.WriteUInt64(charUid);
        return w.ToArray();
    }

    public static PostDeleteMessage DecodeDelete(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var postUid = r.ReadUInt32();
        var del = r.ReadInt64();
        var last = r.ReadInt64();
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        return new PostDeleteMessage(account, postUid, last, del);
    }

    public static byte[] EncodeSend(PostSendRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Items.Count > MaxSendItems)
        {
            throw new ArgumentException($"a post carries at most {MaxSendItems} items", nameof(request));
        }
        var w = new PacketWriter(SendStructSize + 4 + request.Items.Count * 32);
        w.WriteByte(0);
        w.WriteByte(request.PostSubType);
        WriteField(w, request.Title, TitleField);
        WriteField(w, request.Content, ContentField);
        w.WriteInt32(request.MoneyTax);
        w.WriteInt32(request.Money);
        w.WriteUInt64(request.FromAccountId);
        w.WriteUInt64(request.FromCharUid);
        WriteField(w, request.FromCharName, NameField);
        w.WriteUInt16((ushort)Math.Clamp(request.FromCharLevel, 0, ushort.MaxValue));
        WriteField(w, request.ToCharName, NameField);
        w.WriteUInt32((uint)request.Items.Count);
        foreach (var item in request.Items)
        {
            SendInfo(item).WriteTo(w);
            w.WriteUInt32(item.Count);
        }
        return w.ToArray();
    }

    public static PostSendRequest DecodeSend(ulong fromCharUid, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        r.ReadByte();
        var subType = r.ReadByte();
        var title = ReadField(ref r, TitleField);
        var content = ReadField(ref r, ContentField);
        var tax = r.ReadInt32();
        var money = r.ReadInt32();
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        var fromName = ReadField(ref r, NameField);
        var level = r.ReadUInt16();
        var toName = ReadField(ref r, NameField);
        var count = r.ReadUInt32();
        if (count > MaxSendItems) throw new InvalidDataException($"a post carries at most {MaxSendItems} items, the request names {count}");
        var items = new List<PostSendItem>((int)count);
        for (var i = 0; i < count; i++)
        {
            var info = MasterItemInfo.ReadFrom(ref r);
            var amount = r.ReadUInt32();
            items.Add(new PostSendItem(info.ItemUid, checked((ushort)amount), info.ItemIndex, info.ItemClass, info.ItemAttr, info.RefineType, info.RefineLevel, info.RefineState, info.ItemSlot));
        }
        return new PostSendRequest(subType, title, content, tax, money, account, fromCharUid, fromName, level, toName, items);
    }

    public static byte[] EncodeSent(IReadOnlyList<PostSendItem> items, uint postUid)
    {
        ArgumentNullException.ThrowIfNull(items);
        var w = new PacketWriter(6 + items.Count * 24);
        w.WriteUInt16((ushort)items.Count);
        foreach (var item in items) SendInfo(item).WriteTo(w);
        w.WriteUInt32(postUid);
        return w.ToArray();
    }

    public static uint DecodeSent(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var count = r.ReadUInt16();
        for (var i = 0; i < count; i++) MasterItemInfo.ReadFrom(ref r);
        return r.ReadUInt32();
    }

    public static byte ReceiveKind(ReadOnlySpan<byte> body) => body.Length > ReceiveKindOffset ? body[ReceiveKindOffset] : MailKind;

    public static byte[] EncodeReceive(PostReceiveRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = request.Items ?? [];
        var w = new PacketWriter(ReceiveStructSize + 2 + items.Count * 40);
        WriteReceiveStruct(w, MailKind, request.PostState, request.PostUid, request.ToAccountId, request.ToCharUid, request.ToCharLevel,
            request.ToCharName, request.SysTitle, request.SysContent, request.MoneyTax, request.Money);
        w.WriteUInt16((ushort)items.Count);
        foreach (var item in items)
        {
            new MasterItemInfo(MasterItemOp.Insert, item.ItemClass, checked((uint)item.ItemIndex), item.ItemUid, (ushort)item.ItemAttr,
                item.RefineType, item.RefineLevel, item.RefineState, item.ItemSlot).WriteTo(w);
            w.WriteInt64(item.ItemSeq);
        }
        return w.ToArray();
    }

    public static PostReceiveRequest DecodeReceive(ulong toCharUid, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var head = ReadReceiveStruct(ref r);
        var count = r.ReadUInt16();
        var items = new List<PostItemRow>(count);
        for (var i = 0; i < count; i++)
        {
            var info = MasterItemInfo.ReadFrom(ref r);
            var seq = r.ReadInt64();
            items.Add(new PostItemRow(seq, info.ItemUid, checked((int)info.ItemIndex), info.ItemClass, (short)info.ItemAttr,
                info.RefineType, info.RefineLevel, info.RefineState, info.ItemSlot));
        }
        return new PostReceiveRequest(head.PostUid, head.State, head.AccountId, toCharUid, head.Level, head.Name, head.Title, head.Content, items, head.Money, head.Tax);
    }

    public static byte[] EncodeReceiveGift(GiftReceiveRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = request.Items ?? [];
        var w = new PacketWriter(ReceiveStructSize + 2 + items.Count * 48);
        WriteReceiveStruct(w, GiftKind, PostRules.Unread, request.PostUid, request.ToAccountId, request.ToCharUid, request.ToCharLevel, "", "", "", 0, 0);
        w.WriteUInt16((ushort)items.Count);
        foreach (var item in items)
        {
            var extra = request.Options.Where(o => o.ItemSeq == item.ItemSeq)
                .Select(o => (uint)o.OptionIndex | ((uint)(ushort)(short)Math.Clamp(o.OptionValue, short.MinValue, short.MaxValue) << 16))
                .ToList();
            var op = item.ItemClass != MasterItemInfo.ConsumableClass ? MasterItemOp.InsertWithExtra : MasterItemOp.Insert;
            new MasterItemInfo(op, item.ItemClass, checked((uint)item.ItemIndex), 0, (ushort)item.ItemAttr, 0, 0, 0, 0, extra).WriteTo(w);
            w.WriteInt64(item.ItemSeq);
        }
        return w.ToArray();
    }

    public static GiftReceiveRequest DecodeReceiveGift(ulong toCharUid, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var head = ReadReceiveStruct(ref r);
        var count = r.ReadUInt16();
        var items = new List<PostItemRow>(count);
        var options = new List<GiftItemOption>();
        for (var i = 0; i < count; i++)
        {
            var info = MasterItemInfo.ReadFrom(ref r);
            var seq = r.ReadInt64();
            items.Add(new PostItemRow(seq, 0, checked((int)info.ItemIndex), info.ItemClass, (short)info.ItemAttr, 0, 0, 0, 0));
            foreach (var word in info.Extra ?? [])
            {
                options.Add(new GiftItemOption(seq, (ushort)(word & 0xFFFF), (short)(word >> 16), 0));
            }
        }
        return new GiftReceiveRequest(head.PostUid, head.AccountId, toCharUid, head.Level, options, items);
    }

    public static byte[] EncodeReceived(IReadOnlyList<PostReceivedItem> items, IReadOnlyList<PostItemOption> options)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(options);
        var w = new PacketWriter(1 + items.Count * 40);
        w.WriteByte((byte)items.Count);
        foreach (var item in items)
        {
            var op = item.Change == PostItemChange.Stacked ? MasterItemOp.Update : MasterItemOp.Insert;
            WriteReceivedInfo(w, op, item.ItemClass, (uint)item.ItemIndex, item.ItemUid, item.Total, item.RefineType, item.RefineLevel, item.RefineState, item.ItemSlot,
                options.Where(o => o.ItemUid == item.ItemUid).ToList(), item.ItemSeq);
        }
        return w.ToArray();
    }

    public static PostTaken DecodeReceived(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var count = r.ReadByte();
        var items = new List<PostReceivedItem>(count);
        var options = new List<PostItemOption>();
        for (var i = 0; i < count; i++)
        {
            var op = (MasterItemOp)r.ReadByte();
            var itemClass = r.ReadByte();
            if (!MasterItemInfo.IsKnownClass(itemClass)) throw new InvalidDataException($"item class {itemClass} has no record layout");
            var index = r.ReadUInt32();
            var uid = r.ReadUInt64();
            var attr = r.ReadUInt16();
            byte refineType = 0, refineLevel = 0, refineState = 0, slot = 0;
            if (itemClass != MasterItemInfo.ConsumableClass)
            {
                refineType = r.ReadByte();
                refineLevel = r.ReadByte();
                refineState = r.ReadByte();
                slot = r.ReadByte();
            }
            var optionCount = 0;
            var read = new List<(byte Type, ushort Index, short Value, uint Mixed)>();
            if (op is MasterItemOp.InsertWithExtra or MasterItemOp.Insert && itemClass != MasterItemInfo.ConsumableClass)
            {
                optionCount = r.ReadByte();
                for (var o = 0; o < optionCount; o++) read.Add((r.ReadByte(), r.ReadUInt16(), r.ReadInt16(), r.ReadUInt32()));
            }
            var seq = r.ReadInt64();
            var change = op == MasterItemOp.Update ? PostItemChange.Stacked : PostItemChange.Created;
            items.Add(new PostReceivedItem(change, seq, uid, checked((int)index), itemClass, attr, attr, refineType, refineLevel, refineState, slot));
            foreach (var option in read) options.Add(new PostItemOption(seq, uid, option.Type, option.Index, option.Value, option.Mixed));
        }
        return new PostTaken(items, options);
    }

    public static byte[] EncodeGiftReceived(IReadOnlyList<GiftReceivedItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var w = new PacketWriter(1 + items.Count * 32);
        w.WriteByte((byte)items.Count);
        foreach (var item in items)
        {
            WriteReceivedInfo(w, MasterItemOp.Insert, item.ItemClass, (uint)item.ItemIndex, item.ItemUid, item.Count, 0, 0, 0, 0, [], item.ItemSeq);
        }
        return w.ToArray();
    }

    public static IReadOnlyList<GiftReceivedItem> DecodeGiftReceived(ReadOnlySpan<byte> body) =>
        DecodeReceived(body).Items.Select(i => new GiftReceivedItem(i.ItemSeq, i.ItemUid, i.ItemIndex, i.ItemClass, i.Count)).ToList();

    public static byte[] EncodeGmGift(ulong charUid, GmGift gift)
    {
        ArgumentNullException.ThrowIfNull(gift);
        var w = new PacketWriter(128 + gift.Items.Count * 13);
        w.WriteNulTerminated(gift.GmName, Text);
        w.WriteNulTerminated(gift.Title, Text);
        w.WriteNulTerminated(gift.Content, Text);
        w.WriteUInt64(gift.ToAccountId);
        w.WriteUInt64(charUid);
        w.WriteNulTerminated(gift.ToCharName, Text);
        w.WriteUInt32((uint)gift.ToCharLevel);
        w.WriteByte((byte)gift.Items.Count);
        foreach (var item in gift.Items)
        {
            w.WriteByte(item.ItemClass);
            w.WriteUInt32((uint)item.ItemIndex);
            w.WriteUInt32((ushort)item.ItemAttr);
            w.WriteUInt32((uint)item.AddMinute);
        }
        return w.ToArray();
    }

    public static GmGift DecodeGmGift(ulong toCharUid, ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var sender = r.ReadNulTerminated(Text);
        var title = r.ReadNulTerminated(Text);
        var content = r.ReadNulTerminated(Text);
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        var toName = r.ReadNulTerminated(Text);
        var level = checked((int)r.ReadUInt32());
        var count = r.ReadByte();
        var items = new List<GiftItem>(count);
        for (var i = 0; i < count; i++)
        {
            var itemClass = r.ReadByte();
            var index = checked((int)r.ReadUInt32());
            var attr = (short)r.ReadUInt32();
            items.Add(new GiftItem(index, itemClass, attr, checked((int)r.ReadUInt32())));
        }
        return new GmGift(title, content, toCharUid, sender, items, account, toName, level);
    }

    public static byte[] EncodeError(int error)
    {
        var w = new PacketWriter(4);
        w.WriteInt32(error);
        return w.ToArray();
    }

    public static int DecodeError(ReadOnlySpan<byte> body) =>
        body.Length >= 4 ? new PacketReader(body).ReadInt32() : PostRules.Failed;

    public static byte[] EncodeListError(byte listType, int error)
    {
        var w = new PacketWriter(5);
        w.WriteByte(listType);
        w.WriteInt32(error);
        return w.ToArray();
    }

    public static int DecodeListError(ReadOnlySpan<byte> body) => body.Length >= 5 ? DecodeError(body[1..]) : PostRules.Failed;

    public static byte[] EncodeCountRequest(ulong charUid)
    {
        var w = new PacketWriter(10);
        w.WriteUInt16(0);
        w.WriteUInt64(charUid);
        return w.ToArray();
    }

    public static byte[] EncodeCounts(ulong charUid, PostCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var w = new PacketWriter(14);
        w.WriteUInt16(0);
        w.WriteUInt64(charUid);
        w.WriteUInt16((ushort)Math.Clamp(counts.NewPosts, 0, ushort.MaxValue));
        w.WriteUInt16((ushort)Math.Clamp(counts.ReturnedPosts, 0, ushort.MaxValue));
        return w.ToArray();
    }

    public static PostCounts DecodeCounts(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        r.ReadUInt16();
        r.ReadUInt64();
        return new PostCounts(r.ReadUInt16(), r.ReadUInt16());
    }

    public static byte[] EncodeRows(byte listType, IReadOnlyList<PostListRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var w = new PacketWriter(2 + rows.Count * 64);
        w.WriteByte(listType);
        w.WriteByte((byte)rows.Count);
        foreach (var row in rows) WriteRow(w, row);
        return w.ToArray();
    }

    public static IReadOnlyList<PostListRow> DecodeRows(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        r.ReadByte();
        var count = r.ReadByte();
        var rows = new List<PostListRow>(count);
        for (var i = 0; i < count; i++) rows.Add(ReadRow(ref r));
        return rows;
    }

    public static byte[] EncodeSyncResult(PostSyncResult sync)
    {
        ArgumentNullException.ThrowIfNull(sync);
        var w = new PacketWriter(6 + (sync.Mail.Count + sync.Gifts.Count) * 64);
        w.WriteUInt16((ushort)Math.Clamp(sync.Counts.NewPosts, 0, ushort.MaxValue));
        w.WriteUInt16((ushort)Math.Clamp(sync.Counts.ReturnedPosts, 0, ushort.MaxValue));
        w.WriteInt16((short)(sync.Mail.Count + sync.Gifts.Count));
        foreach (var row in sync.Mail) WriteRow(w, row);
        foreach (var row in sync.Gifts) WriteRow(w, row);
        return w.ToArray();
    }

    public static PostSyncResult DecodeSyncResult(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var counts = new PostCounts(r.ReadUInt16(), r.ReadUInt16());
        var total = r.ReadInt16();
        var mail = new List<PostListRow>();
        var gifts = new List<PostListRow>();
        for (var i = 0; i < total; i++)
        {
            var row = ReadRow(ref r);
            (row.PostType == PostRules.GiftBox ? gifts : mail).Add(row);
        }
        return new PostSyncResult(counts, mail, gifts);
    }

    public static byte[] EncodeDetailResult(PostDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var w = new PacketWriter(64 + detail.Items.Count * 32 + detail.Options.Count * 32);
        w.WriteUInt32(detail.PostUid);
        w.WriteNulTerminated(detail.Content, Text);
        w.WriteInt32(detail.Money);
        w.WriteUInt16((ushort)detail.Items.Count);
        foreach (var item in detail.Items)
        {
            w.WriteInt64(item.ItemSeq);
            WriteItemRecord(w, item.ItemClass, (uint)item.ItemIndex, item.ItemUid, (ushort)item.ItemAttr, item.RefineType, item.RefineLevel, item.RefineState, item.ItemSlot);
        }
        w.WriteUInt16((ushort)detail.Options.Count);
        foreach (var option in detail.Options)
        {
            w.WriteInt64(option.ItemSeq);
            w.WriteUInt64(option.ItemUid);
            WriteOption(w, option.OptionType, option.OptionIndex, option.OptionValue, option.MixedItem);
        }
        return w.ToArray();
    }

    public static PostDetail DecodeDetailResult(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var uid = r.ReadUInt32();
        var content = r.ReadNulTerminated(Text);
        var money = r.ReadInt32();
        var count = r.ReadUInt16();
        var items = new List<PostItemRow>(count);
        for (var i = 0; i < count; i++)
        {
            var seq = r.ReadInt64();
            var rec = ReadItemRecord(ref r);
            items.Add(new PostItemRow(seq, rec.Uid, checked((int)rec.Index), rec.Class, (short)rec.Attr, rec.RefineType, rec.RefineLevel, rec.RefineState, rec.Slot));
        }
        var optionCount = r.ReadUInt16();
        var options = new List<PostItemOption>(optionCount);
        for (var i = 0; i < optionCount; i++)
        {
            var seq = r.ReadInt64();
            var itemUid = r.ReadUInt64();
            var option = ReadOption(ref r);
            options.Add(new PostItemOption(seq, itemUid, option.Type, option.Index, option.Value, option.Mixed));
        }
        return new PostDetail(uid, content, money, items, options);
    }

    public static byte[] EncodeGiftDetail(GiftDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        var w = new PacketWriter(32 + detail.Items.Count * 32);
        w.WriteUInt32(detail.PostUid);
        w.WriteNulTerminated(detail.Content, Text);
        w.WriteInt16((short)detail.Items.Count);
        foreach (var item in detail.Items)
        {
            w.WriteInt64(item.ItemSeq);
            WriteItemRecord(w, item.ItemClass, (uint)item.ItemIndex, 0, (ushort)item.ItemAttr, 0, 0, 0, 0);
            w.WriteByte(item.ItemFlag);
            w.WriteUInt32((uint)item.AddMinute);
        }
        return w.ToArray();
    }

    public static GiftDetail DecodeGiftDetail(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        var uid = r.ReadUInt32();
        var content = r.ReadNulTerminated(Text);
        var count = r.ReadInt16();
        var items = new List<GiftDetailItem>(Math.Max((int)count, 0));
        for (var i = 0; i < count; i++)
        {
            var seq = r.ReadInt64();
            var rec = ReadItemRecord(ref r);
            var flag = r.ReadByte();
            var minute = checked((int)r.ReadUInt32());
            items.Add(new GiftDetailItem(seq, checked((int)rec.Index), rec.Class, (short)rec.Attr, minute, flag));
        }
        return new GiftDetail(uid, content, items);
    }

    public static byte[] EncodeDeleted(PostListRow? next)
    {
        var w = new PacketWriter(72);
        w.WriteByte(next is null ? (byte)0 : (byte)1);
        if (next is not null) WriteRow(w, next);
        return w.ToArray();
    }

    public static PostListRow? DecodeDeleted(ReadOnlySpan<byte> body)
    {
        var r = new PacketReader(body);
        return r.ReadByte() == 1 ? ReadRow(ref r) : null;
    }

    public static long ToFileTime(DateTime time)
    {
        var utc = time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : time;
        return utc.Ticks - FileTimeEpochTicks;
    }

    public static DateTime FromFileTime(long fileTime) => new(fileTime + FileTimeEpochTicks, DateTimeKind.Utc);

    private static MasterItemInfo SendInfo(PostSendItem item) => new(
        item.Remaining > 0 ? MasterItemOp.Update : MasterItemOp.Delete, item.ItemClass, item.ItemIndex, item.ItemUid, item.Remaining,
        item.RefineType, item.RefineLevel, item.RefineState, item.ItemSlot);

    private static void WriteReceivedInfo(PacketWriter w, MasterItemOp op, byte itemClass, uint index, ulong uid, ushort attr, byte refineType, byte refineLevel,
        byte refineState, byte slot, IReadOnlyList<PostItemOption> options, long seq)
    {
        w.WriteByte((byte)op);
        WriteItemRecord(w, itemClass, index, uid, attr, refineType, refineLevel, refineState, slot);
        if (op is MasterItemOp.Insert or MasterItemOp.InsertWithExtra && itemClass != MasterItemInfo.ConsumableClass)
        {
            w.WriteByte((byte)options.Count);
            foreach (var option in options) WriteOption(w, option.OptionType, option.OptionIndex, option.OptionValue, option.MixedItem);
        }
        w.WriteInt64(seq);
    }

    private static void WriteReceiveStruct(PacketWriter w, byte kind, byte state, uint postUid, uint account, ulong charUid, int level, string name, string title, string content, int tax, int money)
    {
        w.WriteUInt64(account);
        w.WriteUInt64(charUid);
        w.WriteUInt16((ushort)Math.Clamp(level, 0, ushort.MaxValue));
        w.WriteUInt32(postUid);
        w.WriteByte(kind);
        w.WriteByte(state);
        WriteField(w, name, NameField);
        WriteField(w, title, TitleField);
        WriteField(w, content, ContentField);
        w.WriteInt32(tax);
        w.WriteInt32(money);
    }

    private static (uint AccountId, int Level, uint PostUid, byte State, string Name, string Title, string Content, int Tax, int Money) ReadReceiveStruct(ref PacketReader r)
    {
        var account = checked((uint)r.ReadUInt64());
        r.ReadUInt64();
        var level = r.ReadUInt16();
        var postUid = r.ReadUInt32();
        r.ReadByte();
        var state = r.ReadByte();
        var name = ReadField(ref r, NameField);
        var title = ReadField(ref r, TitleField);
        var content = ReadField(ref r, ContentField);
        var tax = r.ReadInt32();
        var money = r.ReadInt32();
        return (account, level, postUid, state, name, title, content, tax, money);
    }

    private static void WriteField(PacketWriter w, string value, int size)
    {
        ArgumentNullException.ThrowIfNull(value);
        var bytes = Text.GetBytes(value);
        if (bytes.Length >= size)
        {
            throw new ArgumentException($"text needs {bytes.Length} bytes, the field holds {size - 1}", nameof(value));
        }
        w.WriteBytes(bytes);
        w.WriteZero(size - bytes.Length);
    }

    private static string ReadField(ref PacketReader r, int size)
    {
        var raw = r.ReadBytes(size);
        var length = Array.IndexOf(raw, (byte)0);
        return Text.GetString(raw, 0, length < 0 ? size : length);
    }

    private static void WriteItemRecord(PacketWriter w, byte itemClass, uint index, ulong uid, ushort attr, byte refineType, byte refineLevel, byte refineState, byte slot)
    {
        w.WriteByte(itemClass);
        if (!MasterItemInfo.IsKnownClass(itemClass)) return;
        w.WriteUInt32(index);
        w.WriteUInt64(uid);
        w.WriteUInt16(attr);
        if (itemClass == MasterItemInfo.ConsumableClass) return;
        w.WriteByte(refineType);
        w.WriteByte(refineLevel);
        w.WriteByte(refineState);
        w.WriteByte(slot);
    }

    private static (byte Class, uint Index, ulong Uid, ushort Attr, byte RefineType, byte RefineLevel, byte RefineState, byte Slot) ReadItemRecord(ref PacketReader r)
    {
        var itemClass = r.ReadByte();
        if (!MasterItemInfo.IsKnownClass(itemClass)) return (itemClass, 0, 0, 0, 0, 0, 0, 0);
        var index = r.ReadUInt32();
        var uid = r.ReadUInt64();
        var attr = r.ReadUInt16();
        if (itemClass == MasterItemInfo.ConsumableClass) return (itemClass, index, uid, attr, 0, 0, 0, 0);
        return (itemClass, index, uid, attr, r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
    }

    private static void WriteOption(PacketWriter w, byte type, ushort index, short value, uint mixed)
    {
        w.WriteByte(type);
        w.WriteUInt16(index);
        w.WriteInt16(value);
        w.WriteUInt32(mixed);
    }

    private static (byte Type, ushort Index, short Value, uint Mixed) ReadOption(ref PacketReader r) =>
        (r.ReadByte(), r.ReadUInt16(), r.ReadInt16(), r.ReadUInt32());

    private static void WriteRow(PacketWriter w, PostListRow row)
    {
        w.WriteByte(row.PostType);
        w.WriteByte(row.PostSubType);
        w.WriteInt64(row.DateSeq);
        w.WriteUInt32(row.PostUid);
        w.WriteByte(row.PostState);
        w.WriteByte(row.UserType);
        w.WriteInt64(ToFileTime(row.ReturnDate));
        w.WriteInt64(ToFileTime(row.OccurDate));
        w.WriteNulTerminated(row.CharName, Text);
        w.WriteNulTerminated(row.Title, Text);
    }

    private static PostListRow ReadRow(ref PacketReader r)
    {
        var type = r.ReadByte();
        var sub = r.ReadByte();
        var seq = r.ReadInt64();
        var uid = r.ReadUInt32();
        var state = r.ReadByte();
        var userType = r.ReadByte();
        var returnDate = FromFileTime(r.ReadInt64());
        var occurDate = FromFileTime(r.ReadInt64());
        var name = r.ReadNulTerminated(Text);
        var title = r.ReadNulTerminated(Text);
        return new PostListRow(seq, uid, type, sub, state, userType, name, title, occurDate, returnDate);
    }
}
