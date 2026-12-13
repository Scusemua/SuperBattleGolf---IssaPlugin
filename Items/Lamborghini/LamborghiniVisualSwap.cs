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

        private static readonly FieldInfo FrontLeft =
            AccessTools.Field(typeof(GolfCartMovement), "frontLeftWheelCollider");
        private static readonly FieldInfo FrontRight =
            AccessTools.Field(typeof(GolfCartMovement), "frontRightWheelCollider");
        private static readonly FieldInfo BackLeft =
            AccessTools.Field(typeof(GolfCartMovement), "backLeftWheelCollider");
        private static readonly FieldInfo BackRight =
            AccessTools.Field(typeof(GolfCartMovement), "backRightWheelCollider");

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
            model.transform.localPosition = new Vector3(0.4f, 0.1f, 0f);
            model.transform.localRotation = Quaternion.identity;

            StripNetworkComponents(model);
            SetupColliders(model, cart.Movement);

            if (AllRenderersField != null)
                AllRenderersField.SetValue(cart, new MeshRenderer[0]);

            return model;
        }

        private static void StripNetworkComponents(GameObject root)
        {
            foreach (var nb in root.GetComponentsInChildren<NetworkBehaviour>(true))
                Object.DestroyImmediate(nb);
            foreach (var ni in root.GetComponentsInChildren<NetworkIdentity>(true))
                Object.DestroyImmediate(ni);
            foreach (var rb in root.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(rb);
        }

        private static void SetupColliders(GameObject model, GolfCartMovement movement)
        {
            var colliders = model.GetComponentsInChildren<Collider>(true);
            if (colliders.Length == 0) return;

            var wheelColliders = new[]
            {
                FrontLeft?.GetValue(movement) as WheelCollider,
                FrontRight?.GetValue(movement) as WheelCollider,
                BackLeft?.GetValue(movement) as WheelCollider,
                BackRight?.GetValue(movement) as WheelCollider,
            };

            foreach (var col in colliders)
            {
                col.hasModifiableContacts = true;
                foreach (var wc in wheelColliders)
                {
                    if (wc != null)
                        Physics.IgnoreCollision(col, wc);
                }
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] Set up {colliders.Length} collider(s) on visual model."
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
