using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class DonutItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.DonutItemType;
        public override string DisplayName => "Donut";
        public override string[] ConsoleAliases => new[] { "donut" };
        public override Sprite Icon => AssetLoader.DonutIcon;
        public override GameObject HeldModelPrefab => AssetLoader.DonutHandheldPrefab;
        public override int MaxUses => (int)ModConfig.Donut.Uses.Value;
        public override float DefaultPoolWeight => 3f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) => poolIndex switch
        {
            GlobalConfig.PoolLead      => 0f,
            GlobalConfig.PoolAhead     => 0f,
            GlobalConfig.PoolBehind50  => 1f,
            GlobalConfig.PoolBehind125 => 2f,
            GlobalConfig.PoolMobility  => 2f,
            _                          => DefaultPoolWeight,
        };
        public override Key GiveKey => ModConfig.Donut.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            var bridge = inventory.GetComponent<DonutNetworkBridge>();
            if (bridge != null)
                NetworkClient.Send(new DonutStartMessage());
            else
                IssaPluginPlugin.Log.LogError("[Donut] No DonutNetworkBridge on player.");
        }
    }
}
