using System.Collections;
using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal static class LamborghiniVisualSwap
    {
        private static readonly FieldInfo AllRenderersField =
            AccessTools.Field(typeof(GolfCartInfo), "allRenderers");

        public static GameObject Apply(GolfCartInfo cart)
        {
            if (cart == null)
                return null;

            foreach (var r in cart.GetComponentsInChildren<MeshRenderer>())
                r.enabled = false;

            var prefab = AssetLoader.LamborghiniPrefab;
            if (prefab == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[Lamborghini] LamborghiniPrefab is null; visual swap skipped."
                );
                return null;
            }

            var model = Object.Instantiate(prefab, cart.transform);
            var cfg = ModConfig.Lamborghini;
            model.transform.localPosition = new Vector3(
                cfg.ModelOffsetX.Value,
                cfg.ModelOffsetY.Value,
                cfg.ModelOffsetZ.Value
            );
            model.transform.localRotation = Quaternion.identity;

            StripPhysicsAndNetworkComponents(model);

            // Set allRenderers to empty so the game's SetMaterial (team coloring)
            // doesn't overwrite the Lambo's own materials with the cart texture.
            if (AllRenderersField != null)
                AllRenderersField.SetValue(cart, new MeshRenderer[0]);

            return model;
        }

        private static void StripPhysicsAndNetworkComponents(GameObject root)
        {
            int stripped = 0;
            foreach (var nb in root.GetComponentsInChildren<NetworkBehaviour>(true))
            {
                Object.DestroyImmediate(nb);
                stripped++;
            }
            foreach (var ni in root.GetComponentsInChildren<NetworkIdentity>(true))
            {
                Object.DestroyImmediate(ni);
                stripped++;
            }
            foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.DestroyImmediate(rb);
                stripped++;
            }
            foreach (var col in root.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(col);
                stripped++;
            }
            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] Stripped {stripped} physics/network components "
                    + "from visual model."
            );
        }

        public static void ApplyFull(GolfCartInfo cart)
        {
            if (cart.GetComponent<LamborghiniMarker>() != null)
                return;

            LamborghiniPhysicsOverride.Apply(cart);

            var marker = cart.gameObject.AddComponent<LamborghiniMarker>();

            var cfg = ModConfig.Lamborghini;
            var fwd = new WheelFrictionCurve
            {
                stiffness = cfg.ForwardFrictionStiffness.Value,
                extremumSlip = 0.4f,
                extremumValue = 1f,
                asymptoteSlip = 0.8f,
                asymptoteValue = 0.5f,
            };
            var side = new WheelFrictionCurve
            {
                stiffness = cfg.SidewaysFrictionStiffness.Value,
                extremumSlip = 0.2f,
                extremumValue = 1f,
                asymptoteSlip = 0.5f,
                asymptoteValue = 0.75f,
            };
            marker.CustomForwardFriction = fwd;
            marker.CustomSidewaysFriction = side;

            marker.LamboModel = Apply(cart);

            if (marker.LamboModel != null && cart.Movement != null)
            {
                var wheelAnimator = cart.gameObject.AddComponent<LamborghiniWheelAnimator>();
                wheelAnimator.Initialize(cart.Movement, marker.LamboModel);
            }
        }

        public static void HandleApplyVisuals(LamborghiniApplyVisualsMessage msg)
        {
            if (NetworkClient.spawned.TryGetValue(msg.CartNetId, out var identity))
            {
                var cart = identity.GetComponent<GolfCartInfo>();
                if (cart != null)
                {
                    ApplyFull(cart);
                    return;
                }
            }

            IssaPluginPlugin.Instance.StartCoroutine(
                WaitForSpawnThenApply(msg.CartNetId)
            );
        }

        private static IEnumerator WaitForSpawnThenApply(uint netId)
        {
            float waited = 0f;
            NetworkIdentity identity = null;
            while (
                !NetworkClient.spawned.TryGetValue(netId, out identity) && waited < 2f
            )
            {
                waited += Time.deltaTime;
                yield return null;
            }

            if (identity == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    $"[Lamborghini] Cart netId={netId} not found after 2s; "
                        + "visual swap skipped."
                );
                yield break;
            }

            var cart = identity.GetComponent<GolfCartInfo>();
            if (cart != null)
                ApplyFull(cart);
        }
    }
}
