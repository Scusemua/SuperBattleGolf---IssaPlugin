using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using IssaPlugin.Items;
using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IssaPlugin.Patches
{
    [HarmonyPatch]
    static class TryUseItemPatch
    {
        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(PlayerInventory), "TryUseItem");

        static bool Prefix(
            PlayerInventory __instance,
            bool isAirhornReaction,
            ref bool shouldEatInput,
            ref bool __result
        )
        {
            var equipped = __instance.GetEffectivelyEquippedItem(true);

            var def = ItemRegistry.GetDefinition(equipped);
            if (def == null)
                return true; // not a custom item — run base game logic

            if (
                !SingletonBehaviour<DrivingRangeManager>.HasInstance
                && CourseManager.MatchState <= MatchState.TeeOff
            )
            {
                __result = false;
                return false; // block custom items during tee-off, matching base game behaviour
            }

            var movement = __instance.PlayerInfo?.Movement;
            if (
                (movement != null && movement.IsKnockedOutOrRecovering)
                || __instance.PlayerInfo?.AsHittable?.FrozenState == FrozenState.Frozen
            )
            {
                __result = false;
                // block custom items while knocked over / recovering or while the player is encased in ice
                return false;
            }

            // if (FreezeItem.IsFrozen)
            // {
            //     __result = false;
            //     return false; // block custom items while the world is frozen
            // }

            // Aimed weapons only fire while aimed in. The base game applies this in
            // TryUseItem via ItemData.NonAimUse, but that check sits after this prefix
            // returns, so it is reproduced here for items that opt in.
            //
            // Reads the aim button rather than IsAimingItem. IsAimingItem is derived by
            // ShouldAim, which returns false whenever an item is in use unless it is the
            // Railgun or ElephantGun — so for an item mid-use (or one whose substituted
            // type is RocketLauncher) it goes false while the player is still visibly
            // aiming, and gating on it would reject every shot.
            bool holdingAim = __instance.PlayerInfo?.Input?.IsHoldingAimSwing ?? false;

            if (def.RequiresAimToUse && !holdingAim && !isAirhornReaction)
            {
                // Matches the base game: swallow the input only while the aim button is
                // held, so an ordinary click still falls through to the golf swing.
                shouldEatInput = false;
                __result = false;
                return false;
            }

            shouldEatInput = def.ShouldEatInputOnUse;
            __result = def.UseResult;
            IssaPluginPlugin.Log.LogDebug(
                $"[TryUseItem] Calling OnUse for item={(int)equipped} ({def.GetType().Name}), isAirhornReaction={isAirhornReaction}, shouldEatInput={shouldEatInput}, UseResult={__result}"
            );
            def.OnUse(__instance);
            return false;
        }
    }

    [HarmonyPatch]
    static class LocalPlayerUpdateEquipmentSwitchers
    {
        private static readonly Dictionary<PlayerInventory, CustomEquipState> _states = new();

        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(PlayerInventory), "LocalPlayerUpdateEquipmentSwitchers");

        static void Postfix(PlayerInventory __instance)
        {
            var equipped = __instance.GetEffectivelyEquippedItem(true);
            var rightSwitcher = __instance.PlayerInfo.RightHandEquipmentSwitcher;

            var def = ItemRegistry.GetDefinition(equipped);
            if (def == null)
            {
                // Not a custom item — restore default equipment display.
                ClearCustomModel(__instance);
                ShowDefaultEquipment(rightSwitcher);
                return;
            }

            // Per-item equip hook (Javelin lock-on indicator, StickyGrenade arc preview).
            // Called every frame — implementations must guard with a null check.
            def.OnEquip(__instance);

            // Set hand pose from definition.
            rightSwitcher.SetEquipment(def.EquipmentType);
            __instance.PlayerInfo.LeftHandEquipmentSwitcher.SetEquipment(EquipmentType.None);

            // SetEquipment fires OnEquipmentTypeChanged → EnsureCustomModel via
            // OnEquipmentTypeChangedPatch. Call it again here as a fallback for items that share
            // the same EquipmentType (SyncVar unchanged → hook doesn't re-fire).
            EnsureCustomModel(rightSwitcher, __instance, equipped);
        }

        private static void HideDefaultEquipment(EquipmentSwitcher switcher)
        {
            if (switcher.CurrentEquipment == null)
                return;

            foreach (
                var r in switcher.CurrentEquipment.gameObject.GetComponentsInChildren<Renderer>()
            )
                r.enabled = false;
        }

        internal static void ClearCustomModel(PlayerInventory inventory)
        {
            if (!_states.TryGetValue(inventory, out var state))
                return;

            if (state.Model != null)
                Object.Destroy(state.Model);

            _states.Remove(inventory);
        }

        /// Spawns or refreshes the custom visual model for <paramref name="equipped"/>.
        /// Safe to call multiple times — the _states guard prevents double-spawning.
        /// Called from both this Postfix (local player) and OnEquipmentTypeChangedPatch
        /// (all players, including remote clients where UpdateEquipmentSwitchers never runs).
        internal static void EnsureCustomModel(
            EquipmentSwitcher rightSwitcher,
            PlayerInventory inventory,
            ItemType equipped
        )
        {
            var prefab = GetPrefabForItem(equipped);
            if (prefab == null)
                return;

            if (
                !_states.TryGetValue(inventory, out var state)
                || state.ItemType != equipped
                || state.Model == null
            )
            {
                ClearCustomModel(inventory);

                var model = Object.Instantiate(prefab);
                model.transform.SetParent(rightSwitcher.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                float scale = ItemRegistry.GetDefinition(equipped)?.HeldModelScale ?? 1f;
                model.transform.localScale = Vector3.one * scale;
                model.SetActive(true);

                SetLayerRecursive(model, rightSwitcher.gameObject.layer);

                // Disable all colliders on the held model — they have no gameplay purpose
                // when held and can push the player through terrain/walls.
                foreach (var col in model.GetComponentsInChildren<Collider>())
                    col.enabled = false;

                _states[inventory] = new CustomEquipState { Model = model, ItemType = equipped };

                IssaPluginPlugin.Log.LogDebug(
                    $"[Equipment] Custom model spawned for item {(int)equipped}."
                );
            }

            HideDefaultEquipment(rightSwitcher);
        }

        private static GameObject GetPrefabForItem(ItemType type) =>
            ItemRegistry.GetDefinition(type)?.HeldModelPrefab;

        internal static void ShowDefaultEquipment(EquipmentSwitcher switcher)
        {
            if (switcher.CurrentEquipment == null)
                return;

            foreach (
                var r in switcher.CurrentEquipment.gameObject.GetComponentsInChildren<Renderer>()
            )
                r.enabled = true;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        public static bool HasCustomModel(PlayerInventory inventory) =>
            _states.TryGetValue(inventory, out var state) && state.Model != null;

        /// <summary>
        /// Active custom held-model root for <paramref name="inventory"/>, if any
        /// (e.g. the Glove mesh parented under the right-hand equipment switcher).
        /// </summary>
        public static bool TryGetCustomHeldModel(
            PlayerInventory inventory,
            out Transform modelTransform
        )
        {
            modelTransform = null;
            if (inventory == null || !_states.TryGetValue(inventory, out var state))
                return false;
            if (state.Model == null)
                return false;
            modelTransform = state.Model.transform;
            return true;
        }

        private struct CustomEquipState
        {
            public GameObject Model;
            public ItemType ItemType;
        }
    }

    /// Handles custom model spawning for ALL players (local and remote).
    ///
    /// UpdateEquipmentSwitchers — and therefore LocalPlayerUpdateEquipmentSwitchers — is only
    /// ever called from local-player methods (SelectItem, DeselectItem, OnStartLocalPlayer,
    /// etc.).  Remote players' equipment is driven exclusively by the NetworkequipmentType
    /// SyncVar hook, so this is the only place that reliably fires for remote clients.
    ///
    /// For the local player this fires synchronously inside the SetEquipment call made by
    /// LocalPlayerUpdateEquipmentSwitchers, so EnsureCustomModel runs first here; the subsequent
    /// EnsureCustomModel call in the Postfix is then a no-op (model already in _states).
    [HarmonyPatch]
    static class OnEquipmentTypeChangedPatch
    {
        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(EquipmentSwitcher), "OnEquipmentTypeChanged");

        static void Postfix(EquipmentSwitcher __instance)
        {
            // Only handle the right-hand switcher — left hand never holds custom items.
            var playerInfo = __instance.GetComponentInParent<PlayerInfo>();
            if (playerInfo == null || __instance != playerInfo.RightHandEquipmentSwitcher)
                return;

            var inventory = playerInfo.Inventory;
            if (inventory == null)
                return;

            var equipped = inventory.GetEffectivelyEquippedItem(true);
            if (!ItemRegistry.IsCustomItem(equipped))
            {
                // Switched to a standard item — clear any stale custom model.
                LocalPlayerUpdateEquipmentSwitchers.ClearCustomModel(inventory);
                return;
            }

            LocalPlayerUpdateEquipmentSwitchers.EnsureCustomModel(__instance, inventory, equipped);
        }
    }

    /// Blocks the entire golf swing aim/charge/fire pipeline when a non-bat custom
    /// item is equipped.
    ///
    /// Root cause: GetEffectivelyEquippedItemPatch returns ItemType.None for custom
    /// items when ignoreEquipmentHiding=false (so the game's visual systems ignore
    /// them). CanAimSwing() calls GetEffectivelyEquippedItem(false) and sees None,
    /// believing no item is held — so it allows the swing-aim camera and power bar.
    ///
    /// Patching CanAimSwing() is the earliest intercept point. Returning false here
    /// keeps IsAimingSwing false, which prevents TryStartChargingSwing from running
    /// at all, which in turn keeps IsChargingSwing false so no swing fires.
    ///
    /// The bat is excluded because it intentionally uses the swing mechanic.
    [HarmonyPatch]
    static class CanAimSwingPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(typeof(PlayerGolfer), "CanAimSwing");

        static bool Prefix(PlayerGolfer __instance, ref bool __result)
        {
            var inventory = __instance.GetComponent<PlayerInventory>();
            if (inventory == null)
                return true;

            // Block swinging while carrying a ball with Glove / Evil Glove —
            // the item stays equipped until release, but swing must not fire.
            var glove = inventory.GetComponent<GloveNetworkBridge>();
            if (glove != null && glove.IsHolding)
            {
                __result = false;
                return false;
            }

            var equipped = inventory.GetEffectivelyEquippedItem(true);
            if (ItemRegistry.IsCustomItem(equipped))
            {
                var def = ItemRegistry.GetDefinition(equipped);
                if (def?.EquipmentType != EquipmentType.GolfClub)
                {
                    __result = false;
                    return false;
                }
            }
            return true;
        }
    }

    /// Intercepts the server-side drop handler for custom items.
    ///
    /// The base game's UserCode_CmdDropItemAt removes the item from inventory and
    /// then calls CourseManager.ServerSpawnItem, which fails for custom item types
    /// (no entry in GameManager.AllItems with a valid Prefab).  We handle custom
    /// items entirely: remove the slot ourselves, then spawn a DroppedCustomItem.
    [HarmonyPatch]
    static class ServerDropCustomItemPatch
    {
        private static readonly FieldInfo SlotsField = AccessTools.Field(
            typeof(PlayerInventory),
            "slots"
        );

        private static readonly MethodInfo RemoveItemAtMethod = AccessTools.Method(
            typeof(PlayerInventory),
            "RemoveItemAt"
        );

        static MethodBase TargetMethod() =>
            AccessTools.Method(
                typeof(PlayerInventory),
                "UserCode_CmdDropItemAt__Int32__Vector3__Vector3__ItemUseId"
            );

        static bool Prefix(
            PlayerInventory __instance,
            int index,
            Vector3 playerVelocity,
            Vector3 playerLocalAngularVelocity,
            ItemUseId itemUseId
        )
        {
            if (!NetworkServer.active)
                return true;

            var slots = (IList<InventorySlot>)SlotsField.GetValue(__instance);
            if (index < 0 || index >= slots.Count)
                return true;

            var slot = slots[index];
            if (!ItemRegistry.IsCustomItem(slot.itemType))
                return true;

            // Remove from inventory — mirrors the base game's first step.
            // Base game's RemoveItemAt now takes a 3rd param, dueToFinishedItemUse.
            // Dropping isn't "due to finished item use", so pass false here too.
            RemoveItemAtMethod.Invoke(__instance, new object[] { index, false, false });

            if (slot.remainingUses <= 0 || AssetLoader.DroppedCustomItemPrefab == null)
                return false;

            // Drop position — same math as base game's UserCode_CmdDropItemAt.
            var dropPos =
                __instance.transform.position
                + Vector3.up * GameManager.PlayerInventorySettings.DropItemVerticalOffset
                + __instance.transform.right * GameManager.GolfSettings.SwingHitBoxLocalCenter.x;

            var velocity = playerVelocity * 0.25f;
            var angularVelocity =
                velocity.sqrMagnitude > 0.001f
                    ? Vector3.Cross(Vector3.up, velocity.normalized) * 3f
                    : Vector3.zero;

            var go = Object.Instantiate(
                AssetLoader.DroppedCustomItemPrefab,
                dropPos,
                __instance.transform.rotation
            );

            go.layer = GameManager.LayerSettings.ItemsLayer;

            var dropped = go.GetComponent<DroppedCustomItem>();
            dropped.ItemType = slot.itemType;
            dropped.RemainingUses = slot.remainingUses;

            // Spawn the visual model on the server so its colliders become part of
            // the parent's compound Rigidbody — this gives the item real terrain
            // collision. The model's own Rigidbody (if any) is destroyed so its
            // colliders fold into the parent's compound shape instead of simulating
            // independently. Clients add a visual-only copy in OnStartClient.
            var modelPrefab = DroppedCustomItem.GetModelPrefabForType(slot.itemType);
            if (modelPrefab != null)
            {
                var model = Object.Instantiate(modelPrefab);
                model.transform.SetParent(go.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                float droppedScale = ItemRegistry.GetDefinition(slot.itemType)?.DroppedModelScale ?? 1f;
                model.transform.localScale = Vector3.one * droppedScale;

                foreach (var modelRb in model.GetComponentsInChildren<Rigidbody>(true))
                    Object.DestroyImmediate(modelRb);

                foreach (var col in model.GetComponentsInChildren<Collider>(true))
                    col.enabled = true;

                // The model keeps the layer it was authored with in the asset bundle
                // (Default) unless we set it explicitly. Its collider folds into this
                // object's compound Rigidbody, so leaving it on Default puts a solid
                // collider on a layer with no collision filtering — every dropped item
                // then generates contact pairs against everything, which is very
                // expensive once items pile up and a player walks over them.
                SetLayerRecursive(model, go.layer);

                model.SetActive(true);
            }

            var rb = go.GetComponent<Rigidbody>();
            if (rb != null)
            {
                // Clear isKinematic before assigning velocities. Writing velocity to a
                // kinematic body logs "Setting linear/angular velocity of a kinematic
                // body is not supported" — two warnings per drop. The values did still
                // take effect (the object is inactive here, so they apply on SetActive),
                // so this ordering is about removing the log noise, not fixing the throw.
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.linearVelocity = velocity;
                rb.angularVelocity = angularVelocity;
            }

            go.SetActive(true);

            // Detailed pre-spawn diagnostic
            {
                var diag = go.GetComponent<Rigidbody>();
                var allCols = go.GetComponentsInChildren<Collider>(true);
                int nonTrigger = 0;
                foreach (var c in allCols)
                    if (!c.isTrigger) nonTrigger++;
                IssaPluginPlugin.Log.LogInfo(
                    $"[DropDiag] PRE-SPAWN {slot.itemType}: "
                    + $"rb={diag != null} kinematic={diag?.isKinematic} gravity={diag?.useGravity} "
                    + $"totalColliders={allCols.Length} nonTrigger={nonTrigger} "
                    + $"childCount={go.transform.childCount}"
                );
                foreach (var c in allCols)
                {
                    bool isRoot = c.gameObject == go;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[DropDiag]   {(isRoot ? "ROOT" : c.gameObject.name)}: "
                        + $"{c.GetType().Name} trigger={c.isTrigger} enabled={c.enabled} "
                        + $"layer={c.gameObject.layer} bounds={c.bounds.size}"
                    );
                }
            }

            NetworkServer.Spawn(go);

            LogDroppedItemPhysics(go, slot.itemType);

            return false; // skip base game (would log an error and return null)
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursive(child.gameObject, layer);
        }

        /// TEMPORARY DIAGNOSTIC — remove once the dropped-item FPS issue is resolved.
        ///
        /// Dumps the physics setup of a freshly dropped custom item: the layer and
        /// collider of the root, and of the model child spawned above. The suspicion is
        /// that the root gets ItemsLayer (assigned in DroppedCustomItem.OnStartClient)
        /// while the model child keeps whatever layer it was authored with in the asset
        /// bundle — leaving an enabled, non-trigger collider on a layer that collides
        /// with everything, which would explain the frame cost when a player walks over
        /// a pile of dropped items.
        ///
        /// Also reports whether the physics layer matrix lets each collider's layer
        /// collide with the player's layer, which is the question that actually matters.
        private static bool _loggedLayerReference;

        private static void LogDroppedItemPhysics(GameObject root, ItemType itemType)
        {
            int playerLayer = GameManager.LayerSettings.PlayerLayer;

            // Print the layer reference once so the per-item lines below can be read
            // without cross-referencing the game's LayerSettings.
            if (!_loggedLayerReference)
            {
                _loggedLayerReference = true;
                var ls = GameManager.LayerSettings;
                IssaPluginPlugin.Log.LogInfo(
                    $"[DropDiag] Layers: Items={ls.ItemsLayer} Player={ls.PlayerLayer} "
                        + $"Foliage={ls.FoliageLayer} Terrain={ls.TerrainLayer} "
                        + $"Hittables={ls.HittablesLayer} Default=0 | "
                        + $"Items-vs-Player collide="
                        + $"{!Physics.GetIgnoreLayerCollision(ls.ItemsLayer, ls.PlayerLayer)} | "
                        + $"Items-vs-Terrain collide="
                        + $"{!Physics.GetIgnoreLayerCollision(ls.ItemsLayer, ls.TerrainLayer)} | "
                        + $"Items-vs-Default collide="
                        + $"{!Physics.GetIgnoreLayerCollision(ls.ItemsLayer, 0)} | "
                        + $"Default-vs-Player collide="
                        + $"{!Physics.GetIgnoreLayerCollision(0, ls.PlayerLayer)}"
                );
            }

            var sb = new System.Text.StringBuilder(256);
            sb.Append("[DropDiag] ")
                .Append(itemType)
                .Append(" (")
                .Append((int)itemType)
                .Append(") ");
            sb.Append("root layer=")
                .Append(LayerMask.LayerToName(root.layer))
                .Append('(')
                .Append(root.layer)
                .Append(')');

            var rootCols = root.GetComponents<Collider>();
            sb.Append(" rootColliders=").Append(rootCols.Length);
            foreach (var c in rootCols)
                AppendCollider(sb, c, playerLayer);

            // Children only — the root's own colliders are already listed above.
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                if (c.gameObject == root)
                    continue;
                sb.Append('\n')
                    .Append("    child '")
                    .Append(c.gameObject.name)
                    .Append("' layer=")
                    .Append(LayerMask.LayerToName(c.gameObject.layer))
                    .Append('(')
                    .Append(c.gameObject.layer)
                    .Append(')');
                AppendCollider(sb, c, playerLayer);
            }

            IssaPluginPlugin.Log.LogInfo(sb.ToString());
        }

        private static void AppendCollider(
            System.Text.StringBuilder sb,
            Collider c,
            int playerLayer
        )
        {
            sb.Append(" [")
                .Append(c.GetType().Name)
                .Append(c.enabled ? " enabled" : " DISABLED")
                .Append(c.isTrigger ? " trigger" : " solid")
                .Append(
                    Physics.GetIgnoreLayerCollision(c.gameObject.layer, playerLayer)
                        ? " ignoresPlayer"
                        : " HITS_PLAYER"
                )
                .Append(']');
        }
    }

    /// Postfix on LocalPlayerUpdateIsEquipmentForceHidden — the authoritative method the game
    /// calls (via TrySelectItemSlot) when the player equips an item.
    ///
    /// The base game calls AnimatorIo.SetEquippedItem(GetEffectivelyEquippedItem(false))
    /// inside LocalPlayerUpdateIsEquipmentForceHidden. For custom items GetEffectivelyEquippedItem(false)
    /// returns None, so PlayerAnimatorSetEquippedItemPatch.Case2 intercepts and fires
    /// TriggerReevaluateUpperBody once. That single trigger is sufficient when switching
    /// from the golf club (no upper body layer) to any custom item, but NOT when
    /// switching between two custom items with different AnimatorItemTypes — the animator
    /// is already in an active upper-body pose and needs a second trigger to transition.
    ///
    /// This Postfix provides that second trigger. Because it fires only from item slot
    /// selection (not every frame like UpdateEquipmentSwitchers), it does not interfere
    /// with golf swing animations.
    [HarmonyPatch]
    static class LocalPlayerUpdateIsEquipmentForceHiddenPatch
    {
        static MethodBase TargetMethod() =>
            AccessTools.Method(typeof(PlayerInventory), "LocalPlayerUpdateIsEquipmentForceHidden");

        private static readonly FieldInfo _localPlayerIsEquipmentForceHiddenField =
            AccessTools.Field(typeof(PlayerInventory), "localPlayerIsEquipmentForceHidden");

        static void Postfix(PlayerInventory __instance)
        {
            if ((bool)_localPlayerIsEquipmentForceHiddenField.GetValue(__instance))
            {
                return;
            }

            var equipped = __instance.GetEffectivelyEquippedItem(true);
            var def = ItemRegistry.GetDefinition(equipped);

            if (def == null)
                return;

            // OnNetworkedEquippedItemChanged swaps runtimeAnimatorController via
            // GameManager.AllItems.TryGetItemData — this is the missing step for custom items
            // whose SyncVar stays None (so the hook never fires and the controller is never switched).
            // SetEquippedItem only sets equippedItemHash; without the right controller, the hash
            // change has no visible effect.
            __instance.PlayerInfo.AnimatorIo.OnNetworkedEquippedItemChanged(
                def.AnimatorChangedItemType,
                equipped
            );
            __instance.PlayerInfo.AnimatorIo.SetEquippedItem(def.AnimatorItemType);
        }
    }

    /// Redirects the animator integer parameter to the correct type when a custom
    /// item is equipped. The animator state machine uses this integer to transition
    /// to the correct upper-body pose (e.g. rocket-launcher-style hold).
    ///
    /// Two cases handled:
    ///   1. Direct custom ItemType passed — substitute AnimatorItemType (same as before).
    ///   2. ItemType.None passed — this happens because the game update now routes
    ///      through UpdateIsEquipmentForceHidden, which calls
    ///      SetEquippedItem(GetEffectivelyEquippedItem(false)). Our
    ///      GetEffectivelyEquippedItemPatch returns None for custom items, so we
    ///      look up the actual equipped item via the instance's PlayerInfo and
    ///      substitute the correct AnimatorItemType.
    [HarmonyPatch(typeof(PlayerAnimatorIo), "SetEquippedItem")]
    static class PlayerAnimatorSetEquippedItemPatch
    {
        static void Prefix(PlayerAnimatorIo __instance, ref ItemType equippedItem)
        {
            var originalItem = equippedItem;

            // Case 1: direct custom item type.
            var def = ItemRegistry.GetDefinition(equippedItem);
            if (def != null)
            {
                equippedItem = def.AnimatorItemType;
                return;
            }

            // Case 2: None was passed because GetEffectivelyEquippedItem(false) suppressed
            // the custom item. Check whether a custom item is actually equipped.
            if (equippedItem != ItemType.None)
            {
                return;
            }

            var playerInfo = __instance.GetComponent<PlayerInfo>();
            if (playerInfo?.Inventory == null)
            {
                return;
            }

            var actualEquipped = playerInfo.Inventory.GetEffectivelyEquippedItem(true);
            var actualDef = ItemRegistry.GetDefinition(actualEquipped);
            if (actualDef != null)
            {
                equippedItem = actualDef.AnimatorItemType;
            }
        }
    }

    /// <summary>
    /// Makes GetEffectivelyEquippedItem(false) return a base-game ItemType for custom
    /// items that borrow that item's stance / aim / use animation:
    ///   • Sniper, AK-47, AA-12, Remington 870, Minigun → ElephantGun
    ///     (items whose EffectiveItemProxy is ElephantGun)
    ///   • Golf Cart Launcher / Javelin / Cannon → RocketLauncher
    ///   • Freeze / Low Gravity / Wind Storm / Glove / Evil Glove / AC130 /
    ///     Predator Missile / Stealth Bomber / Harrier / Moon / UFO Abduction /
    ///     Shape Shifter / Super Shape Shifter / Spinach / Hunter Drone /
    ///     Sticky Grenade / Bear / Nuke / Black Hole Grenade / Donut /
    ///     Super Donut / Poison Jar / Drone Swarm / Rocket Tether Grenade
    ///     → OrbitalLaser
    ///
    /// GetEffectivelyEquippedItem(false) returns None for all custom items because
    /// the game's visual hiding system doesn't know about them.  Every rotation and
    /// aim system downstream keys off this value:
    ///
    ///   • UpdateIsAimingItem / ShouldAim  — returns false for None  → IsAimingItem
    ///     never set by the base game
    ///   • InformIsAimingItemChanged        — sees None → uses golf-swing rotation
    ///     mode (body offset CCW from camera), not gun-aim mode (body faces camera)
    ///
    /// Returning the proxy base ItemType makes those systems behave exactly as they
    /// do for the borrowed weapon.
    ///
    /// This is the most frequently invoked patch in the mod — the base game calls
    /// GetEffectivelyEquippedItem from several per-frame paths — so the Postfix body
    /// is kept to a dictionary lookup and a comparison.
    ///
    /// The re-entrant call to GetEffectivelyEquippedItem(true) is safe: the Postfix
    /// exits immediately when ignoreEquipmentHiding is true, bounding recursion at one
    /// level. It is made once and cached rather than twice, because each call re-enters
    /// the patched method and so pays the Harmony dispatch cost again.
    /// </summary>
    [HarmonyPatch(typeof(PlayerInventory), "GetEffectivelyEquippedItem")]
    static class GetEffectivelyEquippedItemPatch
    {
        static void Postfix(
            PlayerInventory __instance,
            bool ignoreEquipmentHiding,
            ref ItemType __result
        )
        {
            if (ignoreEquipmentHiding)
                return;

            if (ItemRegistry.IsCustomItem(__result))
                __result = ItemType.None;

            // Resolve the unhidden item once. The previous version called this twice,
            // tripling the invocation count of a method already called ~6 times per
            // frame, with both calls returning the same value.
            var actual = __instance.GetEffectivelyEquippedItem(true);
            var actualDef = ItemRegistry.GetDefinition(actual);
            if (actualDef?.EffectiveItemProxy == ItemType.ElephantGun)
                __result = ItemType.ElephantGun;
            else if (
                actual == ItemRegistry.GolfCartLauncherItemType
                || actual == ItemRegistry.JavelinItemType
                || actual == ItemRegistry.CannonItemType
            )
                // Maps to RocketLauncher rather than ElephantGun so the stance, aim pose
                // and reticle all come from the base game's rocket launcher, which these
                // items are modelled on.
                __result = ItemType.RocketLauncher;
            else if (
                actual == ItemRegistry.FreezeItemType
                || actual == ItemRegistry.LowGravityItemType
                || actual == ItemRegistry.WindStormItemType
                || actual == ItemRegistry.NightItemType
                || actual == ItemRegistry.GloveItemType
                || actual == ItemRegistry.EvilGloveItemType
                || actual == ItemRegistry.AC130ItemType
                || actual == ItemRegistry.PredatorMissileItemType
                || actual == ItemRegistry.StealthBomberItemType
                || actual == ItemRegistry.HarrierItemType
                || actual == ItemRegistry.MoonItemType
                || actual == ItemRegistry.UfoAbductionItemType
                || actual == ItemRegistry.ShapeShifterItemType
                || actual == ItemRegistry.SuperShapeShifterItemType
                || actual == ItemRegistry.SpinachItemType
                || actual == ItemRegistry.HunterDroneItemType
                || actual == ItemRegistry.StickyGrenadeItemType
                || actual == ItemRegistry.BearItemType
                || actual == ItemRegistry.NukeItemType
                || actual == ItemRegistry.BlackHoleGrenadeItemType
                || actual == ItemRegistry.DonutItemType
                || actual == ItemRegistry.SuperDonutItemType
                || actual == ItemRegistry.PoisonJarItemType
                || actual == ItemRegistry.DroneSwarmItemType
                || actual == ItemRegistry.RocketTetherGrenadeItemType
                || actual == ItemRegistry.LamborghiniItemType
            )
                // Maps to OrbitalLaser so stance, hand position, and use animation come
                // from the base game's orbital laser — matching AK47→ElephantGun /
                // Cannon→RocketLauncher remaps above.
                __result = ItemType.OrbitalLaser;
        }
    }

    /// <summary>
    /// Safety-net Postfix: corrects IsAimingItem for the sniper and AK47 if something other
    /// than UpdateIsAimingItem resets it after GetEffectivelyEquippedItemPatch
    /// has already made the base game handle it correctly.
    ///
    ///
    /// In the normal path this Postfix is a no-op (currentlyAiming == shouldAim).
    /// </summary>
    [HarmonyPatch(typeof(PlayerInventory), "UpdateIsAimingItem")]
    static class UpdateIsAimingItemPatch
    {
        private static readonly PropertyInfo IsAimingItemProp = typeof(PlayerInventory).GetProperty(
            "IsAimingItem",
            BindingFlags.Public | BindingFlags.Instance
        );

        static void Postfix(PlayerInventory __instance)
        {
            // Resolve once: this runs every frame, and each call re-enters the patched
            // GetEffectivelyEquippedItem, paying Harmony dispatch again.
            var equipped = __instance.GetEffectivelyEquippedItem(true);
            var equippedDef = ItemRegistry.GetDefinition(equipped);
            bool elephantAim = equippedDef?.EffectiveItemProxy == ItemType.ElephantGun;
            bool rocketAim =
                equipped == ItemRegistry.GolfCartLauncherItemType
                || equipped == ItemRegistry.JavelinItemType
                || equipped == ItemRegistry.CannonItemType;
            if (!elephantAim && !rocketAim)
                return;

            // Everything below is gated behind the equipped check above, so the
            // reflective property read only happens while a custom gun is held.
            bool shouldAim = Mouse.current?.rightButton.isPressed ?? false;
            bool currentlyAiming = (bool)(IsAimingItemProp?.GetValue(__instance) ?? false);

            if (currentlyAiming == shouldAim)
                return;

            __instance.PlayerInfo.SetIsAimingItem(shouldAim);
            __instance.PlayerInfo.Movement.InformIsAimingItemChanged();

            // The base game plays the aim sound from UpdateIsAimingItem, but gates it on
            // the raw slot ItemType, which is the custom value and matches none of its
            // cases. Play it on the aim-in edge so these items sound like the rocket
            // launcher they are modelled on.
            if (shouldAim && rocketAim)
                __instance.PlayerInfo.PlayerAudio?.PlayItemAimForAllClients(
                    ItemType.RocketLauncher
                );
        }
    }

    /// Redirects the runtime animator controller lookup when a custom item is equipped.
    ///
    /// Without this, GameManager.AllItems fails to find ItemData for our custom item
    /// types and logs an error (direct custom type case). Also handles the case where
    /// the game passes ItemType.None because GetEffectivelyEquippedItem(false) suppresses
    /// custom items — in that case we look up the actual equipped item and substitute its
    /// AnimatorChangedItemType so the correct controller is applied rather than resetting
    /// to the default.
    ///
    /// The Postfix then calls SetEquippedItem(AnimatorItemType) to restore the
    /// equippedItemHash parameter (which was reset by the controller change) and
    /// re-enable the upper body layer. This covers both the local player and remote
    /// clients (for whom SetEquippedItem is never called by the local-player code path).
    [HarmonyPatch(typeof(PlayerAnimatorIo), "OnNetworkedEquippedItemChanged")]
    static class PlayerAnimatorOnEquippedChangedPatch
    {
        static void Prefix(
            PlayerAnimatorIo __instance,
            ref ItemType previousEquippedItem,
            ref ItemType currentEquippedItem
        )
        {
            var originalItem = previousEquippedItem;

            if (ItemRegistry.IsCustomItem(previousEquippedItem))
            {
                previousEquippedItem = ItemRegistry
                    .CustomItemDefinitionMap[(int)previousEquippedItem]
                    .AnimatorChangedItemType;
                return;
            }

            // The game passes None when GetEffectivelyEquippedItem(false) suppresses a
            // custom item. Look up the actual equipped item and substitute so the correct
            // animator controller is set instead of resetting to the default controller.
            if (previousEquippedItem != ItemType.None)
            {
                return;
            }

            var playerInfo = __instance.GetComponent<PlayerInfo>();
            if (playerInfo?.Inventory == null)
            {
                return;
            }

            var actual = playerInfo.Inventory.GetEffectivelyEquippedItem(true);
            var actualDef = ItemRegistry.GetDefinition(actual);
            if (actualDef != null)
            {
                currentEquippedItem = actualDef.AnimatorChangedItemType;
            }
        }

        static void Postfix(PlayerAnimatorIo __instance)
        {
            var playerInfo = __instance.GetComponentInParent<PlayerInfo>();
            if (playerInfo == null)
                return;

            var inventory = playerInfo.Inventory;
            var rightSwitcher = playerInfo.RightHandEquipmentSwitcher;
            if (inventory == null || rightSwitcher == null)
                return;

            var equipped = inventory.GetEffectivelyEquippedItem(true);
            var def = ItemRegistry.GetDefinition(equipped);

            // Restore equippedItemHash and re-enable the upper body layer after the
            // controller change reset all animator parameters. Covers both the local
            // player (where the hook fires synchronously before AnimatorIo.SetEquippedItem
            // runs) and remote clients (where SetEquippedItem is never called).
            if (def != null)
            {
                __instance.SetEquippedItem(def.AnimatorItemType);
            }

            if (def?.EquipmentType == EquipmentType.GolfClub)
            {
                // Bat shares EquipmentType.GolfClub with regular golf clubs, so
                // OnEquipmentTypeChanged won't fire on remote clients when switching from a
                // golf club to the bat. Use the ItemType-level hook — always fires.
                LocalPlayerUpdateEquipmentSwitchers.EnsureCustomModel(
                    rightSwitcher,
                    inventory,
                    equipped
                );
            }
            else if (def == null && LocalPlayerUpdateEquipmentSwitchers.HasCustomModel(inventory))
            {
                // Switching from a GolfClub custom item back to a standard golf club:
                // same EquipmentType, so OnEquipmentTypeChangedPatch won't fire. Clear model.
                LocalPlayerUpdateEquipmentSwitchers.ClearCustomModel(inventory);
                LocalPlayerUpdateEquipmentSwitchers.ShowDefaultEquipment(rightSwitcher);
            }
        }
    }
}
