using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppFishNet;
using Il2CppFishNet.Connection;
using Il2CppFishNet.Serializing;
using Il2CppScheduleOne.Economy;
using Il2CppScheduleOne.Networking;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Product;

namespace S1DealerTracker;

// Vanilla queues NPCInventory for a late join, but Dealer owns a separate overflow array.
// Send its initial state once per recruited dealer/observer. Subsequent edits use vanilla replication.
internal static class OverflowReplication
{
    static readonly Dictionary<IntPtr, HashSet<int>> received = new();
    static readonly HashSet<(IntPtr Dealer, IntPtr Player)> sent = new();
    static readonly HashSet<(IntPtr Dealer, IntPtr Player)> present = new();

    internal static bool Ready(Dealer d)
    {
        if (InstanceFinder.IsServer) return true;
        var queue = ReplicationQueue.InstanceExists ? ReplicationQueue.Instance : null;
        return queue && queue.ReplicationDoneForLocalPlayer && !queue.LocalPlayerReplicationTimedOut &&
            HasBaseline(d);
    }

    internal static bool HasBaseline(Dealer dealer)
    {
        var extra = dealer.overflowSlots;
        return extra != null && (extra.Length == 0 ||
            (received.TryGetValue(dealer.Pointer, out var known) && known.Count == extra.Length));
    }

    // The IL2CPP target reader inlines the slot assignment. Peek the same packed slot
    // index and restore the cursor before the original reader consumes the message.
    [HarmonyPatch(typeof(Dealer), nameof(Dealer.RpcReader___Target_SetStoredInstance_Internal_2652194801))]
    internal static class ReceivedSlot
    {
        static void Prefix(PooledReader __0, out int __state)
        {
            int start = __0.Position;
            try { __state = __0.ReadInt32(AutoPackType.Packed); }
            finally { __0.Position = start; }
        }

        static void Postfix(Dealer __instance, int __state)
        {
            var extra = __instance.overflowSlots;
            if (extra == null || __state < 0 || __state >= extra.Length) return;
            if (!received.TryGetValue(__instance.Pointer, out var known))
                received.Add(__instance.Pointer, known = new());
            known.Add(__state);
        }
    }

    internal static void SeedClients()
    {
        present.Clear();
        var players = Player.PlayerList;
        var dealers = Dealer.AllPlayerDealers;
        if (players == null || dealers == null || !ProductManager.InstanceExists) return;
        for (int p = 0; p < players.Count; p++)
        {
            var player = players[p];
            if (!player || !player.PlayerLoaded) continue;
            var conn = player.Owner;
            if (conn == null || !conn.IsValid || !conn.IsActive || !conn.Authenticated || conn.IsLocalClient ||
                !ProductManager.Instance.HasSentProductDataToConnection(conn)) continue;
            for (int i = 0; i < dealers.Count; i++)
            {
                var dealer = dealers[i];
                if (!dealer || !dealer.IsRecruited || !dealer.IsSpawned || !dealer.Observers.Contains(conn)) continue;
                var key = (dealer.Pointer, player.Pointer);
                present.Add(key);
                if (sent.Contains(key)) continue;
                if (SendBaseline(dealer, conn)) sent.Add(key);
            }
        }
        sent.IntersectWith(present);
    }

    internal static bool SendBaseline(Dealer dealer, NetworkConnection conn)
    {
        var slots = dealer.overflowSlots;
        var owned = dealer.ItemSlots;
        if (slots == null || owned == null || slots.Length != owned.Count) return false;
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] == null || owned[i]?.Pointer != slots[i].Pointer) return false;
        for (int i = 0; i < slots.Length; i++)
            dealer.RpcWriter___Target_SetStoredInstance_Internal_2652194801(conn, i, slots[i].ItemInstance);
        return true;
    }

    internal static void Reset()
    {
        sent.Clear();
        present.Clear();
        received.Clear();
    }
}
