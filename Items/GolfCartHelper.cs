using System.Reflection;
using HarmonyLib;
using Mirror;

namespace IssaPlugin.Items
{
    internal static class GolfCartHelper
    {
        public const int DriverSeatIndex = 0;

        private static readonly MethodInfo AssignPassengerToSeatMethod =
            AccessTools.Method(typeof(GolfCartInfo), "ServerTryAssignPassengerToSeat");

        /// <summary>
        /// Seats <paramref name="player"/> in the driver seat of <paramref name="cart"/>
        /// using the base game's own <c>GolfCartInfo.ServerTryAssignPassengerToSeat</c>.
        ///
        /// <c>fromReservation</c> is false so the cart is NOT teleported back to the
        /// player — it stays where it was spawned.
        /// </summary>
        /// <returns>
        /// True when the seated rider is a REMOTE client that now owns the cart's
        /// physics (seat 0 grants client authority to a non-host driver).
        /// </returns>
        public static bool ServerSeatPlayer(
            GolfCartInfo cart,
            PlayerInfo player,
            string callerTag = "GolfCartHelper"
        )
        {
            if (AssignPassengerToSeatMethod == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    $"[{callerTag}] GolfCartInfo.ServerTryAssignPassengerToSeat not found; "
                        + "cannot seat the player."
                );
                return false;
            }

            try
            {
                object result = AssignPassengerToSeatMethod.Invoke(
                    cart,
                    new object[] { player, DriverSeatIndex, false }
                );

                if (result is bool seated && !seated)
                    return false;

                return player.connectionToClient != NetworkServer.localConnection;
            }
            catch (System.Exception ex)
            {
                IssaPluginPlugin.Log.LogError(
                    $"[{callerTag}] Failed to seat the player in the cart: {ex}"
                );
                return false;
            }
        }
    }
}
