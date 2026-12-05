using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KKChat;

internal record Person(ulong Id, string Name, byte Color);
internal record Message(long Sequence, long Time, bool System, Person Actor, string Text, Highlight[] Highlights = null);
internal readonly record struct Highlight(int Start, int Length, bool Money);
internal record Currency(string Display);
internal record Snapshot(Guid Session, long Watermark, int Limit, int TextLimit, Person[] People, Message[] History);

internal static class Rules
{
    internal static readonly string[] Palette = {
        "FFA726", "FF6868", "64B5F6", "BD91FF", "81C784", "FFD54F", "F482B9", "4DD0E1"
    };

    // Count Unicode scalars. Reject ill-formed UTF-16 before encoding.
    internal static string Clean(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit * 2) return null;
        var output = new StringBuilder();
        int count = 0;
        for (int i = 0; i < value.Length;)
        {
            if (!Rune.TryGetRuneAt(value, i, out var rune) || ++count > limit) return null;
            i += rune.Utf16SequenceLength;
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                output.Append(' ');
            else if (category != UnicodeCategory.Format || rune.Value == 0x200D)
                output.Append(rune.ToString());
        }
        var clean = output.ToString().Trim();
        return clean.Length > 0 ? clean : null;
    }

    internal static string Literal(string value) => value.Replace("<", "<noparse><</noparse>");
    internal static string Markup(Message item)
    {
        var p = item.Actor;
        string name = p == null ? "" : $"<color=#{Palette[p.Color]}>{Literal(p.Name)}</color>";
        if (!item.System) return name + ": " + Literal(item.Text);
        var output = new StringBuilder("<color=#A9ADB2>[S]</color> ");
        if (p != null) output.Append(name).Append(' ');
        int cursor = 0;
        foreach (var span in item.Highlights ?? Array.Empty<Highlight>())
        {
            output.Append(Literal(item.Text.Substring(cursor, span.Start - cursor)));
            output.Append(span.Money ? "<color=#81D996>" : "<color=#FFAB52>");
            output.Append(Literal(item.Text.Substring(span.Start, span.Length))).Append("</color>");
            cursor = span.Start + span.Length;
        }
        return output.Append(Literal(item.Text.Substring(cursor))).ToString();
    }
    internal static string LimitDraft(string text, int max)
    {
        if (text.Length <= max) return text;
        int end = 0, count = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (++count > max) break;
            end += rune.Utf16SequenceLength;
        }
        return end < text.Length ? text.Substring(0, end) : text;
    }
    internal static bool Significant(float amount, float? worth, decimal minimum, decimal fraction)
    {
        if (!worth.HasValue || !float.IsFinite(worth.Value) || !float.IsFinite(amount) || amount <= 0) return false;
        // Widen before multiplication. Decimal represents the configured percentage exactly at normal game values.
        if (Math.Abs((double)worth.Value) >= (double)decimal.MaxValue || amount >= (double)decimal.MaxValue)
            return (double)amount >= Math.Max((double)minimum, (double)worth.Value * (double)fraction);
        return (decimal)amount >= Math.Max(minimum, (decimal)worth.Value * fraction);
    }

    internal static float Alpha(double age, float hold, float fade) =>
        age <= hold ? 1f : fade <= 0 ? 0f : Math.Clamp(1f - (float)((age - hold) / fade), 0f, 1f);
}

internal sealed class Authority
{
    internal readonly Guid Id = Guid.NewGuid();
    internal readonly int Limit, TextLimit;
    internal long Sequence { get; private set; }
    readonly Dictionary<ulong, Person> people = new();
    readonly Dictionary<ulong, Queue<double>> sends = new();
    readonly Queue<Message> history = new();
    readonly int burst;
    readonly double window;
    internal event Action<Message> Published;

    internal Authority(int limit, int textLimit, int burst, double window)
    {
        Limit = Math.Clamp(limit, 1, 250);
        TextLimit = Math.Clamp(textLimit, 1, 256);
        this.burst = Math.Clamp(burst, 1, 60);
        this.window = Math.Clamp(window, 0.25, 120);
    }

