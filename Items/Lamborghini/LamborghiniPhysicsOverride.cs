using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal static class LamborghiniPhysicsOverride
    {
        private static readonly FieldInfo SettingsField =
            AccessTools.Field(typeof(GolfCartMovement), "settings");

        private static readonly PropertyInfo MaxForwardSpeedProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "MaxForwardSpeed");

        private static readonly PropertyInfo MaxBackwardSpeedProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "MaxBackwardSpeed");

        private static readonly PropertyInfo AccelerationTorqueProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "MaxForwardAccelerationTorque");

        private static readonly PropertyInfo MaxSteeringAngleProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "MaxSteeringAngle");

        private static readonly PropertyInfo SteeringSensitivityProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "SteeringInputSensitivity");

        private static readonly PropertyInfo CenterOfMassProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "LocalCenterOfMass");

        private static readonly PropertyInfo MaxBackwardAccelerationTorqueProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "MaxBackwardAccelerationTorque");

        private static readonly PropertyInfo ForwardAttenuationThresholdProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "ForwardAccelerationAttenuationSpeedThreshold");

        private static readonly PropertyInfo BackwardAttenuationThresholdProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "BackwardAccelerationAttenuationSpeedThreshold");

        private static readonly PropertyInfo JumpSpeedProp =
            AccessTools.Property(typeof(GolfCartMovementSettings), "JumpSpeed");

        public static void Apply(GolfCartInfo cart)
        {
            if (cart == null || cart.Movement == null)
                return;

            var movement = cart.Movement;
            var originalSettings =
                (GolfCartMovementSettings)SettingsField?.GetValue(movement);
            if (originalSettings == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[Lamborghini] Could not read GolfCartMovement.settings; "
                        + "physics override skipped."
                );
                return;
            }

            var cloned = Object.Instantiate(originalSettings);

            var cfg = ModConfig.Lamborghini;

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] PhysicsOverride: original settings — "
                    + $"MaxFwdSpeed={originalSettings.MaxForwardSpeed}, "
                    + $"MaxBwdSpeed={originalSettings.MaxBackwardSpeed}, "
                    + $"FwdTorque={originalSettings.MaxForwardAccelerationTorque}, "
                    + $"BwdTorque={originalSettings.MaxBackwardAccelerationTorque}, "
                    + $"FwdAttenuation={originalSettings.ForwardAccelerationAttenuationSpeedThreshold}, "
                    + $"BwdAttenuation={originalSettings.BackwardAccelerationAttenuationSpeedThreshold}, "
                    + $"SteerAngle={originalSettings.MaxSteeringAngle}, "
                    + $"SteerSens={originalSettings.SteeringInputSensitivity}"
            );

            MaxForwardSpeedProp?.SetValue(cloned, cfg.MaxForwardSpeed.Value);
            MaxBackwardSpeedProp?.SetValue(cloned, cfg.MaxBackwardSpeed.Value);
            // Wheel torque must stay below what the friction curve can transmit,
            // otherwise the wheels spin freely (fwdSlip ≈ 1.0) and stiffness is
            // irrelevant. With 4 wheels sharing the load, 500 Nm each = 2000 Nm total,
            // which is about what the grip can handle at ~3000 N normal force per wheel.
            AccelerationTorqueProp?.SetValue(cloned, 500f);
            MaxBackwardAccelerationTorqueProp?.SetValue(cloned, 400f);
            MaxSteeringAngleProp?.SetValue(cloned, cfg.MaxSteeringAngle.Value);
            SteeringSensitivityProp?.SetValue(cloned, cfg.SteeringSensitivity.Value);

            // Set attenuation thresholds to match the max speeds so acceleration
            // doesn't taper off prematurely. Using 0.95 keeps full power until
            // very close to top speed.
            ForwardAttenuationThresholdProp?.SetValue(cloned, cfg.MaxForwardSpeed.Value * 0.95f);
            BackwardAttenuationThresholdProp?.SetValue(cloned, cfg.MaxBackwardSpeed.Value * 0.95f);

            if (cfg.JumpSpeed.Value > 0f)
                JumpSpeedProp?.SetValue(cloned, cfg.JumpSpeed.Value);

            var com = cloned.LocalCenterOfMass;
            com.y = cfg.CenterOfMassY.Value;
            com.z = cfg.CenterOfMassZ.Value;
            CenterOfMassProp?.SetValue(cloned, com);

            SettingsField.SetValue(movement, cloned);

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] PhysicsOverride: applied — "
                    + $"MaxFwdSpeed={cloned.MaxForwardSpeed}, "
                    + $"MaxBwdSpeed={cloned.MaxBackwardSpeed}, "
                    + $"FwdTorque={cloned.MaxForwardAccelerationTorque}, "
                    + $"BwdTorque={cloned.MaxBackwardAccelerationTorque}, "
                    + $"FwdAttenuation={cloned.ForwardAccelerationAttenuationSpeedThreshold}, "
                    + $"BwdAttenuation={cloned.BackwardAccelerationAttenuationSpeedThreshold}, "
                    + $"SteerAngle={cloned.MaxSteeringAngle}, "
                    + $"SteerSens={cloned.SteeringInputSensitivity}, "
                    + $"CoM={cloned.LocalCenterOfMass}"
            );

            var rb = movement.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = cfg.Mass.Value;
                rb.angularDamping = 10f;
                rb.SetCenterOfMassAndInertiaTensor(cloned.LocalCenterOfMass);
                IssaPluginPlugin.Log.LogInfo(
                    $"[Lamborghini] PhysicsOverride: Rigidbody mass={rb.mass}, "
                        + $"angularDrag={rb.angularDamping}, CoM={rb.centerOfMass}"
                );
            }
        }
    }
}
