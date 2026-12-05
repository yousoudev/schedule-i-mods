using System;
using System.IO;
using System.Text;

namespace KKChat;

internal enum Kind : byte { Hello, Snapshot, Submit, Live, Incompatible, Identity, Offer, SendResult }
internal record Packet(Kind Kind, Guid Nonce, Guid Session = default, string Text = null,
    Snapshot Snapshot = null, Message Message = null, Person Person = null, uint Request = 0, int RetryMs = 0);

internal static class Wire
{
    const uint Magic = 0x48434B4B;
    internal const byte Version = 2;
    internal const int MaxRequest = 1068;
    internal const int Maximum = 512 * 1024;
    static readonly UTF8Encoding Utf8 = new(false, true);

    internal static byte[] Write(Packet packet)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Utf8);
        w.Write(Magic); w.Write(Version); w.Write((byte)packet.Kind);
        w.Write(packet.Nonce.ToByteArray()); w.Write(packet.Session.ToByteArray());
        switch (packet.Kind)
        {
            case Kind.Submit: w.Write(packet.Request); Put(w, packet.Text); break;
            case Kind.SendResult: w.Write(packet.Request); w.Write(packet.RetryMs); break;
            case Kind.Live: Put(w, packet.Message); break;
            case Kind.Identity: Put(w, packet.Person); break;
            case Kind.Snapshot:
                var s = packet.Snapshot;
                w.Write(s.Watermark); w.Write((ushort)s.Limit); w.Write((ushort)s.TextLimit);
                w.Write((ushort)s.People.Length);
                foreach (var p in s.People) Put(w, p);
                w.Write((ushort)s.History.Length);
                foreach (var m in s.History) Put(w, m);
                break;
        }
        if (stream.Length > Maximum) throw new InvalidDataException("Snapshot exceeds channel capacity.");
        return stream.ToArray();
    }

    // Parse only traffic appropriate to the receiving role, with bounds before allocation.
    internal static Packet Read(byte[] bytes, bool server)
    {
        if (bytes == null || bytes.Length < 38 || bytes.Length > (server ? MaxRequest : Maximum)) return null;
        try
        {
            using var stream = new MemoryStream(bytes, false);
            using var r = new BinaryReader(stream, Utf8);
            if (r.ReadUInt32() != Magic) return null;
            var version = r.ReadByte();
            var kind = (Kind)r.ReadByte();
            var nonce = new Guid(r.ReadBytes(16));
            var session = new Guid(r.ReadBytes(16));
            if (nonce == Guid.Empty) return null;
            if (version != Version) return new(Kind.Incompatible, nonce);
            Packet packet = kind switch
            {
                Kind.Hello when server => new(kind, nonce),
                Kind.Offer when !server => new(kind, nonce),
                Kind.Submit when server => new(kind, nonce, session, Request: r.ReadUInt32(), Text: String(r, 1024)),
                Kind.SendResult when !server => new(kind, nonce, session, Request: r.ReadUInt32(), RetryMs: r.ReadInt32()),
                Kind.Snapshot when !server => new(kind, nonce, session, Snapshot: GetSnapshot(r, session)),
                Kind.Live when !server => new(kind, nonce, session, Message: GetMessage(r)),
                Kind.Identity when !server => new(kind, nonce, session, Person: GetPerson(r)),
                Kind.Incompatible when !server => new(kind, nonce),
                _ => null
            };
            return stream.Position == stream.Length && packet?.RetryMs is >= -1 and <= 120000 ? packet : null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException) { return null; }
    }

    static void Put(BinaryWriter w, string text)
    {
        var bytes = Utf8.GetBytes(text);
        w.Write(checked((ushort)bytes.Length)); w.Write(bytes);
    }
    static string String(BinaryReader r, int max)
    {
        int length = r.ReadUInt16();
        if (length > max || length > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException();
        return Utf8.GetString(r.ReadBytes(length));
    }
    static void Put(BinaryWriter w, Person p) { w.Write(p.Id); Put(w, p.Name); w.Write(p.Color); }
    static Person GetPerson(BinaryReader r)
    {
        var p = new Person(r.ReadUInt64(), String(r, 320), r.ReadByte());
        if (p.Id == 0 || p.Color >= Rules.Palette.Length || Rules.Clean(p.Name, 80) != p.Name) throw new InvalidDataException();
        return p;
    }
    static void Put(BinaryWriter w, Message m)
    {
        w.Write(m.Sequence); w.Write(m.Time); w.Write(m.System); w.Write(m.Actor != null);
        if (m.Actor != null) Put(w, m.Actor);
        Put(w, m.Text);
        if (!m.System) return;
        var spans = m.Highlights ?? Array.Empty<Highlight>();
        w.Write((byte)spans.Length);
        foreach (var span in spans) { w.Write((ushort)span.Start); w.Write((ushort)span.Length); w.Write(span.Money); }
    }
    static Message GetMessage(BinaryReader r)
    {
        long seq = r.ReadInt64(), time = r.ReadInt64();
        bool system = r.ReadBoolean();
        var actor = r.ReadBoolean() ? GetPerson(r) : null;
        string text = String(r, 2048);
        if (seq < 1 || (!system && actor == null) || Rules.Clean(text, system ? 512 : 256) != text) throw new InvalidDataException();
        int count = system ? r.ReadByte() : 0;
        if (count > 8) throw new InvalidDataException();
        Highlight[] spans = count > 0 ? new Highlight[count] : null;
        int end = 0;
        for (int i = 0; i < count; i++)
        {
            int start = r.ReadUInt16(), length = r.ReadUInt16();
            if (start < end || length == 0 || start + length > text.Length) throw new InvalidDataException();
            spans[i] = new(start, length, r.ReadBoolean());
            end = start + length;
        }
        return new(seq, time, system, actor, text, spans);
    }
    static Snapshot GetSnapshot(BinaryReader r, Guid session)
    {
        long mark = r.ReadInt64();
        int limit = r.ReadUInt16(), chars = r.ReadUInt16(), count = r.ReadUInt16();
        if (session == Guid.Empty || mark < 0 || limit is < 1 or > 250 || chars is < 1 or > 256 || count > 4096)
            throw new InvalidDataException();
        var people = new Person[count];
        for (int i = 0; i < count; i++) people[i] = GetPerson(r);
        int historyCount = r.ReadUInt16();
        if (historyCount != Math.Min(mark, limit)) throw new InvalidDataException();
        var history = new Message[historyCount];
        for (int i = 0; i < historyCount; i++)
        {
            history[i] = GetMessage(r);
            if (history[i].Sequence != mark - historyCount + i + 1) throw new InvalidDataException();
        }
        return new(session, mark, limit, chars, people, history);
    }
}


