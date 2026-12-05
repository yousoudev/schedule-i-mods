using System;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;

namespace KKChat;

internal static class Settings
{
    internal static bool Enabled, Joins, Leaves, Debt, Orders, Sales, Purchases, Debug;
    internal static int History, Length, Burst, Lines;
    internal static float Window, Hold, Fade, Opacity, Width;
    internal static decimal Minimum, Fraction;

    internal static void Load()
    {
        var host = MelonPreferences.CreateCategory("KKChat_Host");
        var local = MelonPreferences.CreateCategory("KKChat_Local");
        // One loader-managed file per category avoids writes clobbering each other.
        host.SetFilePath(Path.Combine(MelonEnvironment.UserDataDirectory, "KKChat.Host.cfg"));
        local.SetFilePath(Path.Combine(MelonEnvironment.UserDataDirectory, "KKChat.Local.cfg"));
        static T Get<T>(MelonPreferences_Category c, string key, T value) =>
            c.CreateEntry<T>(key, value).Value;
        static float Number(MelonPreferences_Category c, string key, float def, float min, float max)
        {
            float value = Get(c, key, def);
            return float.IsFinite(value) ? Math.Clamp(value, min, max) : def;
        }
        History = Math.Clamp(Get(host, "MaxHistoryMessages", 250), 1, 250);
        Length = Math.Clamp(Get(host, "MaxMessageLength", 256), 1, 256);
        Burst = Math.Clamp(Get(host, "RateLimitMessages", 6), 1, 60);
        Window = Number(host, "RateLimitWindowSeconds", 5, .25f, 120);
        Minimum = (decimal)Number(host, "MinimumSignificantTransaction", 100, 0, 1e12f);
        Fraction = (decimal)Number(host, "SignificantTransactionNetWorthPercentage", .05f, 0, 1);
        Joins = Get(host, "AnnouncePlayerJoins", true);
        Leaves = Get(host, "AnnouncePlayerLeaves", true);
        Debt = Get(host, "AnnounceSupplierPayments", true);
        Orders = Get(host, "AnnounceSupplierOrders", true);
        Sales = Get(host, "AnnounceSignificantSales", true);
        Purchases = Get(host, "AnnounceSignificantPurchases", true);
        Enabled = Get(local, "Enabled", true);
        Lines = Math.Clamp(Get(local, "MaxVisibleLines", 8), 1, 16);
        Hold = Number(local, "MessageVisibleSeconds", 5, 0, 60);
        Fade = Number(local, "MessageFadeSeconds", 1, 0, 10);
        Opacity = Number(local, "BackgroundOpacity", .30f, 0, 1);
        Width = Number(local, "ChatWidthScreenFraction", .25f, .15f, .5f);
        Debug = Get(local, "DebugLogging", false);
        host.SaveToFile(false);
        local.SaveToFile(false);
    }
}
