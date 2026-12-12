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
            MaxForwardSpeedProp?.SetValue(cloned, cfg.MaxForwardSpeed.Value);
            MaxBackwardSpeedProp?.SetValue(cloned, cfg.MaxBackwardSpeed.Value);
            AccelerationTorqueProp?.SetValue(cloned, cfg.AccelerationTorque.Value);
            MaxSteeringAngleProp?.SetValue(cloned, cfg.MaxSteeringAngle.Value);
            SteeringSensitivityProp?.SetValue(cloned, cfg.SteeringSensitivity.Value);

            if (cfg.JumpSpeed.Value > 0f)
                JumpSpeedProp?.SetValue(cloned, cfg.JumpSpeed.Value);

            var com = cloned.LocalCenterOfMass;
            com.y = cfg.CenterOfMassY.Value;
            CenterOfMassProp?.SetValue(cloned, com);

            SettingsField.SetValue(movement, cloned);

            var rb = movement.GetComponent<Rigidbody>();
            if (rb != null)
                rb.SetCenterOfMassAndInertiaTensor(cloned.LocalCenterOfMass);
        }
    }
}