    internal Person Identify(ulong id, string name)
    {
        string safe = Rules.Clean(name, 80) ?? "Player";
        byte color = people.TryGetValue(id, out var previous) ? previous.Color : (byte)(people.Count % Rules.Palette.Length);
        return people[id] = new Person(id, safe, color);
    }

    internal bool Submit(Person connected, string text, double now) => Submit(connected, text, now, out _);
    internal bool Submit(Person connected, string text, double now, out int retryMs)
    {
        retryMs = 0;
        if (connected == null || !people.TryGetValue(connected.Id, out var current)) return false;
        string clean = Rules.Clean(text, TextLimit);
        if (clean == null) return false;
        if (!sends.TryGetValue(current.Id, out var times)) sends[current.Id] = times = new();
        while (times.Count > 0 && now - times.Peek() >= window) times.Dequeue();
        if (times.Count >= burst)
        {
            retryMs = Math.Max(1, (int)Math.Ceiling((times.Peek() + window - now) * 1000));
            return false;
        }
        times.Enqueue(now);
        Publish(current, clean, false);
        return true;
    }

    internal void Activity(Person actor, string text) => Publish(actor, text, true);
    // Economic templates interpolate only native currency values and NPC or shop names.
    // Record their positions before rendering so duplicate words and punctuation stay literal.
    internal void EconomicActivity(Person actor, FormattableString template)
    {
        var body = new StringBuilder();
        var spans = new List<Highlight>();
        int cursor = 0;
        foreach (Match slot in Regex.Matches(template.Format, @"\{(\d+)\}"))
        {
            body.Append(template.Format, cursor, slot.Index - cursor);
            var value = template.GetArgument(int.Parse(slot.Groups[1].Value, CultureInfo.InvariantCulture));
            string literal = value is Currency money ? money.Display : (string)value;
            spans.Add(new(body.Length, literal.Length, value is Currency));
            body.Append(literal);
            cursor = slot.Index + slot.Length;
        }
        body.Append(template.Format, cursor, template.Format.Length - cursor);
        Publish(actor, body.ToString(), true, spans.ToArray());
    }
    void Publish(Person actor, string text, bool system, Highlight[] highlights = null)
    {
        var item = new Message(++Sequence, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), system, actor, text, highlights);
        if (history.Count == Limit) history.Dequeue();
        history.Enqueue(item);
        Published?.Invoke(item);
    }

    internal Snapshot Snapshot() => new(Id, Sequence, Limit, TextLimit, people.Values.ToArray(), history.ToArray());
}

// Only mutate from the Unity update loop (including synchronous native hooks).
internal sealed class Replica
{
    internal Guid Session { get; private set; }
    internal long Sequence { get; private set; }
    internal int Limit { get; private set; } = 250;
    internal int TextLimit { get; private set; } = 256;
    internal readonly Dictionary<ulong, Person> People = new();
    internal readonly List<(Message Message, double Arrived)> Rows = new();
    internal int Revision { get; private set; }

    internal void Install(Snapshot snapshot)
    {
        if (Session == snapshot.Session && snapshot.Watermark <= Sequence) return;
        Rows.Clear();
        People.Clear();
        Session = snapshot.Session;
        Sequence = snapshot.Watermark;
        Limit = snapshot.Limit;
        TextLimit = snapshot.TextLimit;
        foreach (var p in snapshot.People) People[p.Id] = p;
        foreach (var m in snapshot.History) Rows.Add((m, double.NegativeInfinity));
        Revision++;
    }

    // A gap triggers a fresh reliable snapshot. Duplicates never become fresh notifications.
    internal bool Receive(Guid session, Message item, double now)
    {
        if (Session == Guid.Empty || session != Session) return false;
        if (item.Sequence <= Sequence) return true;
        if (item.Sequence != Sequence + 1) return false;
        if (Rows.Count >= Limit) Rows.RemoveAt(0);
        Rows.Add((item, now));
        if (item.Actor != null) People[item.Actor.Id] = item.Actor;
        Sequence = item.Sequence;
        Revision++;
        return true;
    }
}

