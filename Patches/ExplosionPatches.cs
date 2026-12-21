using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IssaPlugin.Items;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Patches
{
    /// Scales the explosion hit radius, VFX, and knockback for custom-item rockets
    /// that have a scale != 1 registered in ExplosionScaler.
    ///
    /// The Prefix temporarily inflates RocketExplosionRange so the base game's own
    /// OverlapSphere (the real hit detection / HitWithItem pass) covers the scaled
    /// radius. The Postfix restores the original value, broadcasts bigger VFX, and
    /// adds bonus knockback force. ServerExplode is single-threaded on the server,
    /// so the temporary mutation is safe.
    [HarmonyPatch]
    static class ServerExplodeScalePatch
    {
        static readonly Collider[] overlappingColliderBuffer = new Collider[100];

        static readonly HashSet<Rigidbody> processedBuffer = new HashSet<Rigidbody>();

        private static readonly FieldInfo RocketExplosionRangeField =
            typeof(ItemSettings).GetField(
                "<RocketExplosionRange>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance
            );

        private static float _savedRange;
        private static bool _rangeOverridden;

        static MethodBase TargetMethod() => AccessTools.Method(typeof(Rocket), "ServerExplode");

        static void Prefix(Rocket __instance)
        {
            _rangeOverridden = false;

            float scale = ExplosionScaler.GetScale(__instance);
            if (scale <= 0f || Mathf.Approximately(scale, 1f))
                return;

            if (RocketExplosionRangeField == null)
                return;

            var settings = GameManager.ItemSettings;
            _savedRange = settings.RocketExplosionRange;
            RocketExplosionRangeField.SetValue(settings, _savedRange * scale);
            _rangeOverridden = true;
        }

        static void Postfix(Rocket __instance, Vector3 worldPosition)
        {
            if (_rangeOverridden)
            {
                RocketExplosionRangeField.SetValue(GameManager.ItemSettings, _savedRange);
                _rangeOverridden = false;
            }

            float scale = ExplosionScaler.GetScale(__instance);
            ExplosionScaler.Unregister(__instance);

            if (scale <= 0f || Mathf.Approximately(scale, 1f))
                return;

            float baseRange = GameManager.ItemSettings.RocketExplosionRange;
            float scaledRange = baseRange * scale;

            IssaPluginPlugin.Log.LogInfo(
                $"[Explosion] Custom rocket scale={scale:F2}, "
                    + $"baseRange={baseRange:F1}, scaledRange={scaledRange:F1}"
            );

            NetworkServer.SendToAll(
                new ScaledExplosionVfxMessage { Position = worldPosition, Scale = scale }
            );

            // Bonus knockback at the scaled radius.
            int layerMask = GameManager.LayerSettings.RocketHittablesMask;
            int hitCount = Physics.OverlapSphereNonAlloc(
                worldPosition,
                scaledRange,
                overlappingColliderBuffer,
                layerMask,
                QueryTriggerInteraction.Ignore
            );

            float bonusForce = (scale - 1f) * 25f;
            var processed = processedBuffer;
            processed.Clear();

            var immuneGuids = Items.MeteorShowerNetworkBridge.ImmunePlayerGuids;
            ulong launcherGuid = 0;
            if (immuneGuids.Count > 0)
            {
                var launcher = __instance.Launcher;
                if (launcher != null)
                    launcherGuid = launcher.PlayerId.Guid;
            }

            for (int i = 0; i < hitCount; i++)
            {
                var col = overlappingColliderBuffer[i];
                var rb = col.GetComponentInParent<Rigidbody>();
                if (rb != null && processed.Add(rb))
                {
                    if (launcherGuid != 0 && immuneGuids.Contains(launcherGuid))
                    {
                        var pi = col.GetComponentInParent<PlayerInfo>();
                        if (pi != null && pi.PlayerId.Guid == launcherGuid)
                            continue;
                    }

                    rb.AddExplosionForce(
                        bonusForce,
                        worldPosition,
                        scaledRange,
                        0.3f,
                        ForceMode.VelocityChange
                    );
                }
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Explosion] Bonus force={bonusForce:F1} applied to "
                    + $"{processed.Count} rigidbodies within {scaledRange:F1}m"
            );
        }
    }
}
