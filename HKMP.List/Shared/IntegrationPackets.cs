using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Hkmp.Networking.Packet;

namespace HKMP.List.Shared;

internal sealed class IntegrationMessage
{
    public string Session, Text, Id;
    public int Revision;
    public IntegrationRules Rules;
    public FunRules Fun;
    public TrailStyle Trail;
    public SpellChange Spell;
    public ushort Actor;
    public bool Monitor, Request, Approve, Accepted;
}

internal sealed class IntegrationPart : IPacketData
{
    private static int serial;
    internal const int Size = 512, Limit = 4;
    internal int Number;
    internal byte Index, Count;
    internal byte[] Data;
    public bool IsReliable => true;
    public bool DropReliableDataIfNewerExists => false;

    public void WriteData(IPacket packet)
    {
        packet.Write(ListProtocol.Version);
        packet.Write(Number);
        packet.Write(Index);
        packet.Write(Count);
        packet.Write((ushort)Data.Length);
        foreach (var b in Data) packet.Write(b);
    }

    public void ReadData(IPacket packet)
    {
        ListProtocol.EnsureVersion(packet);
        Number = packet.ReadInt();
        Index = packet.ReadByte();
        Count = packet.ReadByte();
        var length = packet.ReadUShort();
        if (Count > Limit || Index >= Count || length == 0 || length > Size)
            throw new InvalidDataException("Invalid List frame");
        Data = new byte[length];
        for (int i = 0; i < length; i++) Data[i] = packet.ReadByte();
    }

    internal static IEnumerable<IntegrationPart> Split(IntegrationMessage message)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(message, new JsonSerializerSettings {
            DefaultValueHandling = DefaultValueHandling.Include, NullValueHandling = NullValueHandling.Ignore
        }));
        int n = (bytes.Length + Size - 1) / Size;
        if (n > Limit) throw new InvalidDataException("Integration message too large");
        int id = Interlocked.Increment(ref serial);
        for (int i = 0; i < n; i++)
        {
            byte[] data = new byte[Math.Min(Size, bytes.Length - i * Size)];
            Buffer.BlockCopy(bytes, i * Size, data, 0, data.Length);
            yield return new IntegrationPart { Data = data, Count = (byte)n, Index = (byte)i, Number = id };
        }
    }
}

internal sealed class PartBuffer
{
    private readonly Dictionary<(int, int), (DateTime time, byte[][] parts)> pending = new();

    internal bool Expire()
    {
        var old = pending.Where(p => (DateTime.UtcNow - p.Value.time).TotalSeconds > 10).Select(p => p.Key).ToArray();
        foreach (var key in old) pending.Remove(key);
        return old.Length > 0;
    }

    internal IntegrationMessage Add(int kind, IntegrationPart part)
    {
        var key = (kind, part.Number);
        if (!pending.TryGetValue(key, out var entry))
        {
            if (pending.Count >= 8) { Expire(); if (pending.Count >= 8) return null; }
            pending[key] = entry = (DateTime.UtcNow, new byte[part.Count][]);
        }
        if (part.Count != entry.parts.Length) throw new InvalidDataException();
        entry.parts[part.Index] = part.Data;
        if (entry.parts.Any(x => x == null)) return null;
        pending.Remove(key);
        var message = JsonConvert.DeserializeObject<IntegrationMessage>(
            Encoding.UTF8.GetString(entry.parts.SelectMany(x => x).ToArray()),
            new JsonSerializerSettings { MaxDepth = 10, TypeNameHandling = TypeNameHandling.None, MetadataPropertyHandling = MetadataPropertyHandling.Ignore });
        if (message == null || message.Id?.Length > 48 || message.Text?.Length > 200 ||
            message.Session?.Length > 40)
            throw new InvalidDataException("Invalid integration data");
        message.Rules?.Validate();
        message.Fun?.Validate();
        if (message.Trail?.Valid == false || message.Spell?.Valid == false)
            throw new InvalidDataException("Invalid effect settings");
        return message;
    }
}
