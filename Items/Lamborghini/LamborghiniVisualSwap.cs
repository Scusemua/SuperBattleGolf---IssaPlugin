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

        private static readonly Color[] CarColors = new[]
        {
            new Color(0.85f, 0.12f, 0.12f),  // Red
            new Color(0.10f, 0.10f, 0.90f),  // Blue
            new Color(0.10f, 0.75f, 0.15f),  // Green
            new Color(0.95f, 0.95f, 0.95f),  // White
            new Color(0.08f, 0.08f, 0.08f),  // Black
            new Color(0.55f, 0.10f, 0.80f),  // Purple
            new Color(1.00f, 0.40f, 0.70f),  // Pink
            new Color(1.00f, 0.65f, 0.00f),  // Orange
            new Color(1.00f, 0.85f, 0.00f),  // Yellow
            new Color(0.00f, 0.85f, 0.85f),  // Cyan
            new Color(0.00f, 0.40f, 0.25f),  // Dark Emerald
            new Color(0.357f, 0.173f, 0.502f),  // Viola 30
            new Color(1.00f, 0.75f, 0.80f),  // Light Pink
        };

        private static readonly FieldInfo FrontLeft =
            AccessTools.Field(typeof(GolfCartMovement), "frontLeftWheelCollider");
        private static readonly FieldInfo FrontRight =
            AccessTools.Field(typeof(GolfCartMovement), "frontRightWheelCollider");
        private static readonly FieldInfo BackLeft =
            AccessTools.Field(typeof(GolfCartMovement), "backLeftWheelCollider");
        private static readonly FieldInfo BackRight =
            AccessTools.Field(typeof(GolfCartMovement), "backRightWheelCollider");

        public static byte PickRandomColorIndex() =>
            (byte)Random.Range(0, CarColors.Length);

        public static GameObject Apply(GolfCartInfo cart, byte colorIndex)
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
            ApplyColor(model, colorIndex);

            if (AllRenderersField != null)
                AllRenderersField.SetValue(cart, model.GetComponentsInChildren<MeshRenderer>());

            return model;
        }

        private static void ApplyColor(GameObject model, byte colorIndex)
        {
            if (colorIndex >= CarColors.Length) return;
            var color = CarColors[colorIndex];

            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var mat in renderer.materials)
                {
                    if (mat.name.StartsWith("CARSKIN_SKIN1"))
                    {
                        mat.color = color;
                        if (mat.HasProperty("_BaseColor"))
                            mat.SetColor("_BaseColor", color);
                        if (mat.HasProperty("_Metallic"))
                            mat.SetFloat("_Metallic", ModConfig.Lamborghini.PaintMetallic.Value);
                    }
                }
            }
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

        public static void ApplyFull(GolfCartInfo cart, byte colorIndex)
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
            marker.TurboFuelMax = cfg.TurboFuel.Value;
            marker.TurboFuelRemaining = cfg.TurboFuel.Value;

            marker.LamboModel = Apply(cart, colorIndex);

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
                    ApplyFull(cart, msg.ColorIndex);
                    return;
                }
            }

            IssaPluginPlugin.Instance.StartCoroutine(
                WaitForSpawnThenApply(msg.CartNetId, msg.ColorIndex)
            );
        }

        private static IEnumerator WaitForSpawnThenApply(uint netId, byte colorIndex)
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
                ApplyFull(cart, colorIndex);
        }
    }
}
