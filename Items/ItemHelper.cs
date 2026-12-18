using System.Reflection;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    public static class ItemHelper
    {
        /// Matches the game's own OrbitalLaserHeightSnappingMask / GolfCartGroundMask layers.
        public static readonly int GroundLayerMask =
            LayerMask.GetMask("Default", "Terrain", "Terrain additions", "Interactables", "Environment");

        private static readonly RaycastHit[] raycastHitBuffer = new RaycastHit[30];

        /// Shared buffer for Physics.OverlapSphereNonAlloc — avoids per-call
        /// heap allocation. Safe because Unity physics runs single-threaded.
        public static readonly Collider[] OverlapBuffer = new Collider[64];

        internal static void LogGroundMask()
        {
            IssaPluginPlugin.Log.LogInfo(
                $"[ItemHelper] GroundLayerMask = {GroundLayerMask} (layers: {MaskBitsString(GroundLayerMask)})");
        }

        private static string MaskBitsString(int mask)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < 32; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                string name = LayerMask.LayerToName(i);
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(string.IsNullOrEmpty(name) ? i.ToString() : $"{name}({i})");
            }
            return sb.ToString();
        }

        private static readonly MethodInfo DecrementMethod = typeof(PlayerInventory).GetMethod(
            "DecrementUseFromSlotAt",
            BindingFlags.NonPublic | BindingFlags.Instance
        );

        private static readonly MethodInfo RemoveMethod = typeof(PlayerInventory).GetMethod(
            "RemoveIfOutOfUses",
            BindingFlags.NonPublic | BindingFlags.Instance
        );

        public static void GiveItemToLocalPlayer(ItemType itemType, int uses, string logTag)
        {
            var inventory = GameManager.LocalPlayerInventory;
            if (inventory == null)
            {
                IssaPluginPlugin.Log.LogWarning($"[{logTag}] No local player inventory.");
                return;
            }

            if (NetworkServer.active)
            {
                // Host is always allowed to give themselves items.
                bool added = ItemRegistry.DirectAddCustomItem(inventory, itemType, uses);
                if (!added)
                    IssaPluginPlugin.Log.LogWarning(
                        $"[{logTag}] Failed to add item (inventory full?)."
                    );
            }
            else
            {
                // Non-host clients send a request to the server, which checks
                // AllowHotkeyItemGiving before granting.
                NetworkClient.Send(new GiveItemRequestMessage { ItemType = itemType, Uses = uses });
                IssaPluginPlugin.Log.LogInfo($"[{logTag}] Sent item request to server.");
            }
        }

        public static void DecrementAndRemove(PlayerInventory inventory, int slotIndex)
        {
            DecrementMethod?.Invoke(inventory, new object[] { slotIndex });
            RemoveMethod?.Invoke(inventory, new object[] { slotIndex, true });
        }


        private static readonly MethodInfo SetItemUseMethod = typeof(PlayerInventory).GetMethod(
            "SetCurrentItemUse",
            BindingFlags.NonPublic | BindingFlags.Instance
        );

        public static void SetCurrentItemUse(PlayerInventory inventory, ItemUseType type)
        {
            SetItemUseMethod?.Invoke(inventory, new object[] { type });
        }

        // public static void ApplyRecoil(
        //     PlayerInventory inventory,
        //     Vector3 shotDirection,
        //     float recoil
        // )
        // {
        //     if (recoil == 0f)
        //         return;
        //     inventory.PlayerInfo.Rigidbody.linearVelocity -= shotDirection.normalized * recoil;
        // }

        /// <summary>
        /// Server-side: consumes the item at an explicit <paramref name="slotIndex"/>.
        /// Prefer this overload when the slot index was transmitted in a network message
        /// so a ClientToServer SyncVar lag on <c>NetworkedEquippedItemIndex</c> cannot
        /// consume the wrong slot. <c>EquippedItemIndex</c> is local-only on remotes.
        /// </summary>
        public static void ConsumeItemAtSlot(PlayerInventory inventory, int slotIndex)
        {
            if (slotIndex < 0)
                return;

            SetCurrentItemUse(inventory, ItemUseType.Regular);
            DecrementAndRemove(inventory, slotIndex);
            SetCurrentItemUse(inventory, ItemUseType.None);
        }

        /// Server-side convenience: wraps SetCurrentItemUse + DecrementAndRemove + SetCurrentItemUse.
        ///
        /// Only reliable for the host's own inventory. For remote-client inventories use
        /// <see cref="ConsumeItemAtSlot"/> with the slot index passed in the network message.
        public static void ConsumeEquippedItem(PlayerInventory inventory)
        {
            int slot =
                (!inventory.isLocalPlayer && NetworkServer.active)
                    ? inventory.PlayerInfo.NetworkedEquippedItemIndex
                    : inventory.EquippedItemIndex;
            if (slot < 0)
                return;

            SetCurrentItemUse(inventory, ItemUseType.Regular);
            DecrementAndRemove(inventory, slot);
            SetCurrentItemUse(inventory, ItemUseType.None);
        }

        /// <summary>
        /// Casts a ray straight down from well above the given XZ coordinate and
        /// returns the Y of the first ground hit, offset slightly upward so the
        /// marker disc sits on top of the surface rather than clipping into it.
        ///
        /// Falls back to <paramref name="fallbackY"/> when nothing is hit (e.g. the
        /// marker is dragged over a void or out-of-bounds area).
        ///
        /// Performance note: a single Physics.Raycast per frame is negligible.
        /// The layer mask excludes players and triggers so we only hit solid world
        /// geometry. Tighten the mask further if your project has a dedicated
        /// "Terrain" or "Ground" layer.
        /// </summary>
        public static float SampleTerrainY(float x, float z, float fallbackY)
        {
            const float castOriginHeight = 2000f;
            const float markerSurfaceOffset = 0.5f;
            const float minGroundNormalY = 0.45f;

            var origin = new Vector3(x, castOriginHeight, z);
            int numHits = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                raycastHitBuffer,
                castOriginHeight * 2f,
                GameManager.LayerSettings.PlayerGroundableMask,
                QueryTriggerInteraction.Ignore
            );

            bool found = false;
            float bestY = 0f;
            float bestDistToRef = float.MaxValue;
            int ceilingsSkipped = 0;

            for (int i = 0; i < numHits; i++)
            {
                ref RaycastHit hit = ref raycastHitBuffer[i];
                if (hit.normal.y < minGroundNormalY)
                {
                    ceilingsSkipped++;
                    continue;
                }
                float distToRef = Mathf.Abs(hit.point.y - fallbackY);
                if (!found || distToRef < bestDistToRef)
                {
                    bestY = hit.point.y;
                    bestDistToRef = distToRef;
                    found = true;
                }
            }

            if (ceilingsSkipped > 0)
                IssaPluginPlugin.Log.LogDebug(
                    $"[SampleTerrainY] Skipped {ceilingsSkipped} ceiling hit(s) at ({x:F0},{z:F0}), found={found}");

            if (numHits >= raycastHitBuffer.Length)
                IssaPluginPlugin.Log.LogWarning(
                    $"[SampleTerrainY] Hit buffer full ({raycastHitBuffer.Length}) at ({x:F0},{z:F0}). "
                    + "Ground result may be inaccurate.");

            if (found)
                return bestY + markerSurfaceOffset;

            return fallbackY;
        }

        // ── Rocket launcher firing effects ───────────────────────────────────

        /// <summary>
        /// Plays the base game's rocket launcher muzzle flash, back blast and shot
        /// sound for every client, as if <paramref name="inventory"/> had just fired a
        /// real rocket.
        ///
        /// Shared by the custom launcher-style items (Golf Cart Launcher, Javelin),
        /// which are all held and animated as the rocket launcher, so reusing its
        /// effects keeps them consistent with the weapon the player appears to hold.
        ///
        /// The two pooled VFX are the ones VfxManager.PlayRocketLaunchLocalOnly spawns
        /// for a real rocket, positioned from the rocket launcher barrel helpers, so
        /// they line up with the model without any manual placement.
        ///
        /// PlayerAudio.PlayRocketLauncherShotForAllClients handles its own networking.
        /// It is server-rate-limited to 5 calls per 0.5s, so an item firing faster than
        /// that will have some shot sounds dropped.
        /// </summary>
        public static void PlayRocketLauncherFireEffects(PlayerInventory inventory)
        {
            if (inventory == null)
                return;

            inventory.PlayerInfo?.PlayerAudio?.PlayRocketLauncherShotForAllClients();

            // Mirrors the placement PlayRocketLaunchLocalOnly uses internally.
            Quaternion muzzleRotation = inventory.GetRocketLauncherRocketRotation();
            Quaternion backBlastRotation =
                Quaternion.AngleAxis(180f, inventory.transform.up) * muzzleRotation;

            PlayShotVfx(
                VfxType.RocketLauncherMuzzle,
                inventory.GetRocketLauncherBarrelFrontEndPosition(),
                muzzleRotation
            );

            PlayShotVfx(
                VfxType.RocketLauncherBackBlast,
                inventory.GetRocketLauncherBarrelBackEndPosition(),
                backBlastRotation
            );
        }

        /// <summary>
        /// Plays one pooled VFX for every player, from either a host or a pure client.
        ///
        /// The entry point depends on where this runs:
        ///   - On a pure client, ClientPlayPooledVfxForAllClients plays locally and Cmds
        ///     the rest. Calling it on the server instead LOGS AN ERROR AND DOES NOTHING
        ///     ("On the server, ServerPlayPooledVfxForAllClients should be called
        ///     instead"), so a host would see no effect at all.
        ///   - On the host, ServerPlayPooledVfxForAllClients RPCs the other clients but
        ///     does not play locally, so the host also plays it itself.
        /// </summary>
        public static void PlayShotVfx(VfxType vfxType, Vector3 position, Quaternion rotation)
        {
            if (NetworkServer.active)
            {
                // Host: RPC reaches the other clients only, so play it here too.
                VfxManager.PlayPooledVfxLocalOnly(vfxType, position, rotation);
                VfxManager.ServerPlayPooledVfxForAllClients(
                    vfxType,
                    position,
                    rotation,
                    connectionToSkip: NetworkServer.localConnection
                );
                return;
            }

            // Pure client: plays locally and forwards to everyone else.
            VfxManager.ClientPlayPooledVfxForAllClients(vfxType, position, rotation);
        }

        // ── Layer helpers ─────────────────────────────────────────────────

        internal static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            for (int i = 0; i < go.transform.childCount; i++)
                SetLayerRecursive(go.transform.GetChild(i).gameObject, layer);
        }

    }
}
