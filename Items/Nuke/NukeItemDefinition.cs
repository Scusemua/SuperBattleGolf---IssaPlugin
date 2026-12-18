using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class NukeItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.NukeItemType;
        public override string DisplayName => "Nuke";
        public override string[] ConsoleAliases => new[] { "nuke" };
        public override Sprite Icon => AssetLoader.NukeIcon;
        public override GameObject HeldModelPrefab => AssetLoader.NuclearDetonatorPrefab;
        public override int MaxUses => (int)ModConfig.Nuke.Uses.Value;
        public override float DefaultPoolWeight => 5f;
        public override bool IsExplosive => true;
        public override bool CanBreakBreakableIce => true;
        public override bool CanUsageAffectBalls => true;
        public override bool HitTransfersToGolfCartPassengers => true;

        public override float GetDefaultPoolWeight(int poolIndex) => poolIndex switch
        {
            GlobalConfig.PoolLead  => 1f,
            GlobalConfig.PoolAhead => 1f,
            _                      => DefaultPoolWeight,
        };
        public override Key GiveKey => ModConfig.Nuke.GiveKey.Value;

        // Orbital Laser hold/use pose — same wiring as AK47 (Equipment+Animator) and
        // Cannon/Golf Cart Launcher (InheritAnimatorOverrideController).
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;
        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            var bridge = inventory.GetComponent<NukeNetworkBridge>();
            if (bridge != null)
                NetworkClient.Send(new NukeFireMessage());
            else
                IssaPluginPlugin.Log.LogError("[Nuke] No NukeNetworkBridge on player.");
        }
    }
}
