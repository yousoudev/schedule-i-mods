using System;
using System.IO;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Object = UnityEngine.Object;

namespace KKChat;

internal static class ChatFont
{
    static TMP_FontAsset cached;

    internal static TMP_FontAsset For(TMP_FontAsset source)
    {
        if (cached) return cached;
        if (!source) return null;
        cached = Object.Instantiate(source);
        cached.name = source.name + " (KKChat)";
        cached.hideFlags = HideFlags.HideAndDontSave;
        var fallbacks = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
        var originals = source.fallbackFontAssetTable;
        for (int i = 0; originals != null && i < originals.Count; i++) fallbacks.Add(originals[i]);
        string fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        foreach (string file in new[] { "seguiemj.ttf", "seguisym.ttf", "msyh.ttc", "malgun.ttf" })
        {
            string path = Path.Combine(fonts, file);
            if (!File.Exists(path)) continue;
            try
            {
                var extra = TMP_FontAsset.CreateFontAsset(path, 0, 48, 5, GlyphRenderMode.SDFAA,
                    1024, 1024, AtlasPopulationMode.DynamicOS, false);
                if (!extra) continue;
                extra.hideFlags = HideFlags.HideAndDontSave;
                fallbacks.Add(extra);
            }
            catch (Exception e) { Mod.Trace("Optional font fallback " + file + ": " + e.Message); }
        }
        cached.fallbackFontAssetTable = fallbacks;
        return cached;
    }
}

