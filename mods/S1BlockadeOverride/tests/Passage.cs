using System;
using System.Collections;
using System.Linq;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.Police;
using Il2CppScheduleOne.Vehicles;
using UnityEngine;

namespace BlockadeQA;

public sealed partial class Probe
{
    // Repeat the same approach under PhysX with the gate raised and lowered.
    sealed class Lane
    {
        public Rigidbody Body;
        public bool StruckGate;
        public Vector3 Direction, Start, Center;
        public Quaternion Rotation;

        public void PlaceCar()
        {
            Body.isKinematic = false;
            Body.position = Start;
            Body.rotation = Rotation;
            Body.velocity = Vector3.zero;
            Body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }
    }

    Lane PrepareLane(RoadCheckpoint cp, LandVehicle vehicle)
    {
        var blocker = cp.Stopper1.blocker;
        var colliders = blocker.GetComponentsInChildren<Collider>(false).Where(c => c.enabled && !c.isTrigger).ToArray();
        if (colliders.Length == 0) throw new InvalidOperationException("No solid collider on native gate.");
        var bounds = colliders[0].bounds;
        foreach (var c in colliders) bounds.Encapsulate(c.bounds);
        var across = cp.Stopper2.blocker.position - blocker.position;
        var direction = Vector3.Cross(Vector3.up, across).normalized;
        if (Vector3.Dot(direction, bounds.center - cp.SearchArea1.transform.position) < 0) direction = -direction;
        var start = bounds.center - direction * 7f;
        vehicle.Rb.position = start + Vector3.up * 12f;
        Physics.SyncTransforms();
        if (!Physics.Raycast(start + Vector3.up * 3f, Vector3.down, out RaycastHit ground, 8f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            throw new InvalidOperationException("No road at approach to gate.");
        start.y = ground.point.y + .35f;
        PlayerMovement.Instance.Teleport(start + Vector3.Cross(direction, Vector3.up) * 5f, true);
        var lane = new Lane { Body = vehicle.Rb, Center = bounds.center,
            Direction = direction, Start = start, Rotation = Quaternion.LookRotation(direction, Vector3.up) };
        vehicle.onCollision += (System.Action<Collision>)(contact =>
        {
            if (contact.collider && contact.collider.transform.IsChildOf(blocker)) lane.StruckGate = true;
        });
        lane.PlaceCar();
        LoggerInstance.Msg($"Lane {bounds.center}, gate bounds {bounds.size}, road {ground.collider.name}, start {start}, heading {direction}, car {vehicle.VehicleCode}");
        return lane;
    }

    IEnumerator Drive(Lane lane, bool expectPassage)
    {
        lane.PlaceCar();

        lane.StruckGate = false;
        // Apply speed only. Position after crossing must result from collision simulation.
        for (int i = 0; i < 145 && Vector3.Dot(lane.Body.position - lane.Center, lane.Direction) < 4f; i++)
        {
            if (!expectPassage && lane.StruckGate) break;
            lane.Body.velocity = lane.Direction * 6f + Vector3.up * lane.Body.velocity.y;
            yield return new WaitForFixedUpdate();
        }
        float beyond = Vector3.Dot(lane.Body.position - lane.Center, lane.Direction);
        if (!expectPassage)
        {
            Check(lane.StruckGate && beyond < 4f, $"vehicle collided with raised stopper ({beyond:F1} m relative to gate)");
            lane.PlaceCar();
            yield break;
        }
        Check(beyond >= 4f && Math.Abs(lane.Body.position.y - lane.Start.y) < 1.5f,
            $"vehicle traversed the gate under PhysX ({beyond:F1} m beyond gate, y={lane.Body.position.y:F2})");

        var start = lane.Start + lane.Direction * 4f;
        PlayerMovement.Instance.Teleport(start, true);
        yield return Wait(.3f);
        var controller = Player.Local.CharacterController;
        for (int i = 0; i < 70 && Vector3.Dot(controller.transform.position - lane.Center, lane.Direction) < 2f; i++)
        {
            controller.Move(lane.Direction * .12f);
            yield return new WaitForFixedUpdate();
        }
        Check(Vector3.Dot(controller.transform.position - lane.Center, lane.Direction) >= 2f,
            "player character controller walked through the lowered gate");
    }
}
