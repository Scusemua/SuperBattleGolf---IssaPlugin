using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IssaPlugin.Items;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Patches
{
    [HarmonyPatch(typeof(Rocket), "Awake")]
    static class RocketAwakePatch
    {
        static void Postfix(Rocket __instance)
        {
            if (!PredatorMissileItem.ActiveMissileRockets.Contains(__instance))
                return;

            var entity = __instance.GetComponent<Entity>();
            if (entity != null && entity.HasRigidbody)
            {
                entity.Rigidbody.linearVelocity =
                    Vector3.down * ModConfig.PredatorMissile.FallSpeed.Value;
            }
        }
    }

    /// <summary>
    /// Applies the AC130 rocket speed override on every peer.
    ///
    /// Hooked on OnStartClient rather than Awake because the rocket's launcher SyncVar —
    /// which is how an AC130 rocket is recognised — is only populated once Mirror has
    /// applied the spawn payload, which happens after Awake. OnStartClient still runs
    /// before the first physics step, and fires on the host as well as remote clients.
    /// </summary>
    [HarmonyPatch(typeof(Rocket), "OnStartClient")]
    static class RocketStartClientSpeedPatch
    {
        static void Postfix(Rocket __instance)
        {
            AC130RocketSpeed.TryApply(__instance);
        }
    }

    [HarmonyPatch(typeof(Rocket), "ServerExplode")]
    class Patch_Rocket_ServerExplode
    {
        static void Postfix(Rocket __instance, Vector3 worldPosition)
        {
            int hitCount = Physics.OverlapSphereNonAlloc(
                worldPosition,
                8f,
                ItemHelper.OverlapBuffer,
                Physics.AllLayers,
                QueryTriggerInteraction.Collide
            );

            // Remove returns true if the ID was present, cleaning up the set at the
            // same time. Bombing-run rockets must not count as hits on their own proxy,
            // and Harrier-fired rockets must not count as hits on the HarrierHitReceiver.
            bool isBomberDrop = StealthBomberItem.ActiveBomberDropRocketIds.Remove(
                __instance.GetInstanceID()
            );
            bool isHarrierShot = HarrierItem.ActiveHarrierRocketIds.Remove(
                __instance.GetInstanceID(),
                out NetworkConnectionToClient harrierSummonerConn
            );

            for (int hi = 0; hi < hitCount; hi++)
            {
                var hit = ItemHelper.OverlapBuffer[hi];
                var ac130HitReceiver = hit.GetComponentInParent<AC130HitReceiver>();
                if (ac130HitReceiver != null)
                {
                    IssaPluginPlugin.Log.LogInfo(
                        $"[AC130] Rocket exploded within range — notifying AC130HitReceiver."
                    );
                    ac130HitReceiver.OnHit?.Invoke();
                }

                if (!isBomberDrop)
                {
                    var stealthBomberProxy = hit.GetComponentInParent<BomberProxyBehaviour>();
                    if (stealthBomberProxy != null)
                    {
                        stealthBomberProxy.LastHitWorldPos = worldPosition;
                        stealthBomberProxy.OnHit();
                    }
                }

                var donutHitReceiver = hit.GetComponentInParent<DonutHitReceiver>();
                if (donutHitReceiver != null)
                {
                    donutHitReceiver.OnHit();
                }

                var wallChunk = hit.GetComponentInParent<PlaceableWallDestructionBehaviour>();
                if (wallChunk != null)
                {
                    wallChunk.ApplyExplosionDamage(worldPosition, 8f);
                }

                if (!isHarrierShot)
                {
                    var harrierHitReceiver = hit.GetComponentInParent<HarrierHitReceiver>();
                    if (harrierHitReceiver != null)
                    {
                        harrierHitReceiver.LastHitWorldPos = worldPosition;
                        harrierHitReceiver.OnHit?.Invoke();
                    }
                }

                // Hunter Drone: a single rocket impact destroys the drone.
                var hunterDroneBehaviour = hit.GetComponentInParent<HunterDroneBehaviour>();
                hunterDroneBehaviour?.ShootDown();
            }

            // Notify the Harrier summoner when their rocket hits a player.
            if (isHarrierShot && harrierSummonerConn != null)
            {
                var notified = new List<PlayerInfo>();
                for (int ni = 0; ni < hitCount; ni++)
                {
                    var pi = ItemHelper.OverlapBuffer[ni].GetComponentInParent<PlayerInfo>();
                    if (pi != null && !notified.Contains(pi))
                    {
                        notified.Add(pi);
                        harrierSummonerConn.Send(
                            new HitNotificationMessage
                            {
                                Message = $"Harrier hit {pi.PlayerId.PlayerName}!",
                            }
                        );
                    }
                }
            }
        }
    }

    [HarmonyPatch(typeof(Rocket), "OnFixedBUpdate")]
    static class RocketFixedBUpdatePatch
    {
        private static readonly AccessTools.FieldRef<Rocket, float> DistanceTravelledRef =
            AccessTools.FieldRefAccess<Rocket, float>("distanceTravelled");

        static bool Prefix(Rocket __instance)
        {
            // Javelin rockets: fully suppress OnFixedBUpdate so JavelinRocketBehaviour
            // has exclusive control over velocity. Return false = skip the original.
            if (JavelinItem.ActiveJavelinRockets.Contains(__instance))
                return false;

            // Predator Missile rockets: zero distanceTravelled so the range-limit
            // never fires, but allow the rest of OnFixedBUpdate to run normally
            // (the client overrides velocity every frame via MissileSetVelocityMessage).
            if (PredatorMissileItem.ActiveMissileRockets.Contains(__instance))
                DistanceTravelledRef(__instance) = 0f;

            return true;
        }
    }

    [HarmonyPatch(typeof(Rocket), "OnLateBUpdate")]
    static class RocketLateBUpdatePatch
    {
        static bool Prefix(Rocket __instance)
        {
            // Javelin rockets: suppress OnLateBUpdate so it never calls
            // LookRotation(linearVelocity) — which writes Quaternion.identity to the
            // transform when velocity is zero (Turning phase), undoing our rotation work.
            return !JavelinItem.ActiveJavelinRockets.Contains(__instance);
        }
    }
}
