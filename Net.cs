using System.Buffers.Binary;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace Sts2CommWheel;

// These are deliberately NOT INetMessage types, so only the players who want this mod need it.
//
// The game numbers every INetMessage type it finds, and each player's numbers have to match, so a
// message type from an optional mod would clash with another player's optional mods. Our packets
// stay out of that list: they go straight to the transport with their own header, and
// PacketPatches takes them out before the game looks at them. Players without the mod are never
// sent one (see Comm).
//
// Every message starts with from and target, because the host reads those to pass it on.

/// <summary>Packs our messages: header, kind, then the message itself.</summary>
internal static class Wire
{
    /// <summary>Raise this when a message changes shape. Players on different numbers don't talk.</summary>
    internal const byte Protocol = 1;

    // The first byte is where the game puts its message number; it has nowhere near 255 of them.
    private static readonly byte[] Magic = { 0xFF, (byte)'S', (byte)'C', (byte)'W' };

    private static readonly Type[] Kinds =
    {
        typeof(CommHelloMessage), typeof(CommSayMessage), typeof(CommAskMessage), typeof(CommAnswerMessage),
    };

    internal static bool IsOurs(byte[] packet) => packet.AsSpan().StartsWith(Magic);

    internal static byte[] Pack<T>(T message) where T : struct, IPacketSerializable
    {
        var writer = new PacketWriter { WarnOnGrow = false };
        writer.WriteBytes(Magic, Magic.Length);
        writer.WriteByte(Protocol);
        writer.WriteByte((byte)Array.IndexOf(Kinds, typeof(T)));
        message.Serialize(writer);
        return writer.Buffer.AsSpan(0, writer.BytePosition).ToArray();
    }

    /// <summary>Null if it comes from a version of this mod that packs messages differently, or is broken.</summary>
    internal static IPacketSerializable? Unpack(byte[] packet, out ulong from, out ulong target)
    {
        from = target = 0;
        int head = Magic.Length;
        if (packet.Length < head + 18 || packet.Length > MaxPacket || packet[head] != Protocol || packet[head + 1] >= Kinds.Length) return null;
        from = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(head + 2));
        target = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(head + 10));

        var reader = new PacketReader();
        reader.Reset(packet);
        for (int i = 0; i < head + 2; i++) reader.ReadByte();
        var message = (IPacketSerializable)Activator.CreateInstance(Kinds[packet[head + 1]])!;
        message.Deserialize(reader);
        return message;
    }

    /// <summary>Ours are a few hundred bytes at most. Anything bigger isn't read at all.</summary>
    internal const int MaxPacket = 2048;
}

/// <summary>
/// Strings with a length the reader checks first. The game's own ReadString allocates whatever length a packet
/// claims, so 26 bytes could make the host allocate gigabytes before any check ran.
/// </summary>
internal static class Text
{
    internal const int MaxBytes = 1024;

    internal static void Write(PacketWriter writer, string? text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text ?? "");
        if (bytes.Length > MaxBytes) throw new InvalidOperationException("Comm Wheel text too long to send");
        writer.WriteUShort((ushort)bytes.Length);
        if (bytes.Length > 0) writer.WriteBytes(bytes, bytes.Length);
    }

    internal static string Read(PacketReader reader)
    {
        int n = reader.ReadUShort();
        if (n > MaxBytes) throw new InvalidDataException($"Comm Wheel text too long ({n} bytes)");
        if (n == 0) return "";
        var bytes = new byte[n];
        reader.ReadBytes(bytes, n);
        return System.Text.Encoding.UTF8.GetString(bytes);
    }
}

/// <summary>Takes our packets out before the game tries to read them as its own.</summary>
[HarmonyPatch]
internal static class PacketPatches
{
    private static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(NetHostGameService), nameof(NetHostGameService.OnPacketReceived)),
        AccessTools.Method(typeof(NetClientGameService), nameof(NetClientGameService.OnPacketReceived)),
    };

    [HarmonyPrefix]
    private static bool TakeOurs(INetGameService __instance, ulong senderId, byte[] packetBytes)
    {
        if (!Wire.IsOurs(packetBytes)) return true;
        Comm.OnPacket(__instance, senderId, packetBytes);
        return false;
    }
}

