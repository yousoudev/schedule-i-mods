using System;
using System.Collections.Generic;
using System.Text.Json;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Persistence.Loaders;
using Il2CppScheduleOne.Police;
using MelonLoader;
using Location = Il2CppScheduleOne.Law.CheckpointManager.ECheckpointLocation;

[assembly: MelonInfo(typeof(S1BlockadeOverride.Blockades), "S1BlockadeOverride", "1.0.0", "S1BlockadeOverride")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace S1BlockadeOverride;

public sealed class Blockades : MelonMod
{
    // The native pointer is used only within one scene. Only the game's location name is saved.
    static readonly Dictionary<IntPtr, Location> open = new();
    static TimeManager clock;
    static UnityEngine.SceneManagement.Scene scene;
    static int day;
    static Il2CppSystem.Action onDayPass;

    internal static bool Locked(RoadCheckpoint checkpoint) => open.ContainsKey(checkpoint.Pointer);

    internal static RoadCheckpoint AssignedTo(NPC npc)
    {
        var officer = npc.TryCast<PoliceOfficer>();
        if (!officer || !officer.Health || officer.Health.IsKnockedOut || officer.Health.IsDead) return null;
        var duty = officer.CheckpointBehaviour;
        if (!duty || !CheckpointManager.InstanceExists) return null;
        var cp = CheckpointManager.Instance.GetCheckpoint(duty.AssignedCheckpoint);
        // Active adds the officer to AssignedNPCs. Enabled also covers the interval
        // after AssignToCheckpoint while a higher-priority behaviour is running.
        if (!cp || cp.ActivationState != RoadCheckpoint.ECheckpointState.Enabled || Locked(cp)) return null;
        return duty.Enabled || cp.AssignedNPCs.Contains(officer) ? cp : null;
    }

    internal static void ActivateIfDown(NPC npc, RoadCheckpoint checkpoint)
    {
        if (!checkpoint || (!npc.Health.IsKnockedOut && !npc.Health.IsDead)) return;
        if (!TimeManager.InstanceExists || !CheckpointManager.InstanceExists) return;
        Bind(TimeManager.Instance);
        foreach (var location in Enum.GetValues<Location>())
        {
            if (CheckpointManager.Instance.GetCheckpoint(location) != checkpoint) continue;
            Open(checkpoint, location, "activated");
            break;
        }
    }

    static void Open(RoadCheckpoint checkpoint, Location location, string reason)
    {
        if (!open.TryAdd(checkpoint.Pointer, location)) return;
        if (!checkpoint.Gate1Open) checkpoint.SetGate1Open(true);
        if (!checkpoint.Gate2Open) checkpoint.SetGate2Open(true);
        MelonLogger.Msg($"Blockade {location} {reason} on game day {day}.");
    }

    static void Bind(TimeManager current)
    {
        if (clock && clock == current) { DayChanged(); return; }
        Release();
        clock = current;
        scene = clock.gameObject.scene;
        day = clock.ElapsedDays;
        onDayPass = (System.Action)DayChanged;
        clock.onDayPass += onDayPass;
    }

    static void DayChanged()
    {
        if (!clock || day == clock.ElapsedDays) return;
        if (open.Count > 0)
            MelonLogger.Msg($"Game day {clock.ElapsedDays}: released {string.Join(", ", open.Values)}.");
        open.Clear();
        day = clock.ElapsedDays;
        // RoadCheckpoint.Update now decides when it is appropriate to close each gate.
    }

    static void Release()
    {
        if (clock && onDayPass != null) clock.onDayPass -= onDayPass;
        clock = null;
        onDayPass = null;
        open.Clear();
    }

    public override void OnSceneWasUnloaded(int buildIndex, string sceneName)
    {
        if (!clock || !scene.isLoaded) Release();
    }

    [HarmonyPatch(typeof(TimeManager), nameof(TimeManager.OnStartServer))]
    static class ServerStarted
    {
        static void Postfix(TimeManager __instance) => Bind(__instance);
    }

    [HarmonyPatch(typeof(TimeManager), nameof(TimeManager.GetSaveString))]
    static class Save
    {
        static void Postfix(TimeManager __instance, ref string __result)
        {
            if (open.Count == 0 || __instance != clock || day != clock.ElapsedDays) return;
            try { __result = OverrideSave.Append(__result, day, Names()); }
            catch (JsonException ex) { MelonLogger.Warning($"Could not save blockade overrides: {ex.Message}"); }
        }

        static IEnumerable<string> Names()
        {
            foreach (var location in open.Values) yield return location.ToString();
        }
    }

    [HarmonyPatch(typeof(TimeLoader), nameof(TimeLoader.Load))]
    static class Load
    {
        static void Postfix(TimeLoader __instance, string mainPath)
        {
            if (!InstanceFinder.IsServer || !TimeManager.InstanceExists || !CheckpointManager.InstanceExists) return;
            Bind(TimeManager.Instance);
            open.Clear();
            if (!__instance.TryLoadFile(mainPath, out var json, true)) return;
            try
            {
                foreach (var name in OverrideSave.Read(json, day))
                {
                    if (!Enum.TryParse<Location>(name, out var location) || location.ToString() != name ||
                        !Enum.IsDefined(typeof(Location), location)) continue;
                    var checkpoint = CheckpointManager.Instance.GetCheckpoint(location);
                    if (checkpoint) Open(checkpoint, location, "restored");
                }
            }
            catch (JsonException ex) { MelonLogger.Warning($"Could not load blockade overrides: {ex.Message}"); }
        }
    }

    [HarmonyPatch(typeof(RoadCheckpoint), nameof(RoadCheckpoint.SetGate1Open))]
    static class FirstGate
    {
        static bool Prefix(RoadCheckpoint __instance, bool o) => o || !Locked(__instance);
    }

    [HarmonyPatch(typeof(RoadCheckpoint), nameof(RoadCheckpoint.SetGate2Open))]
    static class SecondGate
    {
        static bool Prefix(RoadCheckpoint __instance, bool o) => o || !Locked(__instance);
    }
}
