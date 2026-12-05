using System;
using HarmonyLib;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.UI;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;

[assembly: MelonInfo(typeof(KKChat.Mod), "KKChat", "1.1.0", "KKChat")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: HarmonyDontPatchAll]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("KKChat.Probe")]

namespace KKChat;

public sealed class Mod : MelonMod
{
    internal static readonly Network Net = new();
    static Mod instance;
    Panel panel;
    bool enabled;
    double retryTime;
    internal static bool Capturing => instance?.panel?.Capturing == true;
    internal static void Trace(string message) { if (Settings.Debug) instance.LoggerInstance.Msg(message); }
    internal static void Warn(string message) => instance.LoggerInstance.Warning(message);

    public override void OnInitializeMelon()
    {
        instance = this;
        Settings.Load();
        if (!Settings.Enabled) return;
        if (Application.version != "0.4.7f12")
        {
            Warn("This build targets Schedule I 0.4.7f12. Native hooks are disabled on " + Application.version + ".");
            return;
        }
        try
        {
            HarmonyInstance.PatchAll(typeof(Mod).Assembly);
            enabled = true;
            LoggerInstance.Msg($"Chat protocol {Wire.Version} ready. Waiting for a loaded game.");
        }
        catch (Exception e) { HarmonyInstance.UnpatchSelf(); LoggerInstance.Error(e); }
    }

    public override void OnLateUpdate()
    {
        if (!enabled || Time.realtimeSinceStartupAsDouble < retryTime) return;
        try
        {
            Net.Tick();
            if (!Network.Loaded || !HUD.InstanceExists || !HUD.Instance.canvasRect)
            {
                DropPanel();
                return;
            }
            var hud = HUD.Instance;
            if (panel == null || !panel.Alive(hud))
            {
                DropPanel();
                panel = new Panel(hud);
            }
            panel.Tick(Net);
        }
        catch (Exception error)
        {
            DropPanel();
            retryTime = Time.realtimeSinceStartupAsDouble + 5;
            LoggerInstance.Error(error);
        }
    }

    void DropPanel() { var old = panel; panel = null; old?.Dispose(); }
    public override void OnSceneWasLoaded(int index, string name)
    {
        if (name == "Menu" || name == "MainMenu") { DropPanel(); Net.Reset(); }
    }
    public override void OnDeinitializeMelon() { enabled = false; DropPanel(); Net.Reset(); }

    [HarmonyPatch(typeof(LoadManager), nameof(LoadManager.ExitToMenu))]
    static class Leaving { static void Prefix() { instance.DropPanel(); Net.Reset(); } }

    [HarmonyPatch(typeof(GameInput), "get_IsTyping")]
    static class Typing
    {
        static bool Prefix(ref bool __result) { if (!Capturing) return true; __result = true; return false; }
    }
    [HarmonyPatch(typeof(TMP_InputField), nameof(TMP_InputField.GenerateCaret))]
    static class ChatCaret
    {
        static void Postfix(TMP_InputField __instance, VertexHelper __0) => instance?.panel?.CenterCaret(__instance, __0);
    }
    [HarmonyPatch(typeof(GameInput), nameof(GameInput.HandleExitInputs))]
    static class ExitKeys { static bool Prefix() => !Capturing; }
    [HarmonyPatch(typeof(PauseMenu), nameof(PauseMenu.CanTogglePause))]
    static class PauseKeys
    {
        static bool Prefix(ref bool __result)
        {
            if (!Capturing || !Application.isFocused) return true;
            __result = false;
            return false;
        }
    }
}
