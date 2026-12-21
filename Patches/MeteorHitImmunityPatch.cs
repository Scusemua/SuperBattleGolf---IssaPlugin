using System.Diagnostics.CodeAnalysis;
using HarmonyLib;
using IssaPlugin.Items;

namespace IssaPlugin.Patches
{
    [HarmonyPatch(typeof(Hittable), nameof(Hittable.HitWithItem))]
    static class MeteorHitImmunityPatch
    {
        [SuppressMessage("", "Harmony003")]
        static bool Prefix(Hittable __instance, ItemUseId itemUseId)
        {
            if (MeteorShowerNetworkBridge.ImmuneExplosionIds.Count == 0)
                return true;

            if (!MeteorShowerNetworkBridge.ImmuneExplosionIds.Contains(itemUseId))
                return true;

            var playerInfo = __instance.AsEntity?.PlayerInfo;
            if (playerInfo == null)
                return true;

            if (playerInfo.PlayerId.Guid != itemUseId.userGuid)
                return true;

            return false;
        }
    }
}
