using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.Json;
using Il2CppFishNet;
using Il2CppFishNet.Object;
using Il2CppFishNet.Serializing;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.GameTime;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.Map;
using Il2CppScheduleOne.Persistence;
using Il2CppScheduleOne.Persistence.Datas;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using Il2CppScheduleOne.Vehicles;
using MelonLoader;
using UnityEngine;
using Loc = Il2CppScheduleOne.Law.CheckpointManager.ECheckpointLocation;

[assembly: MelonInfo(typeof(BlockadeQA.Probe), "Blockade QA", "1.0.0", "S1BlockadeOverride")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace BlockadeQA;

public sealed partial class Probe : MelonMod
{
    string path;
    bool loading, running, reload;
    int failures;
    static readonly Loc[] Locations = Enum.GetValues<Loc>();
    static RoadCheckpoint At(Loc loc) => CheckpointManager.Instance.GetCheckpoint(loc);
    static bool Open(RoadCheckpoint cp) => cp.Gate1Open && cp.Gate2Open;
    static bool Closed(RoadCheckpoint cp) => !cp.Gate1Open && !cp.Gate2Open;
    static void Close(RoadCheckpoint cp) { cp.SetGate1Open(false); cp.SetGate2Open(false); }
    static WaitForSecondsRealtime Wait(float seconds) => new(seconds);

    public override void OnInitializeMelon()
    {
        const string prefix = "--blockade-qa=";
        var args = Environment.GetCommandLineArgs();
        var arg = args.FirstOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal));
        if (arg == null) return;
        var folder = Path.GetFullPath(arg.Substring(prefix.Length));
        if (!Directory.Exists(folder) || !File.Exists(folder + ".disposable")) return;
        path = folder;
        reload = args.Contains("--blockade-reload");
        role = args.FirstOrDefault(x => x.StartsWith("--blockade-role="))?.Substring("--blockade-role=".Length);
    }

    public override void OnUpdate()
    {
        if (path == null) return;
        if (Time.realtimeSinceStartup > (role == null ? 190 : 260)) { LoggerInstance.Error("QA TIMEOUT"); path = null; Application.Quit(2); return; }
        if (!LoadManager.InstanceExists) return;
        if (!loading && Time.realtimeSinceStartup > 7)
        {
            loading = true;
            if (role == "client" || role == "late") { Connect(); return; }
            var now = Il2CppSystem.DateTime.Now;
            var stamp = new DateTimeData(now);
            var meta = new MetaData(stamp, stamp, Application.version, Application.version, false);
            LoadManager.Instance.StartGame(new SaveInfo(path, 0, "Blockade QA", now, now, 0, Application.version, meta), false, false);
        }
        if (running || (!LoadManager.Instance.IsGameLoaded && role != "client" && role != "late") || !Player.Local || (!Player.Local.PlayerLoaded && role == null) ||
            !CheckpointManager.InstanceExists || !TimeManager.InstanceExists) return;
        running = true;
        MelonCoroutines.Start(Run(role != null ? NetworkSuite() : reload ? Reload() : Suite()));
    }

    IEnumerator Run(IEnumerator test)
    {
        while (true)
        {
            try { if (!test.MoveNext()) break; }
            catch (Exception ex) { LoggerInstance.Error(ex); failures++; break; }
            yield return test.Current;
        }
        LoggerInstance.Msg($"QA FINISHED {failures} failure(s)");
        path = null;
        Application.Quit(failures == 0 ? 0 : 2);
    }

    void Check(bool outcome, string label)
    {
        if (!outcome) failures++;
        LoggerInstance.Msg((outcome ? "PASS " : "FAIL ") + label);
    }

    static void Hit(PoliceOfficer officer, float damage, NetworkObject source, EImpactType kind = EImpactType.Punch)
    {
        var impact = new Impact(officer.transform.position, Vector3.forward, 0, damage, kind, source);
        var duty = officer.CheckpointBehaviour;
        var cp = At(duty.AssignedCheckpoint);
        MelonLogger.Msg($"QA hit {officer.name}, health={officer.Health.Health}, KO={officer.Health.IsKnockedOut}, duty={duty.Enabled}/{duty.Active}, listed={cp.AssignedNPCs.Contains(officer)}, sourcePlayer={impact.IsPlayerImpact(out _)}, server={InstanceFinder.IsServer}");
        officer.SendImpact(impact);
        MelonLogger.Msg($"QA hit result health={officer.Health.Health}, KO={officer.Health.IsKnockedOut}, gates={cp.Gate1Open}/{cp.Gate2Open}");
    }

    static PoliceOfficer Spare()
    {
        foreach (var station in PoliceStation.PoliceStations)
        {
            if (station.OfficerPool.Count == 0) continue;
            var officer = station.PullOfficer();
            if (officer) return officer;
        }
        throw new InvalidOperationException("No pooled officer available.");
    }

    IEnumerator Suite()
    {
        yield return Wait(1);
        var manager = CheckpointManager.Instance;
        var cp = At(Locations[0]);
        var other = At(Locations[1]);
        Check(Locations.Select(At).Where(x => x).Select(x => x.Pointer).Distinct().Count() == Locations.Length,
            "every game location resolves to a distinct checkpoint");
        manager.SetCheckpointEnabled(Locations[0], true, 2);
        manager.SetCheckpointEnabled(Locations[1], true, 1);
        yield return Wait(2);
        LoggerInstance.Msg($"Roster {cp.AssignedNPCs.Count} / active {cp.ActivationState}, total officers {PoliceOfficer.Officers.Count}");
        if (cp.AssignedNPCs.Count < 2) throw new InvalidOperationException("Checkpoint did not receive two assigned officers.");
        var first = cp.AssignedNPCs[0].Cast<PoliceOfficer>();
        var second = cp.AssignedNPCs[1].Cast<PoliceOfficer>();
        var outsider = Spare();
        outsider.Movement.Warp(cp.StandPoints[0].position);
        Close(cp);
        Hit(outsider, 10000, Player.Local.NetworkObject);
        yield return Wait(.3f);
        Close(cp);
        Check(outsider.Health.IsKnockedOut && Closed(cp), "nearby unassigned officer KO leaves gates unlocked for normal control");

        var vm = VehicleManager.Instance;
        var vehicle = vm.SpawnAndReturnVehicle(vm.VehiclePrefabs[0].VehicleCode,
            cp.SearchArea1.transform.position + Vector3.up * .5f, cp.SearchArea1.transform.rotation, false);
        first.CheckpointBehaviour.StartSearch(vehicle.NetworkObject, Player.Local.NetworkObject);
        yield return Wait(.4f);
        first.CheckpointBehaviour.ConcludeSearch();
        Check(cp.Gate1Open || cp.Gate2Open, "native clean vehicle inspection opens a gate");
        Close(cp);
        Check(Closed(cp), "normal inspection can close again");

        Hit(first, 1, Player.Local.NetworkObject);
        Check(!first.Health.IsKnockedOut && Closed(cp), "non-incapacitating player hit");
        Hit(second, 1, Player.Local.NetworkObject);
        Hit(second, 10000, null);
        yield return Wait(.3f);
        Close(cp);
        Check(second.Health.IsKnockedOut && Closed(cp), "unattributed KO after player activity leaves checkpoint alone");
        second.Health.Revive();
        second.AssignToCheckpoint(Locations[0]);
        yield return Wait(.5f);
        Close(cp);
        yield return Wait(1f);
        var lane = PrepareLane(cp, vehicle);
        var approach = Drive(lane, false);
        while (approach.MoveNext()) yield return approach.Current;
        Hit(second, 10000, Player.Local.NetworkObject);
        Check(second.Health.IsKnockedOut && Open(cp), "single assigned officer KO immediately opens both gates");
        yield return Wait(2);
        Check(Open(cp) && !cp.Stopper1.isActive && !cp.Stopper2.isActive &&
            !cp.Stopper1.Obstacle.enabled && !cp.Stopper2.Obstacle.enabled &&
            !cp.VehicleObstacle1.gameObject.activeSelf && !cp.VehicleObstacle2.gameObject.activeSelf &&
            cp.Stopper1.blocker.localPosition.z < .01f && cp.Stopper2.blocker.localPosition.z < .01f,
            "both native stoppers fully retracted, navigation and traffic obstacles cleared");
        Close(cp);
        Check(Open(cp), "both close setters rejected during override");
        var drive = Drive(lane, true);
        while (drive.MoveNext()) yield return drive.Current;
        Close(other);
        Check(other.ActivationState == RoadCheckpoint.ECheckpointState.Enabled && Closed(other), "independent active checkpoint still closes");
        second.Health.Revive();
        manager.SetCheckpointEnabled(Locations[0], false, 0);
        yield return Wait(.3f);
        manager.SetCheckpointEnabled(Locations[0], true, 0);
        var replacement = Spare();
        if (replacement == second) replacement = Spare();
        replacement.AssignToCheckpoint(Locations[0]);
        yield return Wait(1);
        Close(cp);
        Check(!second.Health.IsKnockedOut && replacement != second && cp.AssignedNPCs.Contains(replacement) &&
            Open(cp), "revival and assignment of a different officer preserve override");
        var writer = WriterPool.Retrieve();
        try
        {
            cp.syncVar____Gate1Open_k__BackingField.WriteFull(writer);
            cp.syncVar____Gate2Open_k__BackingField.WriteFull(writer);
            var segment = writer.GetArraySegment();
            var bytes = segment.Array;
            int start = segment.Offset;
            Check(segment.Count == 4 && bytes[start] != bytes[start+2] && bytes[start+1] == 1 && bytes[start+3] == 1,
                $"FishNet full spawn state contains two distinct open gates ({segment.Count} bytes)");
        }
        finally { writer.Store(); }

        var otherOfficer = other.AssignedNPCs[0].Cast<PoliceOfficer>();
        Hit(otherOfficer, 10000, Player.Local.NetworkObject, EImpactType.Bullet);
        Close(other);
        Check(otherOfficer.Health.IsDead && Open(other) && Open(cp), "lethal player hit independently activates second location");
        SaveManager.Instance.Save(path);
        for (int i = 0; i < 100 && !HasSavedOverride(); i++) yield return Wait(.1f);
        Check(HasSavedOverride(), "normal save wrote same-day override into Time.json");
        yield return Wait(2);
    }

    bool HasSavedOverride()
    {
        var filename = Path.Combine(path, "Time.json");
        try { return File.ReadAllText(filename).Contains("\"S1BlockadeOverride\""); }
        catch (IOException) { return false; }
    }

    IEnumerator Reload()
    {
        yield return Wait(1);
        var cp = At(Locations[0]);
        var time = TimeManager.Instance;
        Check(HasSavedOverride(), "fresh process loaded marked save");
        Close(cp);
        Check(Open(cp), "override restored before officers were reassigned");
        Close(At(Locations[1]));
        Check(Open(At(Locations[1])), "second saved location also restored");
        int day = time.ElapsedDays;
        time.SetTime(2358);
        time.SkipToTimeAndSync(701);
        yield return Wait(.25f);
        Check(time.ElapsedDays == day + 1, "native time skip advanced ElapsedDays");
        Close(cp);
        Check(Closed(cp), "native day transition restored gate control");
        Check(!time.GetSaveString().Contains("\"S1BlockadeOverride\""), "expired override omitted from next save");
    }
}
