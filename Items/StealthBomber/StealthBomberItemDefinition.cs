using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    class StealthBomberItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.StealthBomberItemType;
        public override string DisplayName => "Stealth Bomber";
        public override string[] ConsoleAliases => new[] { "stealthbomber", "bomber" };
        public override Sprite Icon => AssetLoader.BomberIcon;
        public override GameObject HeldModelPrefab => AssetLoader.BomberTabletPrefab;
        public override int MaxUses => (int)ModConfig.StealthBomber.Uses.Value;
        public override float DefaultPoolWeight => 10f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) =>
            poolIndex switch
            {
                GlobalConfig.PoolLead => 5f,
                GlobalConfig.PoolAhead => 5f,
                _ => DefaultPoolWeight,
            };

        public override Key GiveKey => ModConfig.StealthBomber.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        // OnUse uses StartCoroutine — PlayerInventory is a MonoBehaviour, so this is valid.
        public override void OnUse(PlayerInventory inventory) =>
            inventory.StartCoroutine(StealthBomberItem.BomberRunRoutine(inventory));
    }
}
