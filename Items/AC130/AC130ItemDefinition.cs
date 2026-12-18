using IssaPlugin.Overlays;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class AC130ItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.AC130ItemType;
        public override string DisplayName => "AC130 Gunship";
        public override string[] ConsoleAliases => new[] { "ac130" };
        public override Sprite Icon => AssetLoader.AC130Icon;
        public override GameObject HeldModelPrefab => AssetLoader.Ac130TabletPrefab;
        public override int MaxUses => (int)ModConfig.AC130.Uses.Value;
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
        public override Key GiveKey => ModConfig.AC130.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            // TryUseItem rejects anyone but the local player, but this prefix runs
            // before that check. The prompt is local UI, so a remote inventory must not open it.
            if (!inventory.isLocalPlayer)
                return;

            var bridge = inventory.GetComponent<AC130NetworkBridge>();
            if (bridge != null)
                AC130DeployPrompt.Show();
            else
                IssaPluginPlugin.Log.LogError("[AC130] No AC130NetworkBridge on player.");
        }
    }
}
