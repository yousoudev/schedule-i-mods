using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppScheduleOne;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.State;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Items;
using Il2CppScheduleOne.UI.Phone;
using MelonLoader;
using UnityEngine;

[assembly: AssemblyVersion("1.0.1.0")]
[assembly: MelonInfo(typeof(S1DealerTracker.Mod), "S1DealerTracker", "1.0.1", "yousoudev")]
[assembly: MelonGame("TVGS", "Schedule I")]
[assembly: HarmonyDontPatchAll]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("S1DealerTracker.QA")]

namespace S1DealerTracker;

public sealed class Mod : MelonMod
{
    readonly List<DealerInventory> tracked = new();
    readonly List<DealerInventory> visible = new();
    TrackerPanel panel;
    bool loaded, hideEmpty, supported;
    double nextRoster, nextRefresh, nextTick;
    int revision;

    public override void OnInitializeMelon()
    {
        Settings.Load();
        supported = Application.version == "0.4.7f12";
        if (supported) HarmonyInstance.PatchAll(typeof(Mod).Assembly);
        else LoggerInstance.Warning("This build requires Schedule I 0.4.7f12. Detected " + Application.version);
    }

    public override void OnLateUpdate()
    {
        if (!supported) return;
        double now = Time.realtimeSinceStartupAsDouble;
        if (now < nextTick) return;
        nextTick = now + .10;
        try { Tick(now); }
        catch (Exception e)
        {
            Reset();
            nextTick = now + 5;
            LoggerInstance.Error(e);
        }
    }

    void Tick(double now)
    {
        if (!LoadManager.InstanceExists || !LoadManager.Instance.IsGameLoaded || LoadManager.Instance.IsLoading)
        {
            if (loaded) Reset();
            return;
        }
        loaded = true;
        bool rosterDue = now >= nextRoster;
        if (rosterDue)
        {
            nextRoster = now + 1;
            if (InstanceFinder.IsServer) OverflowReplication.SeedClients();
        }
        if (!Settings.Enabled.Value || !Player.Local || !Player.Local.PlayerLoaded || !HUD.InstanceExists ||
            !ItemUIManager.InstanceExists || !ItemUIManager.Instance.DefaultItemUIPrefab)
        {
            panel?.Hide();
            return;
        }
        var hud = HUD.Instance;
        if (panel != null && !panel.Attached(hud)) { panel.Dispose(); panel = null; }
        if (!hud.canvas || !hud.canvas.isActiveAndEnabled || !hud.canvasRect ||
            SceneState.ActiveState == null || SceneState.ActiveState.Properties.HUD == StateProperties.EHUDState.Hidden ||
            (Phone.InstanceExists && Phone.Instance.IsOpen) || (PauseMenu.InstanceExists && PauseMenu.Instance.IsPaused) ||
            (GameplayMenuInterface.InstanceExists && GameplayMenuInterface.Instance.CharacterInterface &&
             GameplayMenuInterface.Instance.CharacterInterface.IsOpen))
        {
            panel?.Hide();
            return;
        }
        bool changed = rosterDue && UpdateRoster();
        bool refresh = now >= nextRefresh;
        if (refresh) nextRefresh = now + 4;
        foreach (var row in tracked)
        {
            if (row.Dirty || refresh || (!row.Ready && rosterDue))
                changed |= row.Read(OverflowReplication.Ready(row.Dealer));
        }
        if (changed || hideEmpty != Settings.HideEmpty.Value)
        {
            hideEmpty = Settings.HideEmpty.Value;
            visible.Clear();
            foreach (var row in tracked)
                if (row.Ready && (!hideEmpty || row.Stock.Total > 0)) visible.Add(row);
            visible.Sort((a, b) => Stock.Compare(a.Stock.Total, a.Id, b.Stock.Total, b.Id));
            revision++;
        }
        if (visible.Count == 0) { panel?.Hide(); return; }
        panel ??= new TrackerPanel(hud);
        panel.Render(visible, revision);
    }

    bool UpdateRoster()
    {
        bool changed = false;
        foreach (var row in tracked) row.Present = false;
        var list = Dealer.AllPlayerDealers;
        for (int i = 0; list != null && i < list.Count; i++)
        {
            var dealer = list[i];
            if (!dealer || !dealer.IsRecruited || string.IsNullOrEmpty(dealer.ID)) continue;
            DealerInventory found = null;
            foreach (var row in tracked) if (row.Dealer == dealer) { found = row; break; }
            if (found == null) { found = new(dealer); tracked.Add(found); changed = true; }
            found.Present = true;
            found.Bind();
        }
        for (int i = tracked.Count - 1; i >= 0; i--)
            if (!tracked[i].Present)
            {
                tracked[i].Unbind();
                tracked.RemoveAt(i);
                changed = true;
            }
        return changed;
    }

    void Reset()
    {
        panel?.Dispose();
        panel = null;
        foreach (var row in tracked) row.Unbind();
        tracked.Clear();
        visible.Clear();
        OverflowReplication.Reset();
        loaded = false;
        nextRoster = nextRefresh = 0;
    }

    public override void OnSceneWasUnloaded(int index, string name) { if (name == "Main") Reset(); }
    public override void OnDeinitializeMelon() { Reset(); HarmonyInstance.UnpatchSelf(); }
}
