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

            var cfg = ModConfig.Lamborghini;
            Vector3 localOffset = new Vector3(
                cfg.SeatOffsetX.Value,
                cfg.SeatOffsetY.Value,
                cfg.SeatOffsetZ.Value
            );

            Vector3 worldOffset = cart.transform.TransformDirection(localOffset);
            Vector3 pos = __instance.transform.position + worldOffset;
            __instance.transform.position = pos;
        }
    }
}
