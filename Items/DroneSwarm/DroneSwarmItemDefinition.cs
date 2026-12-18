using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class DroneSwarmItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.DroneSwarmItemType;
        public override string DisplayName => "Drone Swarm";
        public override string[] ConsoleAliases => new[] { "drone", "droneswarm", "drones" };
        public override Sprite Icon => AssetLoader.DroneSwarmIcon;
        public override GameObject HeldModelPrefab => AssetLoader.DroneControllerPrefab;
        public override int MaxUses => (int)ModConfig.DroneSwarm.Uses.Value;

        public override float DefaultPoolWeight => 1f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) => poolIndex switch
        {
            GlobalConfig.PoolLead      => 0f,
            GlobalConfig.PoolAhead     => 0f,
            GlobalConfig.PoolBehind50  => 0.5f,
            GlobalConfig.PoolBehind200 => 2f,
            _                          => DefaultPoolWeight,
        };

        public override Key GiveKey => ModConfig.DroneSwarm.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            inventory.connectionToServer?.Send(new DroneSwarmSummonMessage());
        }
    }
}
