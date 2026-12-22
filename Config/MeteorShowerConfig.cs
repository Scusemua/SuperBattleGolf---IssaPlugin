using BepInEx.Configuration;
using UnityEngine.InputSystem;

namespace IssaPlugin
{
    public class MeteorShowerConfig
    {
        private const string Section = "MeteorShower";

        public ConfigEntry<Key> GiveKey { get; private set; }
        public ConfigEntry<float> Uses { get; private set; }
        public ConfigEntry<float> ShowerDuration { get; private set; }
        public ConfigEntry<float> MeteorsPerSecond { get; private set; }
        public ConfigEntry<float> SpawnHeight { get; private set; }
        public ConfigEntry<float> FallSpeed { get; private set; }
        public ConfigEntry<float> Acceleration { get; private set; }
        public ConfigEntry<float> MeteorScale { get; private set; }
        public ConfigEntry<float> MeteorScaleVariance { get; private set; }
        public ConfigEntry<float> TargetSpread { get; private set; }
        public ConfigEntry<float> ExplosionScale { get; private set; }
        public ConfigEntry<float> ExplosionVfxScale { get; private set; }
        public ConfigEntry<float> MaxApproachAngle { get; private set; }
        public ConfigEntry<float> SkyDimStrength { get; private set; }
        public ConfigEntry<bool> ExcludeThrower { get; private set; }

        public MeteorShowerConfig(ConfigFile cfg, GlobalConfig global)
        {
            GiveKey = cfg.Bind(
                Section,
                "GiveKey",
                Key.None,
                "Debug key to add the Meteor Shower to your inventory."
            );
            Uses = cfg.Bind(Section, "Uses", 1f, "Number of uses per Meteor Shower pickup.");
            ShowerDuration = cfg.Bind(
                Section,
                "ShowerDuration",
                8f,
                "Duration (seconds) of the meteor shower. Meteors are spawned evenly over this period."
            );
            MeteorsPerSecond = cfg.Bind(
                Section,
                "MeteorsPerSecond",
                2f,
                "Number of meteors spawned per second during the shower. Total meteors = ShowerDuration * MeteorsPerSecond."
            );
            SpawnHeight = cfg.Bind(
                Section,
                "SpawnHeight",
                200f,
                "Height (units) above the target point at which each meteor spawns."
            );
            FallSpeed = cfg.Bind(
                Section,
                "FallSpeed",
                100f,
                "Speed (units/second) at which meteors travel toward their impact point."
            );
            Acceleration = cfg.Bind(
                Section,
                "Acceleration",
                50f,
                "Acceleration (units/second²) applied to each meteor as it falls. 0 = constant speed."
            );
            MeteorScale = cfg.Bind(
                Section,
                "MeteorScale",
                1.5f,
                "Uniform scale multiplier for the meteor visual model."
            );
            MeteorScaleVariance = cfg.Bind(
                Section,
                "MeteorScaleVariance",
                0.5f,
                "Random variance applied to each meteor's scale. Each meteor picks a scale between (MeteorScale - variance) and (MeteorScale + variance). Explosion radius and VFX scale proportionally. 0 = all meteors identical."
            );
            TargetSpread = cfg.Bind(
                Section,
                "TargetSpread",
                20f,
                "Random offset (units) applied to each meteor's target position around the chosen player. Higher values scatter meteors over a wider area."
            );
            ExplosionScale = cfg.Bind(
                "Explosions",
                "MeteorShowerScale",
                2.5f,
                "Explosion scale multiplier for each meteor impact. Affects blast radius, knockback force, and VFX size."
            );
            ExplosionVfxScale = cfg.Bind(
                Section,
                "ExplosionVfxScale",
                2.5f,
                "Uniform scale applied to the explosion VFX on each client."
            );
            MaxApproachAngle = cfg.Bind(
                Section,
                "MaxApproachAngle",
                30f,
                "Maximum angle (degrees) from vertical that meteors can approach. 0 = straight down, 60 = steep diagonal. Clamped to 0-80."
            );
            SkyDimStrength = cfg.Bind(
                Section,
                "SkyDimStrength",
                1.0f,
                new ConfigDescription(
                    "How much the sky dims during the meteor shower (0 = no dimming, 1 = pretty dark-ish). Affects ambient light, reflection, and sun intensity on all clients.",
                    new AcceptableValueRange<float>(0f, 1f)
                )
            );
            ExcludeThrower = cfg.Bind(
                Section,
                "ExcludeThrower",
                true,
                "If true, meteors will not target the player who activated the item, and their explosions will not damage or knock back the thrower."
            );
        }
    }
}
