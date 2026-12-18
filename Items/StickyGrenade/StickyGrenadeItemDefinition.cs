using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class StickyGrenadeItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.StickyGrenadeItemType;
        public override string DisplayName => "Sticky Grenade";
        public override string[] ConsoleAliases =>
            new[] { "sticky_grenade", "sticky", "stickygrenade" };
        public override Sprite Icon => AssetLoader.StickyGrenadeIcon;
        public override GameObject HeldModelPrefab => AssetLoader.StickyGrenadePrefab;
        public override int MaxUses => (int)ModConfig.StickyGrenade.Uses.Value;
        public override float DefaultPoolWeight => 10f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) => poolIndex switch
        {
            GlobalConfig.PoolLead  => 5f,
            GlobalConfig.PoolAhead => 5f,
            _                      => DefaultPoolWeight,
        };
        public override Key GiveKey => ModConfig.StickyGrenade.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            var bridge = inventory.GetComponent<StickyGrenadeNetworkBridge>();
            if (bridge != null)
                bridge.ClientThrow();
            else
                IssaPluginPlugin.Log.LogError(
                    "[StickyGrenade] No StickyGrenadeNetworkBridge on player."
                );
        }

        // OnEquip is called every frame — guard with null check.
        // LobTrajectoryPreview self-destructs when a different item is equipped.
        public override void OnEquip(PlayerInventory inventory)
        {
            if (inventory.GetComponent<LobTrajectoryPreview>() == null)
                inventory.gameObject.AddComponent<LobTrajectoryPreview>();
        }
    }
}
