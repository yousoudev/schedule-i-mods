using System;
using MelonLoader;

namespace S1DealerTracker;

internal static class Settings
{
    internal static MelonPreferences_Entry<bool> Enabled, HideEmpty;
    internal static MelonPreferences_Entry<float> Scale, OffsetX, OffsetY, Opacity;

    internal static void Load()
    {
        var c = MelonPreferences.CreateCategory("S1DealerTracker");
        Enabled = c.CreateEntry("Enabled", true);
        Scale = c.CreateEntry("Scale", 1f);
        OffsetX = c.CreateEntry("OffsetX", 0f);
        OffsetY = c.CreateEntry("OffsetY", 0f);
        Opacity = c.CreateEntry("BackgroundOpacity", .38f);
        HideEmpty = c.CreateEntry("HideEmptyDealers", false);
    }

    internal static float Number(MelonPreferences_Entry<float> entry, float fallback, float min, float max) =>
        float.IsFinite(entry.Value) ? Math.Clamp(entry.Value, min, max) : fallback;
}
