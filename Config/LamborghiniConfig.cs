using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace IssaPlugin
{
    public class LamborghiniConfig
    {
        private const string Section = "Lamborghini";

        public ConfigEntry<Key> GiveKey { get; private set; }

        public ConfigEntry<float> MaxForwardSpeed { get; private set; }
        public ConfigEntry<float> MaxBackwardSpeed { get; private set; }
        public ConfigEntry<float> AccelerationTorque { get; private set; }
        public ConfigEntry<float> MaxSteeringAngle { get; private set; }
        public ConfigEntry<float> SteeringSensitivity { get; private set; }
        public ConfigEntry<float> SidewaysFrictionStiffness { get; private set; }
        public ConfigEntry<float> ForwardFrictionStiffness { get; private set; }
        public ConfigEntry<float> CenterOfMassY { get; private set; }
        public ConfigEntry<float> JumpSpeed { get; private set; }
        public ConfigEntry<float> Lifetime { get; private set; }

        public LamborghiniConfig(ConfigFile cfg, GlobalConfig global)
        {
            GiveKey = cfg.Bind(
                Section,
                "GiveKey",
                Key.None,
                "Hotkey to give yourself a Lamborghini (debug/testing)."
            );

            MaxForwardSpeed = cfg.Bind(
                Section,
                "MaxForwardSpeed",
                18f,
                new ConfigDescription(
                    "Top forward speed of the Lamborghini (base golf cart is ~12).",
                    new AcceptableValueRange<float>(5f, 60f)
                )
            );

            MaxBackwardSpeed = cfg.Bind(
                Section,
                "MaxBackwardSpeed",
                8f,
                new ConfigDescription(
                    "Top reverse speed of the Lamborghini (base golf cart is ~6).",
                    new AcceptableValueRange<float>(1f, 30f)
                )
            );

            AccelerationTorque = cfg.Bind(
                Section,
                "AccelerationTorque",
                600f,
                new ConfigDescription(
                    "Wheel torque applied when accelerating (base golf cart is ~400).",
                    new AcceptableValueRange<float>(100f, 2000f)
                )
            );

            MaxSteeringAngle = cfg.Bind(
                Section,
                "MaxSteeringAngle",
                30f,
                new ConfigDescription(
                    "Maximum steering angle in degrees. Lower = more stable at speed (base is ~40).",
                    new AcceptableValueRange<float>(10f, 60f)
                )
            );

            SteeringSensitivity = cfg.Bind(
                Section,
                "SteeringSensitivity",
                8f,
                new ConfigDescription(
                    "How quickly steering responds to input.",
                    new AcceptableValueRange<float>(1f, 20f)
                )
            );

            SidewaysFrictionStiffness = cfg.Bind(
                Section,
                "SidewaysFrictionStiffness",
                1.5f,
                new ConfigDescription(
                    "Sideways friction stiffness. Higher = less drift (base is ~1.0).",
                    new AcceptableValueRange<float>(0.1f, 5f)
                )
            );

            ForwardFrictionStiffness = cfg.Bind(
                Section,
                "ForwardFrictionStiffness",
                1.0f,
                new ConfigDescription(
                    "Forward friction stiffness (base is ~1.0).",
                    new AcceptableValueRange<float>(0.1f, 5f)
                )
            );

            CenterOfMassY = cfg.Bind(
                Section,
                "CenterOfMassY",
                -0.3f,
                new ConfigDescription(
                    "Local Y offset of the center of mass. Lower = more planted, less tippy.",
                    new AcceptableValueRange<float>(-2f, 2f)
                )
            );

            JumpSpeed = cfg.Bind(
                Section,
                "JumpSpeed",
                0f,
                new ConfigDescription(
                    "Jump speed override. 0 uses the base golf cart's default.",
                    new AcceptableValueRange<float>(0f, 30f)
                )
            );

            Lifetime = cfg.Bind(
                Section,
                "Lifetime",
                0f,
                new ConfigDescription(
                    "Seconds the Lamborghini survives before the server despawns it. 0 = persists until hole end.",
                    new AcceptableValueRange<float>(0f, 600f)
                )
            );
        }
    }
}
