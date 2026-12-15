using System.Reflection;
using HarmonyLib;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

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

        [HarmonyPostfix]
        static void Postfix(GolfCartMovement __instance)
        {
            var marker = __instance.GetComponent<LamborghiniMarker>();
            if (marker == null)
                return;

            var fl = FrontLeft?.GetValue(__instance) as WheelCollider;
            var fr = FrontRight?.GetValue(__instance) as WheelCollider;
            var bl = BackLeft?.GetValue(__instance) as WheelCollider;
            var br = BackRight?.GetValue(__instance) as WheelCollider;

            ApplyFriction(fl, marker);
            ApplyFriction(fr, marker);
            ApplyFriction(bl, marker);
            ApplyFriction(br, marker);

            ApplySteeringBoost(__instance, marker);
            ApplyTurbo(__instance, marker);
        }

        private static void ApplyFriction(WheelCollider wheel, LamborghiniMarker marker)
        {
            if (wheel == null)
                return;

            var cfg = ModConfig.Lamborghini;

            var fwd = marker.CustomForwardFriction;
            fwd.stiffness = cfg.ForwardFrictionStiffness.Value;
            wheel.forwardFriction = fwd;

            var side = marker.CustomSidewaysFriction;
            side.stiffness = cfg.SidewaysFrictionStiffness.Value;
            wheel.sidewaysFriction = side;

            wheel.suspensionDistance = cfg.SuspensionDistance.Value;

            var spring = wheel.suspensionSpring;
            spring.spring = cfg.SuspensionSpring.Value;
            spring.damper = cfg.SuspensionDamper.Value;
            wheel.suspensionSpring = spring;

            if (!wheel.isGrounded && Mathf.Abs(wheel.rpm) > 500f)
            {
                wheel.motorTorque = 0f;
                wheel.brakeTorque = cfg.AirborneBrakeTorque.Value;
            }
        }

        private static void ApplySteeringBoost(GolfCartMovement movement, LamborghiniMarker marker)
        {
            var rb = movement.GetComponent<Rigidbody>();
            if (rb == null || rb.IsSleeping()) return;

            float steering = movement.SmoothedSteering;
            if (Mathf.Abs(steering) < 0.01f) return;

            float speed = Vector3.Dot(rb.linearVelocity, movement.transform.forward);
            if (Mathf.Abs(speed) < 0.5f) return;

            float speedFactor = Mathf.Clamp01(Mathf.Abs(speed) / 5f);

            float yawTorque = ModConfig.Lamborghini.SteeringTorque.Value;
            rb.AddTorque(
                movement.transform.up * steering * yawTorque * speedFactor,
                ForceMode.Force
            );
        }

        private static void ApplyTurbo(GolfCartMovement movement, LamborghiniMarker marker)
        {
            if (marker.TurboFuelMax <= 0f) return;

            var cart = movement.GolfCartInfo;
            if (cart == null) return;

            // Local client: handle input, fuel drain, and send start/stop messages
            var localPlayer = GameManager.LocalPlayerInfo;
            if (localPlayer != null)
            {
                var seat = localPlayer.ActiveGolfCartSeat;
                bool isLocalDriver = seat.IsValid() && seat.golfCart == cart && seat.seat == 0;

                if (isLocalDriver)
                {
                    bool shiftHeld = Keyboard.current != null
                        && (Keyboard.current.leftShiftKey.isPressed
                            || Keyboard.current.rightShiftKey.isPressed);

                    bool wantTurbo = shiftHeld && marker.TurboFuelRemaining > 0f;

                    if (wantTurbo && !marker.TurboActive)
                    {
                        marker.TurboActive = true;
                        NetworkClient.Send(
                            new LamborghiniTurboStartMessage { CartNetId = cart.netId }
                        );
                    }
                    else if (!wantTurbo && marker.TurboActive)
                    {
                        marker.TurboActive = false;
                        NetworkClient.Send(
                            new LamborghiniTurboStopMessage { CartNetId = cart.netId }
                        );
                    }

                    if (marker.TurboActive)
                    {
                        marker.TurboFuelRemaining -= Time.deltaTime;
                        if (marker.TurboFuelRemaining <= 0f)
                        {
                            marker.TurboFuelRemaining = 0f;
                            marker.TurboActive = false;
                            NetworkClient.Send(
                                new LamborghiniTurboStopMessage { CartNetId = cart.netId }
                            );
                        }
                    }
                }
                else if (marker.TurboActive)
                {
                    marker.TurboActive = false;
                    NetworkClient.Send(
                        new LamborghiniTurboStopMessage { CartNetId = cart.netId }
                    );
                }
            }

            // Server: apply physics force when turbo is active
            if (!NetworkServer.active) return;
            if (!marker.ServerTurboActive) return;

            // If the driver disconnected or exited, clear turbo server-side.
            if (cart.passengers == null || cart.passengers.Count == 0
                || cart.passengers[0] == null)
            {
                marker.ServerTurboActive = false;
                NetworkServer.SendToAll(
                    new LamborghiniTurboStopMessage { CartNetId = cart.netId }
                );
                return;
            }

            var rb = movement.GetComponent<Rigidbody>();
            if (rb == null || rb.IsSleeping()) return;

            var cfg = ModConfig.Lamborghini;
            float currentSpeed = Vector3.Dot(rb.linearVelocity, movement.transform.forward);
            float maxSpeed = cfg.TurboMaxSpeed.Value;
            float speedRatio = Mathf.Clamp01(Mathf.Max(0f, currentSpeed) / maxSpeed);

            float turboForce = cfg.TurboBoostForce.Value * (1f - speedRatio);
            rb.AddForce(movement.transform.forward * turboForce, ForceMode.Force);
        }
    }
}
