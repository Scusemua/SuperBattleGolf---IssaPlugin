using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace IssaPlugin
{
    public class LamborghiniConfig
    {
        private const string Section = "Lamborghini";

        public ConfigEntry<float> Uses { get; private set; }
        public ConfigEntry<Key> GiveKey { get; private set; }

        public ConfigEntry<float> MaxForwardSpeed { get; private set; }
        public ConfigEntry<float> MaxBackwardSpeed { get; private set; }
        public ConfigEntry<float> AccelerationTorque { get; private set; }
        public ConfigEntry<float> MaxSteeringAngle { get; private set; }
        public ConfigEntry<float> SteeringSensitivity { get; private set; }
        public ConfigEntry<float> SteeringTorque { get; private set; }
        public ConfigEntry<float> SidewaysFrictionStiffness { get; private set; }
        public ConfigEntry<float> ForwardFrictionStiffness { get; private set; }
        public ConfigEntry<float> SuspensionDistance { get; private set; }
        public ConfigEntry<float> SuspensionSpring { get; private set; }
        public ConfigEntry<float> SuspensionDamper { get; private set; }
        public ConfigEntry<float> Mass { get; private set; }
        public ConfigEntry<float> CenterOfMassY { get; private set; }
        public ConfigEntry<float> CenterOfMassZ { get; private set; }
        public ConfigEntry<float> AirborneBrakeTorque { get; private set; }
        public ConfigEntry<float> JumpSpeed { get; private set; }
        public ConfigEntry<float> Lifetime { get; private set; }

        public ConfigEntry<float> PaintMetallic { get; private set; }

        public ConfigEntry<float> TurboFuel { get; private set; }
        public ConfigEntry<float> TurboBoostForce { get; private set; }
        public ConfigEntry<float> TurboMaxSpeed { get; private set; }

        public LamborghiniConfig(ConfigFile cfg, GlobalConfig global)
        {
            Uses = cfg.Bind(Section, "Uses", 1f, "Number of uses per Lamborghini item pickup.");

            GiveKey = cfg.Bind(
                Section,
                "GiveKey",
                Key.None,
                "Hotkey to give yourself a Lamborghini (debug/testing)."
            );

            MaxForwardSpeed = cfg.Bind(
                Section,
                "MaxForwardSpeed",
                50f,
                new ConfigDescription(
                    "Top forward speed of the Lamborghini (base golf cart is 15).",
                    new AcceptableValueRange<float>(5f, 999f)
                )
            );

            MaxBackwardSpeed = cfg.Bind(
                Section,
                "MaxBackwardSpeed",
                20f,
                new ConfigDescription(
                    "Top reverse speed of the Lamborghini (base golf cart is 12).",
                    new AcceptableValueRange<float>(1f, 999f)
                )
            );

            AccelerationTorque = cfg.Bind(
                Section,
                "AccelerationTorque",
                3500f,
                new ConfigDescription(
                    "Wheel torque applied when accelerating (base golf cart is 2500). " +
                    "Needs to be high to overcome the vehicle mass.",
                    new AcceptableValueRange<float>(100f, 50000f)
                )
            );

            MaxSteeringAngle = cfg.Bind(
                Section,
                "MaxSteeringAngle",
                25f,
                new ConfigDescription(
                    "Maximum steering angle in degrees. Lower = more stable at speed (base is 30).",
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
                3000f,
                new ConfigDescription(
                    "Direct yaw torque applied when steering. Higher = sharper turns. " +
                    "This supplements the WheelCollider steering for snappier response.",
                    new AcceptableValueRange<float>(0f, 100000f)
                )
            );

            SidewaysFrictionStiffness = cfg.Bind(
                Section,
                "SidewaysFrictionStiffness",
                4.0f,
                new ConfigDescription(
                    "Sideways friction stiffness. Higher = less drift (base is 2.5).",
                    new AcceptableValueRange<float>(0.1f, 10f)
                )
            );

            ForwardFrictionStiffness = cfg.Bind(
                Section,
                "ForwardFrictionStiffness",
                2.0f,
                new ConfigDescription(
                    "Forward friction stiffness. Higher = more traction, less wheelspin. " +
                    "Values below ~1.5 cause constant wheelspin; above ~3 the wheels grip hard.",
                    new AcceptableValueRange<float>(0.1f, 10f)
                )
            );

            SuspensionDistance = cfg.Bind(
                Section,
                "SuspensionDistance",
                0.15f,
                new ConfigDescription(
                    "WheelCollider suspension travel in metres. " +
                    "Base cart is ~0.10. Higher = wheels stay grounded over bumps.",
                    new AcceptableValueRange<float>(0.05f, 1.5f)
                )
            );

            SuspensionSpring = cfg.Bind(
                Section,
                "SuspensionSpring",
                50000f,
                new ConfigDescription(
                    "Suspension spring force. Higher = stiffer ride, less body roll. " +
                    "Should scale with Mass — roughly 25-40x mass for a sporty feel.",
                    new AcceptableValueRange<float>(1000f, 200000f)
                )
            );

            SuspensionDamper = cfg.Bind(
                Section,
                "SuspensionDamper",
                4500f,
                new ConfigDescription(
                    "Suspension damper force. Higher = less bouncing after bumps. " +
                    "Roughly 10-15% of spring for critical damping.",
                    new AcceptableValueRange<float>(100f, 50000f)
                )
            );

            Mass = cfg.Bind(
                Section,
                "Mass",
                2500f,
                new ConfigDescription(
                    "Rigidbody mass of the Lamborghini. Lower = snappier acceleration. " +
                    "Base golf cart is 3000.",
                    new AcceptableValueRange<float>(200f, 10000f)
                )
            );

            CenterOfMassY = cfg.Bind(
                Section,
                "CenterOfMassY",
                -0.3f,
                new ConfigDescription(
                    "Local Y offset of the center of mass. Lower = more planted, less tippy. Very low values (< -1) can cause asymmetric suspension loading.",
                    new AcceptableValueRange<float>(-5f, 2f)
                )
            );

            CenterOfMassZ = cfg.Bind(
                Section,
                "CenterOfMassZ",
                0f,
                new ConfigDescription(
                    "Local Z offset of the center of mass. Positive = forward, negative = backward.",
                    new AcceptableValueRange<float>(-2f, 2f)
                )
            );

            AirborneBrakeTorque = cfg.Bind(
                Section,
                "AirborneBrakeTorque",
                200f,
                new ConfigDescription(
                    "Brake torque applied to airborne wheels to bleed off spin. Prevents wheels from re-contacting the ground at extreme RPMs and instantly losing traction.",
                    new AcceptableValueRange<float>(0f, 2000f)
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

            PaintMetallic = cfg.Bind(
                Section,
                "PaintMetallic",
                0.6f,
                new ConfigDescription(
                    "Metallic property of the car body paint. 0 = matte, 1 = fully metallic.",
                    new AcceptableValueRange<float>(0f, 1f)
                )
            );

            TurboFuel = cfg.Bind(
                Section,
                "TurboFuel",
                5f,
                new ConfigDescription(
                    "Seconds of turbo boost fuel available per Lamborghini. Hold Shift while driving to use.",
                    new AcceptableValueRange<float>(0f, 60f)
                )
            );

            TurboBoostForce = cfg.Bind(
                Section,
                "TurboBoostForce",
                15000f,
                new ConfigDescription(
                    "Force applied in the car's forward direction while turbo is active.",
                    new AcceptableValueRange<float>(0f, 100000f)
                )
            );

            TurboMaxSpeed = cfg.Bind(
                Section,
                "TurboMaxSpeed",
                80f,
                new ConfigDescription(
                    "Maximum speed the turbo can push the car to. Beyond this speed turbo force tapers off.",
                    new AcceptableValueRange<float>(10f, 999f)
                )
            );

        }

        public static UnityEngine.Vector3 GetSeatOffset(int seatIndex)
        {
            return seatIndex switch
            {
                0 => new UnityEngine.Vector3(0f, -0.4f, 0.4f),
                1 => new UnityEngine.Vector3(0.7f, -0.4f, 0f),
                4 => new UnityEngine.Vector3(0.45f, -0.7f, 0f),
                _ => UnityEngine.Vector3.zero,
            };
        }
    }
}
