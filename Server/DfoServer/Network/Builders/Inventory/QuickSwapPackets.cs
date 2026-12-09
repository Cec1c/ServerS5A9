using System.Buffers.Binary;
using System.Security.Cryptography;
using DfoServer.Game.Inventory;
using DfoServer.Game.Inventory.Models;

namespace DfoServer.Network.Builders.Inventory;

internal static class QuickSwapPackets
{
    // 按95物品行生成跨容器的指纹。时装的Value是剩余时间投影，宠物的Value保留实例序号。
    static string Fingerprint(InventoryItem item)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var core = item.Core with
        {
            Durability = item.Avatar is null ? (ushort)0 : item.Core.Durability,
            Value = item.Avatar is null ? item.Core.Value : 0,
            EquipmentLockId = 0,
            SortLockFlag = 0
        };
        ItemListProtocolWriter.Write(writer, 0, core);
        if (item.Avatar is { } avatar)
        {
            ItemListProtocolWriter.WriteAvatarSockets(writer, avatar);
            ItemListProtocolWriter.WriteAvatarColors(writer, avatar);
        }
        return Convert.ToHexString(SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length)));
    }

    public static QuickSwapItem[] Capture(InventorySnapshot inventory, long now) =>
        inventory.Items.Where(item => item.Position.List == InventoryListType.Equipment &&
                QuickSwapProfile.Parts.Contains(item.Position.Index) && !item.IsExpired(now))
            .OrderBy(item => item.Position.Index)
            .Select(item => new QuickSwapItem(item.Position.Index, item.Core.ItemId, Fingerprint(item))).ToArray();

    public static byte[] Reply(QuickSwapRequest req, ushort character, QuickSwapProfile[] profiles,
        InventorySnapshot inventory, long now, bool canSave)
    {
        byte[] b = new byte[512];
        "CFR1"u8.CopyTo(b);
        void U16(int at, int n) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), checked((ushort)n));
        void U32(int at, uint n) => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), n);
        U16(4, 2);
        b[6] = req.Action;
        b[7] = req.Profile;
        U32(8, req.Sequence);
        U32(12, req.Epoch);
        U32(16, character);
        U16(22, (int)(req.Argument & 0xffff));
        var selected = profiles[req.Profile].Items;
        if (req.Action == 2 && req.Argument < selected.Length)
        {
            var wanted = selected[req.Argument];
            var (status, found) = Resolve(wanted, inventory, now);
            U16(20, status);
            U16(24, (int)(found?.Position.List ?? 0));
            U16(26, found?.Position.Index ?? 0);
            U16(28, wanted.Part);
            U32(32, (uint)wanted.ItemId);
        }
        else if (req.Action == 2 || req.Action == 1 && !canSave) U16(20, 2);
        for (int i = 0; i < profiles.Length; ++i)
        {
            U16(36 + 2 * i, profiles[i].Items.Length);
            U32(384 + 4 * i, profiles[i].Key);
        }
        foreach (var item in selected)
            U32(256 + 4 * QuickSwapProfile.Parts.IndexOf(item.Part), checked((uint)item.ItemId));
        return b;
    }

    // 复用90的本人身份和副本字段。正式副本尝试号跨房间保持不变。
    public static void WriteActor(byte[] body, DfoServer.Game.Characters.Character c, long? attempt)
    {
        if (attempt.HasValue)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(142), 2);
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(236), unchecked((uint)attempt.Value) & 0x7fffffffu);
        }
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(144), c.Level);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(148), c.Job);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(152), (uint)c.GrowType & 15);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(156), (uint)c.GrowType >> 4);
        System.Text.Encoding.Unicode.GetBytes(c.Name.AsSpan(0, Math.Min(31, c.Name.Length)), body.AsSpan(160, 64));
    }

    static (int Status, InventoryItem? Item) Resolve(QuickSwapItem wanted, InventorySnapshot inventory, long now)
    {
        bool Matches(InventoryItem item) => item.Core.ItemId == wanted.ItemId &&
            !item.IsExpired(now) && Fingerprint(item) == wanted.Fingerprint;
        var worn = inventory.Find(new(InventoryListType.Equipment, wanted.Part));
        if (worn is not null && Matches(worn)) return (0, worn);
        InventoryItem? found = null;
        foreach (var item in inventory.Items)
        {
            if (item.Position.List is not (InventoryListType.Main or InventoryListType.Avatar or InventoryListType.Pet or InventoryListType.GuildMedal)
                || item.Position.Index < 0 || !Matches(item)) continue;
            if (found is not null) return (4, null);
            found = item;
        }
        return found is null ? (3, null) : (1, found);
    }
}
