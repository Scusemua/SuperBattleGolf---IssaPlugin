using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class MeteorShowerItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.MeteorShowerItemType;
        public override string DisplayName => "Meteor Shower";
        public override string[] ConsoleAliases => new[] { "meteor", "meteorshower", "meteors" };
        public override Sprite Icon => AssetLoader.MeteorShowerIcon;
        public override GameObject HeldModelPrefab => AssetLoader.MeteorShowerHandheldPrefab;
        public override int MaxUses => (int)ModConfig.MeteorShower.Uses.Value;

        public override float DefaultPoolWeight => 3f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) => poolIndex switch
        {
            GlobalConfig.PoolLead  => 0f,
            GlobalConfig.PoolAhead => 1f,
            _                      => DefaultPoolWeight,
        };

        public override Key GiveKey => ModConfig.MeteorShower.GiveKey.Value;

        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            inventory.connectionToServer?.Send(new MeteorShowerActivateMessage());
        }
    }
}
