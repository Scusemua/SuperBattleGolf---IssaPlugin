using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    public class JavelinItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.JavelinItemType;
        public override string DisplayName => "Javelin";
        public override string[] ConsoleAliases => new[] { "javelin" };
        public override Sprite Icon => AssetLoader.JavelinIcon;
        public override GameObject HeldModelPrefab => AssetLoader.JavelinHandheldPrefab;
        public override int MaxUses => (int)ModConfig.Javelin.Uses.Value;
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
        public override Key GiveKey => ModConfig.Javelin.GiveKey.Value;
        public override ItemType AnimatorItemType => ItemType.RocketLauncher;
        public override ItemType AnimatorChangedItemType => ItemType.RocketLauncher;

        // Hold and aim the Javelin in the rocket launcher's stance — it is a
        // shoulder-fired launcher, same as the item it borrows its animations from.
        public override bool InheritAnimatorOverrideController => true;

        public override void OnUse(PlayerInventory inventory)
        {
            var bridge = inventory.GetComponent<JavelinNetworkBridge>();
            if (bridge != null)
            {
                bridge.ClientUpdateLockOn();
                if (bridge.HasLock && !bridge.IsWaitingForDetonation)
                    bridge.ClientFire(bridge.ClientLockedTarget);
                else if (bridge.IsWaitingForDetonation)
                    IssaPluginPlugin.Log.LogInfo("[Javelin] Already in-flight, please wait.");
                else
                    IssaPluginPlugin.Log.LogInfo("[Javelin] No lock — aim at the ground first.");
            }
            else
                IssaPluginPlugin.Log.LogError("[Javelin] No JavelinNetworkBridge on player.");
        }

        // OnEquip is called every frame while equipped — guard with null check to avoid
        // adding multiple components.
        public override void OnEquip(PlayerInventory inventory)
        {
            if (inventory.GetComponent<JavelinLockOnIndicator>() == null)
                inventory.gameObject.AddComponent<JavelinLockOnIndicator>();
        }
    }
}
