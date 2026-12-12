using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace IssaPlugin.Items
{
    [HarmonyPatch(typeof(GolfCartMovement), "OnBUpdate")]
    static class LamborghiniWheelFrictionPatch
    {
        private static readonly FieldInfo FrontLeft =
            AccessTools.Field(typeof(GolfCartMovement), "frontLeftWheelCollider");

        private static readonly FieldInfo FrontRight =
            AccessTools.Field(typeof(GolfCartMovement), "frontRightWheelCollider");

        private static readonly FieldInfo BackLeft =
            AccessTools.Field(typeof(GolfCartMovement), "backLeftWheelCollider");

        private static readonly FieldInfo BackRight =
            AccessTools.Field(typeof(GolfCartMovement), "backRightWheelCollider");

        private static readonly FieldInfo ForwardInputField =
            AccessTools.Field(typeof(GolfCartMovement), "forwardInput");

        [HarmonyPostfix]
        static void Postfix(GolfCartMovement __instance)
        {
            var marker = __instance.GetComponent<LamborghiniMarker>();
            if (marker == null)
                return;

            ApplyFriction(FrontLeft?.GetValue(__instance) as WheelCollider, marker);
            ApplyFriction(FrontRight?.GetValue(__instance) as WheelCollider, marker);
            ApplyFriction(BackLeft?.GetValue(__instance) as WheelCollider, marker);
            ApplyFriction(BackRight?.GetValue(__instance) as WheelCollider, marker);

            ApplyBoost(__instance, marker);
        }

        private static void ApplyFriction(WheelCollider wheel, LamborghiniMarker marker)
        {
            if (wheel == null)
                return;

            wheel.forwardFriction = marker.CustomForwardFriction;
            wheel.sidewaysFriction = marker.CustomSidewaysFriction;
        }

        private static void ApplyBoost(GolfCartMovement movement, LamborghiniMarker marker)
        {
            var rb = movement.GetComponent<Rigidbody>();
            if (rb == null || rb.IsSleeping()) return;

            int forwardInput = 0;
            if (ForwardInputField != null)
                forwardInput = (int)ForwardInputField.GetValue(movement);

            if (forwardInput == 0) return;

            var cfg = ModConfig.Lamborghini;
            float currentSpeed = Vector3.Dot(
                rb.linearVelocity, movement.transform.forward
            );

            float maxSpeed = forwardInput > 0
                ? cfg.MaxForwardSpeed.Value
                : cfg.MaxBackwardSpeed.Value;

            float speedRatio = Mathf.Abs(currentSpeed) / maxSpeed;
            if (speedRatio >= 1f) return;

            float boostForce = cfg.AccelerationTorque.Value * (1f - speedRatio);
            Vector3 force = movement.transform.forward * forwardInput * boostForce;
            rb.AddForce(force, ForceMode.Force);
        }
    }
}
