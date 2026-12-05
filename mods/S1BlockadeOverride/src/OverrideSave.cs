using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace S1BlockadeOverride;

internal static class OverrideSave
{
    const string Field = "S1BlockadeOverride";

    // The game writes this object and ElapsedDays in the same Time.json snapshot.
    internal static string Append(string json, int day, IEnumerable<string> locations)
    {
        if (JsonNode.Parse(json) is not JsonObject time || time["ElapsedDays"] is not JsonValue elapsed ||
            !elapsed.TryGetValue<int>(out var stored) || stored != day) return json;
        var names = new JsonArray();
        foreach (var location in locations) names.Add(location);
        time[Field] = new JsonObject { ["Day"] = day, ["Locations"] = names };
        return time.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    internal static IEnumerable<string> Read(string json, int day)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("ElapsedDays", out var elapsed) || !MatchesDay(elapsed, day) ||
            !root.TryGetProperty(Field, out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("Day", out var stored) || !MatchesDay(stored, day) ||
            !data.TryGetProperty("Locations", out var names) || names.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var name in names.EnumerateArray())
            if (name.ValueKind == JsonValueKind.String) yield return name.GetString();
    }

    static bool MatchesDay(JsonElement value, int day) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var stored) && stored == day;
}
