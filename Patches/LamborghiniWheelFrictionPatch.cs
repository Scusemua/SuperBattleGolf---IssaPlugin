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

        private static readonly FieldInfo ForwardInputField =
            AccessTools.Field(typeof(GolfCartMovement), "forwardInput");

        private static float _nextLogTime;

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

            ApplyBoost(__instance, marker);
            ApplySteeringBoost(__instance, marker);
            ApplyTurbo(__instance, marker);

            if (Time.time >= _nextLogTime)
            {
                _nextLogTime = Time.time + 1f;
                LogWheelDiag("FL", fl, __instance);
                LogWheelDiag("FR", fr, __instance);
                LogWheelDiag("BL", bl, __instance);
                LogWheelDiag("BR", br, __instance);

                var rb = __instance.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    float speed = Vector3.Dot(rb.linearVelocity, __instance.transform.forward);
                    float lateral = Vector3.Dot(rb.linearVelocity, __instance.transform.right);
                    IssaPluginPlugin.Log.LogInfo(
                        $"[LamboDiag] RB speed={speed:F1} lateral={lateral:F1} " +
                        $"angVelY={rb.angularVelocity.y:F2} mass={rb.mass:F0}"
                    );
                }
            }
        }

        private static void LogWheelDiag(string label, WheelCollider wheel, GolfCartMovement movement)
        {
            if (wheel == null)
            {
                IssaPluginPlugin.Log.LogInfo($"[LamboDiag] {label}: NULL");
                return;
            }

            bool grounded = wheel.GetGroundHit(out WheelHit hit);
            var sp = wheel.suspensionSpring;
            var wpos = wheel.transform.localPosition;
            IssaPluginPlugin.Log.LogInfo(
                $"[LamboDiag] {label}: grounded={grounded} " +
                $"fwdSlip={hit.forwardSlip:F3} sideSlip={hit.sidewaysSlip:F3} " +
                $"fwdStiff={wheel.forwardFriction.stiffness:F2} " +
                $"sideStiff={wheel.sidewaysFriction.stiffness:F2} " +
                $"rpm={wheel.rpm:F0} motorTorque={wheel.motorTorque:F0} " +
                $"suspDist={wheel.suspensionDistance:F2} spring={sp.spring:F0} " +
                $"damper={sp.damper:F0} sprForce={hit.force:F0} " +
                $"localPos=({wpos.x:F2},{wpos.y:F2},{wpos.z:F2}) " +
                $"radius={wheel.radius:F2}"
            );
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

            // Bleed off RPM on airborne wheels so they don't re-contact at
            // thousands of RPM and instantly saturate the friction curve.
            if (!wheel.isGrounded && Mathf.Abs(wheel.rpm) > 500f)
            {
                wheel.motorTorque = 0f;
                wheel.brakeTorque = cfg.AirborneBrakeTorque.Value;
            }
            else
            {
                wheel.brakeTorque = 0f;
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

        private static void ApplyBoost(GolfCartMovement movement, LamborghiniMarker marker)
        {
            // The wheels now provide the primary drive via motorTorque. This boost
            // only adds a gentle push at low speed to help the car feel responsive
            // off the line, tapering to zero before the wheels would start slipping.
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

            // Smooth taper: full boost at standstill, linearly fading to zero at max
            // speed. The 0.4 multiplier keeps the body force below what the tyres can
            // transmit laterally, so sideways friction stiffness still governs cornering.
            float boostForce = cfg.AccelerationTorque.Value * 0.4f * (1f - speedRatio);
            Vector3 force = movement.transform.forward * forwardInput * boostForce;
            rb.AddForce(force, ForceMode.Force);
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
