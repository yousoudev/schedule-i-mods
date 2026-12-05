using System;
using System.Collections;
using System.IO;
using System.Linq;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppFishNet.Transporting;
using Il2CppFishNet.Transporting.Multipass;
using Il2CppFishNet.Transporting.Tugboat;
using Il2CppScheduleOne.Law;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using MelonLoader;
using UnityEngine;

namespace BlockadeQA;

// Test transport only. The release DLL and remote peers use vanilla gate replication.
public sealed partial class Probe
{
    static string role;
    const ushort Port = 38796;
    static Tugboat loopback;
    static Multipass multipass;

    [HarmonyPatch(typeof(Multipass), nameof(Multipass.Initialize))]
    static class AddLoopback
    {
        static void Prefix(Multipass __instance)
        {
            if (role == null) return;
            multipass = __instance;
            var transport = __instance.GetComponent<Tugboat>();
            if (!transport) transport = __instance.gameObject.AddComponent<Tugboat>();
            if (!__instance._transports.Contains(transport)) __instance._transports.Add(transport);
            loopback = transport;
            loopback.SetServerBindAddress("127.0.0.1", IPAddressType.IPv4);
            loopback.SetServerBindAddress("::1", IPAddressType.IPv6);
            loopback.SetClientAddress("127.0.0.1");
            loopback.SetPort(Port);
        }
    }

    string Mark(string name) => Path.Combine(Path.GetDirectoryName(path), "net-" + name);
    bool Seen(string name) => File.Exists(Mark(name));
    void Signal(string name, string data = "ok") => File.WriteAllText(Mark(name), data);

    void Connect()
    {
        multipass.SetClientTransport(loopback);
        loopback.SetClientAddress("127.0.0.1");
        loopback.SetPort(Port);
        if (!InstanceFinder.ClientManager.StartConnection()) throw new Exception("FishNet could not start the loopback client.");
    }

    IEnumerator NetworkSuite()
    {
        var cp = At(Locations[0]);
        if (role == "host")
        {
            if (loopback.GetConnectionState(true) != LocalConnectionState.Started)
                loopback.StartConnection(true);
            Signal("host");
            while (!Seen("client")) yield return Wait(.2f);
            CheckpointManager.Instance.SetCheckpointEnabled(Locations[0], true, 2);
            yield return Wait(2);
            var officer = cp.AssignedNPCs[0].Cast<PoliceOfficer>();
            Signal("officer", officer.ObjectId.ToString());
            while (!Seen("hit")) yield return Wait(.1f);
            yield return Wait(.6f);
            Check(InstanceFinder.IsServer && officer.Health.IsKnockedOut && Open(cp), "remote player KO reached host and opened checkpoint");
            Close(cp);
            Check(Open(cp), "host rejected subsequent closure after remote hit");
            Signal("verify");
            while (!Seen("late")) yield return Wait(.2f);
            Check(Open(cp), "host retained state across disconnect and late join");
            yield break;
        }

        Check(InstanceFinder.IsClientOnly, "independent unmodded peer is client-only");
        if (role == "client")
        {
            Signal("client");
            while (!Seen("officer")) yield return Wait(.1f);
            yield return Wait(1);
            int id = int.Parse(File.ReadAllText(Mark("officer")));
            var target = PoliceOfficer.Officers.ToArray().First(x => x.ObjectId == id);
            Hit(target, 10000, Player.Local.NetworkObject);
            Signal("hit");
            while (!Seen("verify")) yield return Wait(.1f);
        }

        yield return Wait(2);
        Check(Open(cp) && cp.ActivationState == RoadCheckpoint.ECheckpointState.Enabled &&
            !cp.Stopper1.isActive && !cp.Stopper2.isActive && !cp.Stopper1.Obstacle.enabled && !cp.Stopper2.Obstacle.enabled &&
            cp.Stopper1.blocker.localPosition.z < .01f && cp.Stopper2.blocker.localPosition.z < .01f &&
            !cp.VehicleObstacle1.gameObject.activeSelf && !cp.VehicleObstacle2.gameObject.activeSelf,
            role + " received open SyncVars and physically retracted stoppers");
        Signal(role == "late" ? "late" : "done");
        InstanceFinder.ClientManager.StopConnection();
        for (int i = 0; i < 50 && InstanceFinder.ClientManager.Started; i++) yield return Wait(.1f);
        yield return Wait(1);
    }
}
