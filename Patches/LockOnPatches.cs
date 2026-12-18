using System.Reflection;
using HarmonyLib;
using IssaPlugin.Items;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Patches
{
    // ====================================================================
    //  Shared helper
    // ====================================================================

    /// <summary>
    /// Returns true if the LockOnTarget belongs to one of our custom
    /// lock-on targets (AC130 gunship or stealth bomber proxy).
    /// </summary>
    internal static class CustomLockOnHelper
    {
        public static bool IsCustomTarget(LockOnTarget t) =>
            t.GetComponent<AC130GunshipMarker>() != null
            || t.GetComponent<BomberMarker>() != null
            || t.GetComponent<DonutMarker>() != null
            || t.GetComponent<BearMarker>() != null
            || t.GetComponent<HarrierMarker>() != null
            || t.GetComponent<HunterDroneMarker>() != null;
    }

    // ====================================================================
    //  Patch 1: LockOnTarget.GetLockOnPosition
    //
    //  When GetLockOnPosition is called on one of our custom targets,
    //  the base game would call AsEntity.GetTargetReticleWorldPosition(),
    //  which can crash if no TargetReticlePosition component exists.
    //  We intercept and return the target's transform.position directly.
    // ====================================================================
    [HarmonyPatch]
    static class GunshipLockOnPositionPatch
    {
        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(LockOnTarget), "GetLockOnPosition");

        static bool Prefix(LockOnTarget __instance, ref Vector3 __result)
        {
            if (!CustomLockOnHelper.IsCustomTarget(__instance))
                return true; // not our target — run normally

            __result = __instance.transform.position;
            return false;
        }
    }

    // ====================================================================
    //  Patch 2: LockOnTarget.IsValid
    //
    //  The base IsValid() checks AsEntity.IsPlayer then applies player-
    //  specific guards. For our custom targets AsEntity is not a player,
    //  so those guards are skipped — but only if AsEntity is non-null.
    //  We guard the null case just in case.
    // ====================================================================
    [HarmonyPatch]
    static class GunshipLockOnIsValidPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(LockOnTarget), "IsValidForLocalPlayer");

        static bool Prefix(LockOnTarget __instance, ref bool __result)
        {
            if (!CustomLockOnHelper.IsCustomTarget(__instance))
                return true; // not our target — run normally

            // Custom targets are always valid while the GameObject exists.
            __result = true;
            return false;
        }
    }

    [System.Flags]
    internal enum HomingTarget
    {
        None        = 0,
        Gunship     = 1 << 0,
        Bomber      = 1 << 1,
        Donut       = 1 << 2,
        Bear        = 1 << 3,
        Harrier     = 1 << 4,
        HunterDrone = 1 << 5,
    }

    // ====================================================================
    //  Patch 3: PlayerGolfer.TryGetBestLockOnTarget (postfix)
    //
    //  After the base game picks the best lock-on target, check whether it
    //  is the gunship or the bomber proxy. If so, tell the appropriate
    //  NetworkBridge so the server can flag the next rocket for homing.
    //
    //  We refresh the flag every frame while targeting (not just on the
    //  rising edge) so it survives multiple ticks between lock-on and fire.
    // ====================================================================
    [HarmonyPatch]
    static class GunshipLockOnDetectionPatch
    {
        private static HomingTarget _wasTargeting;

        private const float HomingSendInterval = 0.1f;
        private static float _homingSendTimer;

        internal static void ResetTargetingState()
        {
            _wasTargeting = HomingTarget.None;
            _homingSendTimer = 0f;
        }

        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(PlayerGolfer), "TryGetBestLockOnTarget");

        static void Postfix(
            PlayerGolfer __instance,
            ref bool __result,
            ref LockOnTarget bestLockOnTarget
        )
        {
            // Only run for the locally-owned player.
            if (!__instance.isOwned)
                return;

            var nowTargeting = HomingTarget.None;
            if (__result && bestLockOnTarget != null)
            {
                if (bestLockOnTarget.GetComponent<AC130GunshipMarker>() != null)
                    nowTargeting |= HomingTarget.Gunship;
                else if (bestLockOnTarget.GetComponent<BomberMarker>() != null)
                    nowTargeting |= HomingTarget.Bomber;
                else if (bestLockOnTarget.GetComponent<DonutMarker>() != null)
                    nowTargeting |= HomingTarget.Donut;
                else if (bestLockOnTarget.GetComponent<BearMarker>() != null)
                    nowTargeting |= HomingTarget.Bear;
                else if (bestLockOnTarget.GetComponent<HarrierMarker>() != null)
                    nowTargeting |= HomingTarget.Harrier;
                else if (bestLockOnTarget.GetComponent<HunterDroneMarker>() != null)
                    nowTargeting |= HomingTarget.HunterDrone;
            }

            // Cache Camera.main once — it calls FindFirstObjectByType internally.
            var cam = Camera.main;

            // ---- Fallback detection via cached markers ----
            // When the base game's TryGetBestLockOnTarget didn't pick up one
            // of our custom targets, check the rate-limited marker caches.
            // The common "no aircraft exists" case costs a timestamp check,
            // not a scene walk every frame.
            if ((nowTargeting & HomingTarget.Bomber) == 0 && !__result)
                TryFallbackLock(OrbitalLaserAircraftHelpers.Bomber, cam,
                    HomingTarget.Bomber, ref __result, ref bestLockOnTarget, ref nowTargeting);

            if ((nowTargeting & HomingTarget.Gunship) == 0)
                TryFallbackLock(OrbitalLaserAircraftHelpers.Gunship, cam,
                    HomingTarget.Gunship, ref __result, ref bestLockOnTarget, ref nowTargeting);

            if ((nowTargeting & HomingTarget.Harrier) == 0)
                TryFallbackLock(OrbitalLaserAircraftHelpers.HarrierMarker, cam,
                    HomingTarget.Harrier, ref __result, ref bestLockOnTarget, ref nowTargeting);

            if ((nowTargeting & HomingTarget.HunterDrone) == 0 && !__result)
                TryFallbackLock(OrbitalLaserAircraftHelpers.HunterDrone, cam,
                    HomingTarget.HunterDrone, ref __result, ref bestLockOnTarget, ref nowTargeting);

            // ---- Rising-edge log messages ----
            HomingTarget rising = nowTargeting & ~_wasTargeting;
            if ((rising & HomingTarget.Gunship) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto AC130 gunship.");
            if ((rising & HomingTarget.Bomber) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto stealth bomber.");
            if ((rising & HomingTarget.Donut) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto Donut.");
            if ((rising & HomingTarget.Bear) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto Bear.");
            if ((rising & HomingTarget.Harrier) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto Harrier Jet.");
            if ((rising & HomingTarget.HunterDrone) != 0)
                IssaPluginPlugin.Log.LogInfo("[LockOn] Locked onto Hunter Drone.");

            // ---- Rate-limited homing messages ----
            // Send on the rising edge (first frame of lock-on) for immediate
            // responsiveness, then at ~10 Hz to keep the server flag alive.
            bool shouldSend = rising != HomingTarget.None;
            if (!shouldSend)
            {
                _homingSendTimer -= Time.deltaTime;
                if (_homingSendTimer <= 0f)
                {
                    shouldSend = true;
                    _homingSendTimer = HomingSendInterval;
                }
            }
            else
            {
                _homingSendTimer = HomingSendInterval;
            }

            if (shouldSend)
            {
                if ((nowTargeting & HomingTarget.Gunship) != 0)
                    NetworkClient.Send(new AC130PrepareHomingMessage());
                if ((nowTargeting & HomingTarget.Bomber) != 0)
                    NetworkClient.Send(new BomberPrepareHomingMessage());
                if ((nowTargeting & HomingTarget.Donut) != 0)
                    NetworkClient.Send(new DonutPrepareHomingMessage());
                if ((nowTargeting & HomingTarget.Bear) != 0)
                    NetworkClient.Send(new BearPrepareHomingMessage());
                if ((nowTargeting & HomingTarget.Harrier) != 0)
                    NetworkClient.Send(new HarrierPrepareHomingMessage());
                if ((nowTargeting & HomingTarget.HunterDrone) != 0)
                    NetworkClient.Send(new HunterDronePrepareHomingMessage());
            }

            _wasTargeting = nowTargeting;
        }

        private static void TryFallbackLock(
            Component marker, Camera cam, HomingTarget flag,
            ref bool result, ref LockOnTarget bestTarget, ref HomingTarget nowTargeting)
        {
            if (marker == null || cam == null)
                return;
            var lot = marker.GetComponent<LockOnTarget>();
            if (lot == null)
                return;
            Vector3 toTarget = (marker.transform.position - cam.transform.position).normalized;
            if (Vector3.Dot(toTarget, cam.transform.forward) > 0.7f)
            {
                result = true;
                bestTarget = lot;
                nowTargeting |= flag;
            }
        }
    }

    // ====================================================================
    //  Patch 4: Rocket.ServerInitialize (postfix)
    //
    //  When a rocket is spawned on the server, check if the launcher's
    //  bridge has a pending homing flag. If so, attach RocketHomingBehaviour
    //  toward the appropriate target and clear the flag.
    //
    //  RocketHomingBehaviour is generic (just needs a Transform Target) and
    //  is reused as-is for both the gunship and the bomber proxy.
    // ====================================================================
    [HarmonyPatch(typeof(Rocket), "ServerInitialize")]
    static class RocketHomingPatch
    {
        static void Postfix(Rocket __instance, PlayerInfo launcher)
        {
            if (!NetworkServer.active || launcher == null)
                return;
            if (__instance.GetComponent<CustomSpawnedRocket>() != null)
                return; // AC130/Bomber bomb. Don't home-in on those.

            // ---- AC130 gunship homing ----
            var ac130Bridge = launcher.GetComponent<AC130NetworkBridge>();
            if (ac130Bridge != null && ac130Bridge.PendingGunshipHoming)
            {
                var gunshipMarker = Object.FindFirstObjectByType<AC130GunshipMarker>();
                if (gunshipMarker != null)
                {
                    ac130Bridge.PendingGunshipHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = gunshipMarker.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward gunship at {gunshipMarker.transform.position}."
                    );
                }
            }

            // ---- Stealth bomber homing ----
            var bomberBridge = launcher.GetComponent<BomberNetworkBridge>();
            if (bomberBridge != null && bomberBridge.PendingBomberHoming)
            {
                var bomberMarker = Object.FindFirstObjectByType<BomberMarker>();
                if (bomberMarker != null)
                {
                    bomberBridge.PendingBomberHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = bomberMarker.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward bomber at {bomberMarker.transform.position}."
                    );
                }
            }

            // ---- Donut homing ----
            var donutBridge = launcher.GetComponent<DonutNetworkBridge>();
            if (donutBridge != null && donutBridge.PendingDonutHoming)
            {
                var donutMarker = Object.FindFirstObjectByType<DonutMarker>();
                if (donutMarker != null)
                {
                    donutBridge.PendingDonutHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = donutMarker.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward Donut at {donutMarker.transform.position}."
                    );
                }
            }

            // ---- Bear homing ----
            var bearBridge = launcher.GetComponent<BearNetworkBridge>();
            if (bearBridge != null && bearBridge.PendingBearHoming)
            {
                var nearestBear = FindNearestBear(__instance.transform.position);
                if (nearestBear != null)
                {
                    bearBridge.PendingBearHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = nearestBear.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward Bear at {nearestBear.transform.position}."
                    );
                }
            }

            // ---- Harrier homing ----
            var harrierBridge = launcher.GetComponent<HarrierNetworkBridge>();
            if (harrierBridge != null && harrierBridge.PendingHarrierHoming)
            {
                var harrierMarker = Object.FindFirstObjectByType<HarrierMarker>();
                if (harrierMarker != null)
                {
                    harrierBridge.PendingHarrierHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = harrierMarker.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward Harrier at {harrierMarker.transform.position}."
                    );
                }
            }

            // ---- Hunter Drone homing ----
            var hunterDroneBridge = launcher.GetComponent<HunterDroneNetworkBridge>();
            if (hunterDroneBridge != null && hunterDroneBridge.PendingHunterDroneHoming)
            {
                var nearestDrone = FindNearestHunterDrone(__instance.transform.position);
                if (nearestDrone != null)
                {
                    hunterDroneBridge.PendingHunterDroneHoming = false;
                    var homing = __instance.gameObject.AddComponent<RocketHomingBehaviour>();
                    homing.Target = nearestDrone.transform;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LockOn] Rocket homing toward Hunter Drone at {nearestDrone.transform.position}."
                    );
                }
            }
        }

        private static BearMarker FindNearestBear(Vector3 from)
        {
            var bears = Object.FindObjectsByType<BearMarker>(FindObjectsSortMode.None);
            BearMarker best = null;
            float bestDist = float.MaxValue;

            foreach (var bear in bears)
            {
                float d = Vector3.Distance(from, bear.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = bear;
                }
            }

            return best;
        }

        private static HunterDroneMarker FindNearestHunterDrone(Vector3 from)
        {
            var drones = Object.FindObjectsByType<HunterDroneMarker>(FindObjectsSortMode.None);
            HunterDroneMarker best = null;
            float bestDist = float.MaxValue;

            foreach (var drone in drones)
            {
                float d = Vector3.Distance(from, drone.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = drone;
                }
            }

            return best;
        }
    }
}
