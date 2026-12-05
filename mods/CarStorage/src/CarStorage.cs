using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppScheduleOne.Storage;
using Il2CppScheduleOne.Vehicles;
using MelonLoader;

[assembly: MelonInfo(typeof(CarStorage.Mod), "CarStorage", "1.0.0", "CarStorage")]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace CarStorage;

public sealed class Mod : MelonMod { }

[HarmonyPatch(typeof(StorageEntity), nameof(StorageEntity.Awake))]
internal static class VehicleCargo
{
    private const int VeeperSlotCount = 16;

    private static void Prefix(StorageEntity __instance)
    {
        var vehicle = __instance.GetComponentInParent(Il2CppType.Of<LandVehicle>(), true)?.Cast<LandVehicle>();
        if (vehicle && vehicle.Storage == __instance && vehicle.VehicleCode is "hotbox" or "cheetah")
            __instance.SlotCount = VeeperSlotCount;
    }
}
