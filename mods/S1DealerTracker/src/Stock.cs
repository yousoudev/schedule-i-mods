using System;
using System.Collections.Generic;

namespace S1DealerTracker;

internal readonly record struct ProductCount(string Id, long Units);

internal sealed class Stock
{
    readonly Dictionary<string, long> counts = new(StringComparer.Ordinal);
    internal readonly List<ProductCount> Products = new();
    internal long Total { get; private set; }

    internal void Clear()
    {
        counts.Clear();
        Products.Clear();
        Total = 0;
    }

    internal void Add(string id, int packages, int unitsPerPackage)
    {
        if (string.IsNullOrEmpty(id) || packages <= 0 || unitsPerPackage <= 0) return;
        long units = (long)packages * unitsPerPackage;
        counts.TryGetValue(id, out long current);
        counts[id] = current + units;
        Total += units;
    }

    internal void Finish()
    {
        Products.Clear();
        foreach (var entry in counts) Products.Add(new ProductCount(entry.Key, entry.Value));
        Products.Sort((a, b) => Compare(a.Units, a.Id, b.Units, b.Id));
    }

    internal static int Compare(long a, string idA, long b, string idB)
    {
        int byUnits = a.CompareTo(b);
        return byUnits != 0 ? byUnits : StringComparer.Ordinal.Compare(idA, idB);
    }

    internal bool SameAs(Stock other)
    {
        if (Total != other.Total || Products.Count != other.Products.Count) return false;
        for (int i = 0; i < Products.Count; i++)
            if (Products[i] != other.Products[i]) return false;
        return true;
    }
}
