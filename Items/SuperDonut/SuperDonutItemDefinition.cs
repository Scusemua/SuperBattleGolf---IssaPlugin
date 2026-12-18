using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class SuperDonutItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.SuperDonutItemType;
        public override string DisplayName => "Super Donut";
        public override string[] ConsoleAliases => new[] { "superdonut", "super_donut" };
        public override Sprite Icon => AssetLoader.SuperDonutIcon ?? AssetLoader.DonutIcon;
        public override GameObject HeldModelPrefab =>
            AssetLoader.SuperDonutHandheldPrefab ?? AssetLoader.DonutHandheldPrefab;
        public override int MaxUses => (int)ModConfig.SuperDonut.Uses.Value;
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
        public override Key GiveKey => ModConfig.SuperDonut.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            var bridge = inventory.GetComponent<SuperDonutNetworkBridge>();
            if (bridge != null)
                NetworkClient.Send(new SuperDonutStartMessage());
            else
                IssaPluginPlugin.Log.LogError("[SuperDonut] No SuperDonutNetworkBridge on player.");
        }
    }
}