/// <summary>The host's "I have Comm Wheel": until a client hears it, it sends nothing.</summary>
public struct CommHelloMessage : IPacketSerializable
{
    public ulong from;
    public ulong target;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteULong(from);
        writer.WriteULong(target);
    }

    public void Deserialize(PacketReader reader)
    {
        from = reader.ReadULong();
        target = reader.ReadULong();
    }
}

/// <summary>Something a player said: a wheel slot, an auto message or a check's result.</summary>
public struct CommSayMessage : IPacketSerializable
{
    public ulong from;
    public ulong target;          // 0 = everyone
    public string text;           // already filled in by the sender; shown as plain text
    public byte icon;             // Icons index, 0 = none
    public bool auto;             // sent by the mod itself (a debuff on an enemy), not picked on the wheel
    public bool hurry;            // Hurry Up: in a fight the game's own ping went out with it
    public uint pointedCreature;  // combat id of the enemy pointed at, 0 = none
    public float pointedX;        // a point outside a fight, as a fraction of the screen; < 0 = none
    public float pointedY;

    /// <summary>
    /// A typed chat message: pointedX, which no version reads, carries the mark, so the bytes keep 0.1.0's shape and
    /// a 0.1.0 game relays and shows it as an ordinary message. The sender sets it; it only picks the typed limit, the
    /// "show what the others type" setting and the log rule, so leaving it off gains nothing a wheel message wouldn't have.
    /// </summary>
    internal const float TypedMark = -2f;
    internal readonly bool Typed => pointedX == TypedMark;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteULong(from);
        writer.WriteULong(target);
        Text.Write(writer, text);
        writer.WriteByte(icon);
        writer.WriteBool(auto);
        writer.WriteBool(hurry);
        writer.WriteUInt(pointedCreature);
        writer.WriteFloat(pointedX);
        writer.WriteFloat(pointedY);
    }

    public void Deserialize(PacketReader reader)
    {
        from = reader.ReadULong();
        target = reader.ReadULong();
        text = Text.Read(reader);
        icon = reader.ReadByte();
        auto = reader.ReadBool();
        hurry = reader.ReadBool();
        pointedCreature = reader.ReadUInt();
        pointedX = reader.ReadFloat();
        pointedY = reader.ReadFloat();
    }
}

/// <summary>A check's question to everyone: "how much damage can you do (to this enemy)?"</summary>
public struct CommAskMessage : IPacketSerializable
{
    public ulong from;
    public ulong target;
    public uint ask;              // the asker's number for this check
    public byte kind;             // Checks.Kind
    public uint pointedCreature;  // 0 = no target

    public void Serialize(PacketWriter writer)
    {
        writer.WriteULong(from);
        writer.WriteULong(target);
        writer.WriteUInt(ask);
        writer.WriteByte(kind);
        writer.WriteUInt(pointedCreature);
    }

    public void Deserialize(PacketReader reader)
    {
        from = reader.ReadULong();
        target = reader.ReadULong();
        ask = reader.ReadUInt();
        kind = reader.ReadByte();
        pointedCreature = reader.ReadUInt();
    }
}

/// <summary>One player's answer to a check, sent to the asker only.</summary>
public struct CommAnswerMessage : IPacketSerializable
{
    public ulong from;
    public ulong target;
    public uint ask;
    public int value;
    public bool about;            // the number leaves out draws, energy gain or random effects
    public bool known;            // false: this player couldn't work it out (not in the fight, say)

    public void Serialize(PacketWriter writer)
    {
        writer.WriteULong(from);
        writer.WriteULong(target);
        writer.WriteUInt(ask);
        writer.WriteInt(value);
        writer.WriteBool(about);
        writer.WriteBool(known);
    }

    public void Deserialize(PacketReader reader)
    {
        from = reader.ReadULong();
        target = reader.ReadULong();
        ask = reader.ReadUInt();
        value = reader.ReadInt();
        about = reader.ReadBool();
        known = reader.ReadBool();
    }
}
