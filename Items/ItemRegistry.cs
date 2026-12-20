using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IssaPlugin.Items;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace IssaPlugin.Items
{
    public static class ItemRegistry
    {
        public static readonly ItemType BaseballBatItemType = (ItemType)100;
        public static readonly ItemType StealthBomberItemType = (ItemType)101;
        public static readonly ItemType PredatorMissileItemType = (ItemType)102;
        public static readonly ItemType AC130ItemType = (ItemType)103;

        public static readonly ItemType FreezeItemType = (ItemType)104;
        public static readonly ItemType LowGravityItemType = (ItemType)105;
        public static readonly ItemType SniperRifleItemType = (ItemType)106;
        public static readonly ItemType DonutItemType = (ItemType)107;
        public static readonly ItemType JavelinItemType = (ItemType)108;
        public static readonly ItemType StickyGrenadeItemType = (ItemType)109;
        public static readonly ItemType BearItemType = (ItemType)110;
        public static readonly ItemType NukeItemType = (ItemType)111;
        public static readonly ItemType BlackHoleGrenadeItemType = (ItemType)112;
        public static readonly ItemType PlaceableWallItemType = (ItemType)113;
        public static readonly ItemType AK47ItemType = (ItemType)114;
        public static readonly ItemType HarrierItemType = (ItemType)115;
        public static readonly ItemType PositionSwapItemType = (ItemType)116;
        public static readonly ItemType PoisonJarItemType = (ItemType)117;
        public static readonly ItemType DroneSwarmItemType = (ItemType)118;
        public static readonly ItemType RedBullItemType = (ItemType)119;
        public static readonly ItemType SuperDonutItemType = (ItemType)120;
        public static readonly ItemType GravityGunItemType = (ItemType)121;
        public static readonly ItemType RocketTetherItemType = (ItemType)122;
        public static readonly ItemType JetpackItemType = (ItemType)123;
        public static readonly ItemType TeleporterItemType = (ItemType)124;
        public static readonly ItemType SpinachItemType = (ItemType)125;
        public static readonly ItemType FlamethrowerItemType = (ItemType)126;
        public static readonly ItemType RocketTetherGrenadeItemType = (ItemType)127;
        public static readonly ItemType WindStormItemType = (ItemType)128;
        public static readonly ItemType HunterDroneItemType = (ItemType)129;
        public static readonly ItemType UfoAbductionItemType = (ItemType)130;
        public static readonly ItemType MoonItemType = (ItemType)131;
        public static readonly ItemType ShapeShifterItemType = (ItemType)132;
        public static readonly ItemType SuperShapeShifterItemType = (ItemType)133;
        public static readonly ItemType ExplosiveGolfBallsItemType = (ItemType)134;
        public static readonly ItemType GolfCartLauncherItemType = (ItemType)135;
        public static readonly ItemType SuperJumboBurgerItemType = (ItemType)136;
        public static readonly ItemType CannonItemType = (ItemType)137;
        public static readonly ItemType GloveItemType = (ItemType)138;
        public static readonly ItemType EvilGloveItemType = (ItemType)139;
        public static readonly ItemType AA12ItemType = (ItemType)140;
        public static readonly ItemType Remington870ItemType = (ItemType)141;
        public static readonly ItemType NightItemType = (ItemType)142;
        public static readonly ItemType GrapplingHookItemType = (ItemType)143;
        public static readonly ItemType MinigunItemType = (ItemType)144;
        public static readonly ItemType OrbBomberItemType = (ItemType)145;
        public static readonly ItemType LamborghiniItemType = (ItemType)146;
        public static readonly ItemType MeteorShowerItemType = (ItemType)147;

        // Static initialization order note: AllItems is a static field initializer that only
        // instantiates the definition objects; it does not call any abstract members. Properties like
        // MaxUses, SpawnWeight, and GiveKey are evaluated lazily at call time, after Configuration
        // is fully initialized. So, there is no static initialization ordering risk.
        public static IReadOnlyList<CustomItemDefinition> AllItems { get; } =
            new List<CustomItemDefinition>
            {
                new BatItemDefinition(),
                new StealthBomberItemDefinition(),
                new PredatorMissileItemDefinition(),
                new AC130ItemDefinition(),
                new FreezeItemDefinition(),
                new LowGravityItemDefinition(),
                new SniperRifleItemDefinition(),
                new DonutItemDefinition(),
                new JavelinItemDefinition(),
                new StickyGrenadeItemDefinition(),
                new BearItemDefinition(),
                new NukeItemDefinition(),
                new BlackHoleGrenadeItemDefinition(),
                new PlaceableWallItemDefinition(),
                new AK47ItemDefinition(),
                new HarrierItemDefinition(),
                new PositionSwapItemDefinition(),
                new PoisonJarItemDefinition(),
                new DroneSwarmItemDefinition(),
                new RedBullItemDefinition(),
                new SuperDonutItemDefinition(),
                new GravityGunItemDefinition(),
                new RocketTetherItemDefinition(),
                new JetpackItemDefinition(),
                new TeleporterItemDefinition(),
                new SpinachItemDefinition(),
                new FlamethrowerItemDefinition(),
                new RocketTetherGrenadeItemDefinition(),
                new WindStormItemDefinition(),
                new HunterDroneItemDefinition(),
                new UfoAbductionItemDefinition(),
                new MoonItemDefinition(),
                new ShapeShifterItemDefinition(),
                new SuperShapeShifterItemDefinition(),
                new ExplosiveGolfBallsItemDefinition(),
                new GolfCartLauncherItemDefinition(),
                new SuperJumboBurgerItemDefinition(),
                new CannonItemDefinition(),
                new GloveItemDefinition(),
                new EvilGloveItemDefinition(),
                new AA12ItemDefinition(),
                new Remington870ItemDefinition(),
                new NightItemDefinition(),
                new GrapplingHookItemDefinition(),
                new MinigunItemDefinition(),
                new OrbBomberItemDefinition(),
                new LamborghiniItemDefinition(),
                new MeteorShowerItemDefinition(),
            };

        private static IReadOnlyDictionary<int, CustomItemDefinition> _customItemDefinitionMap;
        public static IReadOnlyDictionary<int, CustomItemDefinition> CustomItemDefinitionMap
        {
            get
            {
                if (_customItemDefinitionMap == null)
                {
                    _customItemDefinitionMap = ItemRegistry.AllItems.ToDictionary(
                        item => (int)item.ItemType,
                        item => item
                    );
                }
                return _customItemDefinitionMap;
            }
        }

        private static List<CustomItemDefinition> _hotkeyItems;
        private static List<(KeyControl control, CustomItemDefinition def)> _hotkeyControls;
        private static Keyboard _hotkeyControlsKeyboard;

        /// <summary>
        /// The subset of <see cref="AllItems"/> that currently has a give-hotkey bound.
        ///
        /// Plugin.Update polls these every frame, so filtering out the (usually many)
        /// items bound to Key.None once is worth more than it looks: each skipped item
        /// is an InputSystem device lookup avoided on every frame.
        ///
        /// GiveKey reads from config on every access, so a user rebinding a key — or
        /// binding one to an item that previously had none — must invalidate this.
        /// InvalidateHotkeyItems() is called from the Config.SettingChanged hook in
        /// Plugin.Awake.
        /// </summary>
        public static IReadOnlyList<CustomItemDefinition> HotkeyItems
        {
            get
            {
                if (_hotkeyItems == null)
                {
                    _hotkeyItems = new List<CustomItemDefinition>(AllItems.Count);
                    foreach (var def in AllItems)
                        if (def.GiveKey != Key.None)
                            _hotkeyItems.Add(def);
                }
                return _hotkeyItems;
            }
        }

        /// <summary>
        /// Hotkey items paired with their resolved <see cref="KeyControl"/>.
        ///
        /// keyboard[Key.X] resolves the control by enum on every call. Resolving once
        /// and holding the control reference removes that lookup from the per-frame
        /// path while still reading live input state, so — unlike a whole-keyboard
        /// gate — no keypress can ever be missed.
        ///
        /// Rebuilt when the bound keys change (via <see cref="InvalidateHotkeyItems"/>)
        /// or when the active keyboard device changes, e.g. on reconnect.
        /// </summary>
        public static List<(KeyControl control, CustomItemDefinition def)> GetHotkeyControls(
            Keyboard keyboard
        )
        {
            if (_hotkeyControls == null || !ReferenceEquals(_hotkeyControlsKeyboard, keyboard))
            {
                _hotkeyControlsKeyboard = keyboard;
                _hotkeyControls = new List<(KeyControl, CustomItemDefinition)>(HotkeyItems.Count);

                foreach (var def in HotkeyItems)
                {
                    var control = keyboard[def.GiveKey];
                    if (control != null)
                        _hotkeyControls.Add((control, def));
                }
            }

            return _hotkeyControls;
        }

        /// <summary>
        /// Drops the cached <see cref="HotkeyItems"/> list and resolved controls so both
        /// are rebuilt on next access. Call whenever a GiveKey config value may have
        /// changed.
        /// </summary>
        public static void InvalidateHotkeyItems()
        {
            _hotkeyItems = null;
            _hotkeyControls = null;
            _hotkeyControlsKeyboard = null;
        }

        public static CustomItemDefinition GetDefinition(ItemType type) =>
            CustomItemDefinitionMap.TryGetValue((int)type, out var d) ? d : null;

        // ItemRegistry.AllItems.FirstOrDefault(d => d.ItemType == type);

        private static readonly FieldInfo SlotsField = AccessTools.Field(
            typeof(PlayerInventory),
            "slots"
        );

        private static readonly FieldInfo AllItemField = AccessTools.Field(
            typeof(ItemCollection),
            "items"
        );

        private static readonly FieldInfo AllItemDataField = AccessTools.Field(
            typeof(ItemCollection),
            "allItemData"
        );

        private static readonly PropertyInfo IconProperty = AccessTools.Property(
            typeof(ItemData),
            "Icon"
        );

        private static readonly PropertyInfo AnimatorOverrideControllerProperty =
            AccessTools.Property(typeof(ItemData), "AnimatorOverrideController");

        private static readonly Dictionary<ItemType, ItemData> CustomItemDataCache =
            new Dictionary<ItemType, ItemData>();

        public static bool IsCustomItem(ItemType type) =>
            CustomItemDefinitionMap.ContainsKey((int)type);

        //AllItems.Any(d => d.ItemType == type);

        public static int GetMaxUses(ItemType type) => GetDefinition(type)?.MaxUses ?? 1;

        internal static ItemData GetOrCreateItemData(CustomItemDefinition def)
        {
            ItemType type = def.ItemType;
            if (CustomItemDataCache.TryGetValue(type, out var cached))
            {
                AccessTools
                    .Property(typeof(ItemData), "MaxUses")
                    .SetValue(cached, GetMaxUses(type));
                return cached;
            }

            var data = new ItemData();
            var t = typeof(ItemData);
            AccessTools.Property(t, "Type").SetValue(data, type);
            AccessTools.Property(t, "MaxUses").SetValue(data, GetMaxUses(type));
            AccessTools.Property(t, "Icon").SetValue(data, def.Icon);
            AccessTools.Property(t, "Prefab").SetValue(data, def.HeldModelPrefab);
            AccessTools.Property(t, "AnimatorOverrideController").SetValue(data, null);
            AccessTools.Property(t, "IsExplosive").SetValue(data, def.IsExplosive);
            AccessTools.Property(t, "CanHitProjectiles").SetValue(data, def.CanHitProjectiles);
            AccessTools.Property(t, "CanBreakBreakableIce").SetValue(data, def.CanBreakBreakableIce);
            AccessTools.Property(t, "NonAimUse").SetValue(data, ItemNonAimingUse.None);
            AccessTools.Property(t, "AirhornReaction").SetValue(data, ItemAirhornReaction.None);
            AccessTools.Property(t, "CanUsageAffectBalls").SetValue(data, def.CanUsageAffectBalls);
            AccessTools.Property(t, "HitTransfersToGolfCartPassengers").SetValue(data, def.HitTransfersToGolfCartPassengers);
            AccessTools.Property(t, "FlourishFrames").SetValue(data, 0f);
            // AccessTools.Property(t, "ConsumptionEffectStartTime").SetValue(data, 0f);
            // AccessTools.Property(t, "PostConsumptionEffectStartTime").SetValue(data, 0f);
            AccessTools.Property(t, "DroppedLocalRotationEuler").SetValue(data, Vector3.zero);
            data.Initialize();

            CustomItemDataCache[type] = data;
            return data;
        }

        internal static void InjectCustomItems(ItemCollection collection)
        {
            var dict = (Dictionary<ItemType, ItemData>)AllItemDataField.GetValue(collection);
            if (dict == null)
            {
                IssaPluginPlugin.Log.LogError(
                    $"[ItemRegistry] Could not inject custom items: could not find 'allItemData' field."
                );
                return;
            }

            var oldArray = (ItemData[])AllItemField.GetValue(collection);
            if (oldArray == null)
            {
                IssaPluginPlugin.Log.LogError(
                    $"[ItemRegistry] Could not inject custom items: could not find 'items' field."
                );
                return;
            }

            int oldSize = oldArray.Length;
            int newSize = oldSize + AllItems.Count;
            Type elementType = oldArray.GetType().GetElementType();
            ItemData[] newArray = (ItemData[])Array.CreateInstance(elementType, newSize);
            Array.Copy(oldArray, newArray, oldArray.Length);

            // Resolve both fallback sprites before the loop.
            Sprite rocketFallbackIcon = dict.TryGetValue(ItemType.RocketLauncher, out var rd)
                ? rd.Icon
                : null;
            Sprite pistolFallbackIcon = dict.TryGetValue(ItemType.DuelingPistol, out var pd)
                ? pd.Icon
                : null;

            for (int i = 0; i < AllItems.Count; i++)
            {
                CustomItemDefinition def = AllItems[i];
                var data = GetOrCreateItemData(def);
                Sprite fallbackIcon = def.UseRocketIconFallback
                    ? rocketFallbackIcon
                    : pistolFallbackIcon;
                IconProperty.SetValue(data, def.Icon ?? fallbackIcon);

                // Borrow the animator override controller from the base item this one is
                // animated as. GetOrCreateItemData sets it to null, which leaves the player
                // in the default (empty-handed) stance while idle — the held pose only
                // looked right while aiming, because that path is driven separately.
                //
                // Only applied when the definition asks to inherit it, so items whose
                // AnimatorItemType is merely a rough stand-in keep the previous behaviour.
                if (
                    def.InheritAnimatorOverrideController
                    && dict.TryGetValue(def.AnimatorItemType, out var animatorSource)
                )
                {
                    AnimatorOverrideControllerProperty.SetValue(
                        data,
                        animatorSource.AnimatorOverrideController
                    );
                }

                dict[def.ItemType] = data;
                newArray.SetValue(data, oldSize + i);
            }

            AllItemField.SetValue(collection, newArray);
            IssaPluginPlugin.Log.LogInfo($"[ItemRegistry] Injected {AllItems.Count} custom items.");
        }

        /// Adds entries to the Unity Localization "Data" StringTable at runtime
        /// so that custom item names resolve correctly everywhere.
        /// Must be called after the game is fully initialized (not during ScriptableObject.OnEnable).
        /// Returns true if names were registered successfully, false if the localization
        /// table wasn't ready yet (caller should retry next frame).
        public static bool RegisterCustomItemNames()
        {
            try
            {
                Assembly locAsm = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm.GetName().Name == "Unity.Localization")
                    {
                        locAsm = asm;
                        break;
                    }
                }
                if (locAsm == null)
                {
                    IssaPluginPlugin.Log.LogWarning(
                        "[ItemRegistry] Unity.Localization assembly not found."
                    );
                    return false;
                }

                var locSettingsType = locAsm.GetType(
                    "UnityEngine.Localization.Settings.LocalizationSettings"
                );
                var stringDbProp = locSettingsType.GetProperty(
                    "StringDatabase",
                    BindingFlags.Public | BindingFlags.Static
                );
                var stringDb = stringDbProp.GetValue(null);
                if (stringDb == null)
                    return false;

                var tableRefType = locAsm.GetType("UnityEngine.Localization.Tables.TableReference");
                var implicitOp = tableRefType.GetMethod(
                    "op_Implicit",
                    BindingFlags.Public | BindingFlags.Static,
                    null,
                    new[] { typeof(string) },
                    null
                );
                var tableRef = implicitOp.Invoke(null, new object[] { "Data" });

                MethodInfo getTableMethod = null;
                foreach (
                    var m in stringDb
                        .GetType()
                        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                )
                {
                    if (m.Name != "GetTable")
                        continue;
                    var pars = m.GetParameters();
                    if (pars.Length == 2 && pars[0].ParameterType == tableRefType)
                    {
                        getTableMethod = m;
                        break;
                    }
                }
                if (getTableMethod == null)
                    return false;

                var table = getTableMethod.Invoke(stringDb, new[] { tableRef, null });
                if (table == null)
                {
                    IssaPluginPlugin.Log.LogWarning(
                        "[ItemRegistry] Data string table not loaded yet — will retry."
                    );
                    return false;
                }

                var addEntryMethod = table
                    .GetType()
                    .GetMethod("AddEntry", new[] { typeof(string), typeof(string) });
                if (addEntryMethod == null)
                    return false;

                // Why this works: each XxxItem.XxxItemType is defined as (ItemType)NNN (e.g.
                // BatItemDefinition.ItemType = (ItemType)100), so (int)def.ItemType produces the same integer that was
                // previously hardcoded. This is an invariant of how custom item IDs are assigned.
                foreach (var def in AllItems)
                    addEntryMethod.Invoke(
                        table,
                        new object[] { "ITEM_" + (int)def.ItemType, def.DisplayName }
                    );

                IssaPluginPlugin.Log.LogInfo(
                    "[ItemRegistry] Custom item names registered in string table."
                );
                return true;
            }
            catch (Exception e)
            {
                IssaPluginPlugin.Log.LogWarning(
                    $"[ItemRegistry] Failed to register item names: {e.Message}"
                );
                return false;
            }
        }

        /// <summary>
        /// Returns the <see cref="ItemType"/> stored at <paramref name="slotIndex"/> in the
        /// inventory's slots SyncList.  Safe to call on the server for any player (host or
        /// remote client) because the SyncList is authoritative on the server.
        /// Returns <see cref="ItemType.None"/> for out-of-range or null inputs.
        /// </summary>
        public static ItemType GetItemTypeAtSlot(PlayerInventory inventory, int slotIndex)
        {
            if (inventory == null || slotIndex < 0)
                return ItemType.None;
            var slots = SlotsField.GetValue(inventory) as IList<InventorySlot>;
            if (slots == null || slotIndex >= slots.Count)
                return ItemType.None;
            return slots[slotIndex].itemType;
        }

        /// <summary>
        /// Remaining uses in <paramref name="slotIndex"/>, read from the authoritative
        /// `slots` SyncList. Returns 0 when the slot is missing or out of range.
        ///
        /// Safe to call on the server for any player, unlike GetUsesForSlot, which goes
        /// through the local-player slot overrides.
        /// </summary>
        public static int GetRemainingUsesAtSlot(PlayerInventory inventory, int slotIndex)
        {
            if (inventory == null || slotIndex < 0)
                return 0;
            var slots = SlotsField.GetValue(inventory) as IList<InventorySlot>;
            if (slots == null || slotIndex >= slots.Count)
                return 0;
            return slots[slotIndex].remainingUses;
        }

        private static readonly MethodInfo GetEffectiveSlotMethod = AccessTools.Method(
            typeof(PlayerInventory),
            "GetEffectiveSlot"
        );
        private static readonly FieldInfo LocalSlotOverridesField = AccessTools.Field(
            typeof(PlayerInventory),
            "localPlayerSlotOverrides"
        );
        private static readonly object[] EffectiveSlotArgs = { 0 };

        /// <summary>
        /// Remaining uses the local player is actually spending.
        ///
        /// A remote client writes each decrement into a slot override. The synced
        /// list only changes when the server accepts the decrement command, and that
        /// command is rejected once shots arrive closer together than a tenth of a
        /// second. A held minigun therefore leaves the synced count almost still
        /// while the override keeps falling. The host writes the synced list directly,
        /// and this reads the same value either way.
        /// </summary>
        public static int GetEffectiveRemainingUses(PlayerInventory inventory, int slotIndex)
        {
            if (inventory == null || slotIndex < 0 || GetEffectiveSlotMethod == null)
                return 0;

            EffectiveSlotArgs[0] = slotIndex;
            var slot = (InventorySlot)GetEffectiveSlotMethod.Invoke(inventory, EffectiveSlotArgs);
            if (slot.itemType == ItemType.None)
                return 0;
            return slot.remainingUses;
        }

        /// <summary>
        /// Writes rounds a remote client has already fired back onto the local slot
        /// override. The server accepts one decrement per burst. Syncing that copy
        /// deletes the override and puts the rest of the burst back in the gun.
        /// The host writes the synced slot directly and must not take this path.
        /// </summary>
        public static void RestoreLocalUses(
            PlayerInventory inventory,
            int slotIndex,
            ItemType itemType,
            int expectedRemaining
        )
        {
            if (inventory == null || inventory.isServer || slotIndex < 0 || expectedRemaining < 0)
                return;
            if (inventory.GetEffectivelyEquippedItem(true) != itemType)
                return;
            if (inventory.EquippedItemIndex != slotIndex)
                return;
            if (GetEffectiveSlotMethod == null)
                return;
            if (
                LocalSlotOverridesField?.GetValue(inventory)
                is not Dictionary<int, InventorySlot> overrides
            )
                return;

            EffectiveSlotArgs[0] = slotIndex;
            var slot = (InventorySlot)GetEffectiveSlotMethod.Invoke(inventory, EffectiveSlotArgs);
            if (slot.itemType != itemType || slot.remainingUses <= expectedRemaining)
                return;

            // Keep the validation seed. A fresh slot would mint a new one, and the
            // game's own decrement only changes the remaining count.
            slot.remainingUses = expectedRemaining;
            overrides[slotIndex] = slot;
            Hotkeys.UpdatePlayerInventoryIcon(slotIndex);
        }

        /// <summary>
        /// Finds the first slot index that contains <paramref name="itemType"/>.
        /// Returns -1 if not found. Safe to call on the server for any player because
        /// the SyncList is authoritative on the server.
        /// </summary>
        public static int FindSlotIndex(PlayerInventory inventory, ItemType itemType)
        {
            if (inventory == null)
                return -1;
            var slots = SlotsField.GetValue(inventory) as IList<InventorySlot>;
            if (slots == null)
                return -1;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].itemType == itemType)
                    return i;
            return -1;
        }

        public static bool DirectAddCustomItem(
            PlayerInventory inventory,
            ItemType itemType,
            int uses
        )
        {
            if (!NetworkServer.active)
                return false;

            int emptyIndex;
            if (!inventory.HasSpaceForItem(out emptyIndex))
            {
                IssaPluginPlugin.Log.LogWarning("[ItemRegistry] No empty slot available.");
                return false;
            }

            var slots = (IList<InventorySlot>)SlotsField.GetValue(inventory);
            slots[emptyIndex] = new InventorySlot(itemType, uses > 0 ? uses : 1);

            IssaPluginPlugin.Log.LogInfo(
                $"[ItemRegistry] Added custom item {(int)itemType} to slot {emptyIndex} ({uses} uses)."
            );
            return true;
        }

        /// <summary>
        /// Server handler for <see cref="GiveItemRequestMessage"/>.
        /// Registered by NetworkManagerPatches on the server.
        /// Validates the hotkey-giving configuration flag, resolves use count, and
        /// adds the requested item to the requesting player's inventory.
        /// </summary>
        internal static void ServerHandleGiveItemRequest(
            NetworkConnectionToClient conn,
            GiveItemRequestMessage msg
        )
        {
            if (!ModConfig.Global.AllowHotkeyItemGiving.Value)
            {
                IssaPluginPlugin.Log.LogInfo(
                    "[GiveItem] Rejected hotkey request: AllowHotkeyItemGiving is disabled."
                );
                return;
            }

            var inventory = conn.identity?.GetComponent<PlayerInventory>();
            if (inventory == null)
                return;

            var def = GetDefinition(msg.ItemType);
            int uses = msg.Uses > 0 ? msg.Uses : (def?.MaxUses ?? 1);
            bool added = DirectAddCustomItem(inventory, msg.ItemType, uses);
            if (!added)
                IssaPluginPlugin.Log.LogWarning("[GiveItem] Failed to add item (inventory full?).");
        }
    }
}
