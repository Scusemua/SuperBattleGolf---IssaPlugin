using System.Collections.Generic;
using HarmonyLib;
using IssaPlugin.Items;

namespace IssaPlugin.Patches
{
    internal static class LamborghiniSeatRestriction
    {
        private static readonly HashSet<int> AllowedSeats = new() { 0, 1, 4 };

        public static bool IsAllowed(int seat) => AllowedSeats.Contains(seat);
    }

    [HarmonyPatch(typeof(GolfCartInfo), "TryGetFirstAvailableSeatFor")]
    internal static class LamborghiniSeatEntryPatch
    {
        [HarmonyPostfix]
        static void Postfix(GolfCartInfo __instance, ref int seat, ref bool __result)
        {
            if (!__result) return;
            if (__instance.GetComponent<LamborghiniMarker>() == null) return;
            if (LamborghiniSeatRestriction.IsAllowed(seat)) return;

            var passengers = __instance.passengers;
            for (int i = 0; i < passengers.Count; i++)
            {
                if (!LamborghiniSeatRestriction.IsAllowed(i)) continue;
                if (passengers[i] != null) continue;
                seat = i;
                return;
            }

            __result = false;
        }
    }

    [HarmonyPatch(typeof(GolfCartInfo), "ServerTryAssignPassengerToSeat")]
    internal static class LamborghiniSeatAssignPatch
    {
        [HarmonyPrefix]
        static bool Prefix(GolfCartInfo __instance, int seat, ref bool __result)
        {
            if (__instance.GetComponent<LamborghiniMarker>() == null) return true;
            if (LamborghiniSeatRestriction.IsAllowed(seat)) return true;

            __result = false;
            return false;
        }
    }
}
