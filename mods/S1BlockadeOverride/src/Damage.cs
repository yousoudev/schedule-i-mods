using HarmonyLib;
using Il2CppFishNet;
using Il2CppScheduleOne.Combat;
using Il2CppScheduleOne.NPCs;
using Il2CppScheduleOne.Police;

namespace S1BlockadeOverride;

[HarmonyPatch(typeof(NPC), nameof(NPC.RpcLogic___ReceiveImpact_427288424))]
static class Damage
{
    // Snapshot the assignment before pursuit or knockout can interrupt checkpoint duty.
    static void Prefix(NPC __instance, Impact impact, out RoadCheckpoint __state)
    {
        __state = InstanceFinder.IsServer && impact != null && impact.IsPlayerImpact(out _)
            ? Blockades.AssignedTo(__instance) : null;
    }

    static void Postfix(NPC __instance, RoadCheckpoint __state)
    {
        if (__state != null) Blockades.ActivateIfDown(__instance, __state);
    }
}

// CheckHit's loose-object branch calls TakeDamage directly and reports an Impact
// to the police response afterwards. Pair the attribution with that collision only.
[HarmonyPatch(typeof(NPCMovement), nameof(NPCMovement.CheckHit))]
static class PhysicsHit
{
    internal record struct Collision(NPC Officer, RoadCheckpoint Checkpoint);
    [System.ThreadStatic] internal static Collision Current;

    static void Prefix(NPCMovement __instance, out Collision __state)
    {
        __state = Current;
        Current = default;
        if (!InstanceFinder.IsServer) return;
        var npc = __instance._npc;
        if (!npc) return;
        var checkpoint = Blockades.AssignedTo(npc);
        if (checkpoint) Current = new Collision(npc, checkpoint);
    }

    static void Finalizer(Collision __state) => Current = __state;
}

[HarmonyPatch(typeof(NPCResponses_Police), nameof(NPCResponses_Police.ImpactReceived))]
static class PhysicsAttribution
{
    static void Prefix(NPCResponses_Police __instance, Impact impact)
    {
        var hit = PhysicsHit.Current;
        if (hit.Officer != null && hit.Officer == __instance.officer &&
            impact != null && impact.IsPlayerImpact(out _))
            Blockades.ActivateIfDown(hit.Officer, hit.Checkpoint);
    }
}
