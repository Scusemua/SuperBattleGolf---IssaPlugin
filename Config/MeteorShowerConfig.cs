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
        public ConfigEntry<float> MeteorScale { get; private set; }
        public ConfigEntry<float> TargetSpread { get; private set; }
        public ConfigEntry<float> ExplosionScale { get; private set; }
        public ConfigEntry<float> ExplosionVfxScale { get; private set; }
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
            MeteorScale = cfg.Bind(
                Section,
                "MeteorScale",
                1.5f,
                "Uniform scale multiplier for the meteor visual model."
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
                1.5f,
                "Explosion scale multiplier for each meteor impact. Affects blast radius, knockback force, and VFX size."
            );
            ExplosionVfxScale = cfg.Bind(
                Section,
                "ExplosionVfxScale",
                1.5f,
                "Uniform scale applied to the explosion VFX on each client."
            );
            ExcludeThrower = cfg.Bind(
                Section,
                "ExcludeThrower",
                true,
                "If true, meteors will not target the player who activated the item."
            );
        }
    }
}
