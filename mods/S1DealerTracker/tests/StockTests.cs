using System;
using S1DealerTracker;

internal static class StockTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Main()
    {
        var stock = new Stock();
        Check(stock.Total == 0 && stock.Products.Count == 0, "empty dealer");
        stock.Add("mix-a", 3, 1);
        stock.Add("mix-a", 2, 5);
        stock.Add("mix-a", 1, 20);
        stock.Finish();
        Check(stock.Total == 33 && stock.Products.Count == 1 &&
            stock.Products[0] == new ProductCount("mix-a", 33), "three baggies, two jars and one brick");
        stock.Add("mix-b", 4, 1);
        stock.Add("mix-b", 1, 1);
        stock.Add("mix-c", 1, 5);
        stock.Add("empty", 0, 1);
        stock.Finish();
        Check(stock.Total == 43 && stock.Products.Count == 3, "stack and product identity");
        Check(stock.Products[0].Id == "mix-b" && stock.Products[1].Id == "mix-c" &&
            stock.Products[2].Id == "mix-a", "quantity and stable ID order");
        var next = new Stock();
        next.Add("mix-a", 33, 1);
        next.Add("mix-c", 1, 5);
        next.Add("mix-b", 1, 5);
        next.Finish();
        Check(stock.SameAs(next), "unchanged display across stack/packaging changes");
        next.Clear();
        next.Add("mix-c", int.MaxValue, 20);
        next.Finish();
        Check(next.Total == 42949672940L && !stock.SameAs(next), "large count");
        Check(Stock.Compare(0, "z", stock.Total, "a") < 0 && Stock.Compare(43, "a", 43, "b") < 0,
            "dealer ordering");
        next.Clear();
        next.Finish();
        Check(next.Products.Count == 0 && next.Total == 0, "last unit removed");
        Console.WriteLine("Passed stock aggregation, identity, ordering, 64-bit counts and removal.");
    }
}
