using System;
using System.Linq;
using System.Text.Json.Nodes;
using S1BlockadeOverride;

static class SaveTests
{
    static void Check(bool passed, string description)
    {
        if (!passed) throw new Exception(description);
        Console.WriteLine("PASS " + description);
    }

    static void Main()
    {
        const string original = "{\"ElapsedDays\":12,\"TimeOfDay\":107,\"FromAnotherMod\":{\"v\":2}}";
        var names = new[] { "Docks", "Western" };
        string saved = OverrideSave.Append(original, 12, names);
        Check(OverrideSave.Read(saved, 12).SequenceEqual(names), "two locations round-trip independently");
        Check(!OverrideSave.Read(saved, 13).Any() && !OverrideSave.Read(saved, 19).Any(), "next day and same weekday one week later expire");
        Check(!OverrideSave.Read(original, 12).Any(), "existing save with no override");
        Check(OverrideSave.Append(original, 11, names) == original, "inconsistent day cannot be written");
        Check(JsonNode.Parse(saved)["FromAnotherMod"]["v"].GetValue<int>() == 2, "unrelated save data retained");
        var edited = JsonNode.Parse(saved);
        edited["S1BlockadeOverride"]["Day"] = 11;
        Check(!OverrideSave.Read(edited.ToJsonString(), 12).Any(), "stale record inside current save ignored");
        foreach (var bad in new[] { "null", "[]", "{\"ElapsedDays\":12,\"S1BlockadeOverride\":false}",
            "{\"ElapsedDays\":12,\"S1BlockadeOverride\":{\"Day\":\"12\",\"Locations\":[]}}" })
            Check(!OverrideSave.Read(bad, 12).Any(), "unsupported or malformed record ignored");
    }
}
