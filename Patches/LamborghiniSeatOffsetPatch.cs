using HarmonyLib;
using IssaPlugin.Items;
using UnityEngine;

namespace IssaPlugin.Patches
{
    [HarmonyPatch(typeof(PlayerMovement), "FollowGolfCartVisually")]
    internal static class LamborghiniSeatOffsetPatch
    {
        [HarmonyPostfix]
        static void Postfix(PlayerMovement __instance)
        {
            var seat = __instance.PlayerInfo.ActiveGolfCartSeat;
            if (!seat.IsValid()) return;

            var cart = seat.golfCart;
            if (cart == null || cart.GetComponent<LamborghiniMarker>() == null) return;

            Vector3 localOffset = LamborghiniConfig.GetSeatOffset(seat.seat);
            if (localOffset == Vector3.zero) return;

            Vector3 worldOffset = cart.transform.TransformDirection(localOffset);
            __instance.transform.position += worldOffset;
        }
    }
}
