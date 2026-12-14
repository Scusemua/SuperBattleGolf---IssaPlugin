using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Items
{
    class LamborghiniItemDefinition : CustomItemDefinition
    {
        public override ItemType ItemType => ItemRegistry.LamborghiniItemType;
        public override string DisplayName => "Lamborghini";
        public override string[] ConsoleAliases => ["lambo", "lamborghini", "sportscar"];

        public override Sprite Icon => AssetLoader.LamborghiniIcon;
        public override GameObject HeldModelPrefab => AssetLoader.LamborghiniHeldPrefab;

        public override int MaxUses => 1;
        public override float HeldModelScale => 0.05f;
        public override float DroppedModelScale => 0.05f;
        public override float DefaultPoolWeight => 3f;

        public override Key GiveKey => ModConfig.Lamborghini.GiveKey.Value;

        public override ItemType AnimatorItemType => ItemType.OrbitalLaser;
        public override ItemType AnimatorChangedItemType => ItemType.OrbitalLaser;
        public override bool InheritAnimatorOverrideController => true;
        public override EquipmentType EquipmentType => EquipmentType.OrbitalLaser;

        public override void OnUse(PlayerInventory inventory)
        {
            int slot = inventory.EquippedItemIndex;

            ItemHelper.SetCurrentItemUse(inventory, ItemUseType.Regular);
            ItemHelper.DecrementAndRemove(inventory, slot);
            ItemHelper.SetCurrentItemUse(inventory, ItemUseType.None);

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] OnUse: consumed from slot {slot}, "
                    + $"IsUsingItemAtAll={inventory.IsUsingItemAtAll}, "
                    + $"sending spawn request"
            );

            NetworkClient.Send(new LamborghiniSpawnRequestMessage
            {
                EquippedSlotIndex = slot
            });
        }
    }
}
