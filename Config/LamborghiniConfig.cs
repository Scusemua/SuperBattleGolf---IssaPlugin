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
        public ConfigEntry<float> SteeringTorque { get; private set; }
        public ConfigEntry<float> SidewaysFrictionStiffness { get; private set; }
        public ConfigEntry<float> ForwardFrictionStiffness { get; private set; }
        public ConfigEntry<float> Mass { get; private set; }
        public ConfigEntry<float> CenterOfMassY { get; private set; }
        public ConfigEntry<float> JumpSpeed { get; private set; }
        public ConfigEntry<float> Lifetime { get; private set; }

        public ConfigEntry<float> ModelOffsetX { get; private set; }
        public ConfigEntry<float> ModelOffsetY { get; private set; }
        public ConfigEntry<float> ModelOffsetZ { get; private set; }

        public ConfigEntry<float> SeatOffsetX { get; private set; }
        public ConfigEntry<float> SeatOffsetY { get; private set; }
        public ConfigEntry<float> SeatOffsetZ { get; private set; }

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
                30f,
                new ConfigDescription(
                    "Top forward speed of the Lamborghini (base golf cart is ~12).",
                    new AcceptableValueRange<float>(5f, 999f)
                )
            );

            MaxBackwardSpeed = cfg.Bind(
                Section,
                "MaxBackwardSpeed",
                12f,
                new ConfigDescription(
                    "Top reverse speed of the Lamborghini (base golf cart is ~6).",
                    new AcceptableValueRange<float>(1f, 999f)
                )
            );

            AccelerationTorque = cfg.Bind(
                Section,
                "AccelerationTorque",
                5000f,
                new ConfigDescription(
                    "Wheel torque applied when accelerating (base golf cart is ~400). " +
                    "Needs to be high to overcome the vehicle mass.",
                    new AcceptableValueRange<float>(100f, 50000f)
                )
            );

            MaxSteeringAngle = cfg.Bind(
                Section,
                "MaxSteeringAngle",
                25f,
                new ConfigDescription(
                    "Maximum steering angle in degrees. Lower = more stable at speed (base is ~40).",
                    new AcceptableValueRange<float>(10f, 90f)
                )
            );

            SteeringSensitivity = cfg.Bind(
                Section,
                "SteeringSensitivity",
                12f,
                new ConfigDescription(
                    "How quickly steering responds to input.",
                    new AcceptableValueRange<float>(1f, 50f)
                )
            );

            SteeringTorque = cfg.Bind(
                Section,
                "SteeringTorque",
                15000f,
                new ConfigDescription(
                    "Direct yaw torque applied when steering. Higher = sharper turns. " +
                    "This supplements the WheelCollider steering for snappier response.",
                    new AcceptableValueRange<float>(0f, 100000f)
                )
            );

            SidewaysFrictionStiffness = cfg.Bind(
                Section,
                "SidewaysFrictionStiffness",
                3.0f,
                new ConfigDescription(
                    "Sideways friction stiffness. Higher = less drift (base is ~1.0).",
                    new AcceptableValueRange<float>(0.1f, 10f)
                )
            );

            ForwardFrictionStiffness = cfg.Bind(
                Section,
                "ForwardFrictionStiffness",
                1.0f,
                new ConfigDescription(
                    "Forward friction stiffness (base is ~1.0).",
                    new AcceptableValueRange<float>(0.1f, 10f)
                )
            );

            Mass = cfg.Bind(
                Section,
                "Mass",
                1200f,
                new ConfigDescription(
                    "Rigidbody mass of the Lamborghini. Lower = snappier acceleration. " +
                    "Base golf cart is ~1000.",
                    new AcceptableValueRange<float>(200f, 10000f)
                )
            );

            CenterOfMassY = cfg.Bind(
                Section,
                "CenterOfMassY",
                -1.0f,
                new ConfigDescription(
                    "Local Y offset of the center of mass. Lower = more planted, less tippy.",
                    new AcceptableValueRange<float>(-5f, 2f)
                )
            );

            JumpSpeed = cfg.Bind(
                Section,
                "JumpSpeed",
                0f,
                new ConfigDescription(
                    "Jump speed override. 0 uses the base golf cart's default.",
                    new AcceptableValueRange<float>(0f, 500f)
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

            ModelOffsetX = cfg.Bind(
                Section,
                "ModelOffsetX",
                0.4f,
                new ConfigDescription(
                    "Local X offset of the Lamborghini visual model relative to the cart root. " +
                    "Positive = shift model right (moves driver seat left toward cart seat 0).",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );

            ModelOffsetY = cfg.Bind(
                Section,
                "ModelOffsetY",
                0.1f,
                new ConfigDescription(
                    "Local Y offset of the Lamborghini visual model. Positive = raise the car body around the player.",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );

            ModelOffsetZ = cfg.Bind(
                Section,
                "ModelOffsetZ",
                0f,
                new ConfigDescription(
                    "Local Z offset of the Lamborghini visual model. Positive = forward.",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );

            SeatOffsetX = cfg.Bind(
                Section,
                "SeatOffsetX",
                0f,
                new ConfigDescription(
                    "Local X offset for the seated player. Negative = shift player left toward driver seat.",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );

            SeatOffsetY = cfg.Bind(
                Section,
                "SeatOffsetY",
                -0.4f,
                new ConfigDescription(
                    "Local Y offset for the seated player. Negative = lower the player into the seat.",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );

            SeatOffsetZ = cfg.Bind(
                Section,
                "SeatOffsetZ",
                0.4f,
                new ConfigDescription(
                    "Local Z offset for the seated player. Positive = forward.",
                    new AcceptableValueRange<float>(-3f, 3f)
                )
            );
        }
    }
}
