using System.Collections.Generic;
using IssaPlugin.Network;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    public class LamborghiniNetworkBridge : NetworkBridgeBase
    {
        private static readonly List<GameObject> _serverSpawnedLamborghinis = new();

        public void ServerHandleSpawnRequest(
            NetworkConnectionToClient conn,
            LamborghiniSpawnRequestMessage msg
        )
        {
            if (!isServer)
                return;

            var player = conn?.identity?.GetComponent<PlayerInfo>();
            if (player == null)
                return;

            var inventory = player.GetComponent<PlayerInventory>();
            int equippedSlotIndex = msg.EquippedSlotIndex;

            bool fromRemoteClient =
                conn != null && conn != NetworkServer.localConnection;

            // Anti-cheat validation for remote clients only.
            //
            // The client's OnUse calls DecrementAndRemove (which goes through
            // base-game [Command]s) and then sends this spawn message. The
            // Command may arrive at the server before or after this message,
            // so the slot can hold the Lambo OR be already empty. Both are
            // valid — only reject if the slot holds a *different* item.
            //
            // On the host, consumption is synchronous and always wins the
            // race, so the slot is already empty; skip validation entirely
            // (same pattern as GolfCartLauncherNetworkBridge).
            if (fromRemoteClient && inventory != null)
            {
                var slotType = ItemRegistry.GetItemTypeAtSlot(inventory, equippedSlotIndex);
                if (slotType != ItemRegistry.LamborghiniItemType
                    && slotType != ItemType.None)
                {
                    IssaPluginPlugin.Log.LogWarning(
                        "[Lamborghini] Spawn request from a player without the item."
                    );
                    return;
                }

                // If the Command hasn't arrived yet, consume server-side.
                if (slotType == ItemRegistry.LamborghiniItemType)
                    ItemHelper.ConsumeItemAtSlot(inventory, equippedSlotIndex);
            }

            var prefab = GameManager.GolfCartSettings?.Prefab;
            if (prefab == null)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[Lamborghini] GolfCartSettings.Prefab is null; cannot spawn."
                );
                return;
            }

            Vector3 spawnPos =
                player.transform.position
                + player.transform.forward * 3f
                + Vector3.up * 1f;

            Quaternion spawnRot = Quaternion.LookRotation(
                player.transform.forward,
                Vector3.up
            );

            GolfCartInfo cart = Object.Instantiate(prefab, spawnPos, spawnRot);
            if (cart == null)
                return;

            ServerAuthoritativeTransform.Apply(cart.gameObject, "Lamborghini");
            if (cart.Movement != null)
                cart.Movement.syncDirection = SyncDirection.ServerToClient;

            NetworkServer.Spawn(cart.gameObject);

            cart.NetworkresponsiblePlayer = player;

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] Spawned cart netId={cart.netId} at {cart.transform.position} "
                    + $"for player {player.name}"
            );

            // Seat the player BEFORE applying visuals/physics — the game's
            // ServerTryAssignPassengerToSeat may check settings state internally.
            bool seated = GolfCartHelper.ServerSeatPlayer(cart, player, "Lamborghini");
            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] ServerSeatPlayer returned {seated}; "
                    + $"player.IsUsingItemAtAll={player.Inventory?.IsUsingItemAtAll}, "
                    + $"player.CanEnterGolfCart={player.CanEnterGolfCart()}"
            );

            byte colorIndex = LamborghiniVisualSwap.PickRandomColorIndex();
            LamborghiniVisualSwap.ApplyFull(cart, colorIndex);

            NetworkServer.SendToAll(
                new LamborghiniApplyVisualsMessage
                {
                    CartNetId = cart.netId,
                    ColorIndex = colorIndex,
                }
            );

            float lifetime = ModConfig.Lamborghini.Lifetime.Value;
            if (lifetime > 0f)
                cart.gameObject
                    .AddComponent<LaunchedGolfCartDespawner>()
                    .Initialize(lifetime);

            _serverSpawnedLamborghinis.RemoveAll(c => c == null);
            _serverSpawnedLamborghinis.Add(cart.gameObject);
        }

        // ================================================================
        //  Turbo VFX — server relays start/stop to all clients
        // ================================================================

        public static void ServerHandleTurboStart(
            NetworkConnectionToClient conn,
            LamborghiniTurboStartMessage msg
        )
        {
            if (!NetworkServer.active) return;
            if (!NetworkServer.spawned.TryGetValue(msg.CartNetId, out var identity)) return;
            var marker = identity.GetComponent<LamborghiniMarker>();
            if (marker == null) return;

            var cart = identity.GetComponent<GolfCartInfo>();
            if (cart == null) return;
            var player = conn?.identity?.GetComponent<PlayerInfo>();
            if (player == null) return;
            var seat = player.ActiveGolfCartSeat;
            if (!seat.IsValid() || seat.golfCart != cart || seat.seat != 0) return;

            marker.ServerTurboActive = true;
            NetworkServer.SendToAll(msg);
        }

        public static void ServerHandleTurboStop(
            NetworkConnectionToClient conn,
            LamborghiniTurboStopMessage msg
        )
        {
            if (!NetworkServer.active) return;
            if (!NetworkServer.spawned.TryGetValue(msg.CartNetId, out var identity)) return;
            var marker = identity.GetComponent<LamborghiniMarker>();
            if (marker == null) return;

            var cart = identity.GetComponent<GolfCartInfo>();
            if (cart == null) return;
            var player = conn?.identity?.GetComponent<PlayerInfo>();
            if (player == null) return;
            var seat = player.ActiveGolfCartSeat;
            if (!seat.IsValid() || seat.golfCart != cart || seat.seat != 0) return;

            marker.ServerTurboActive = false;
            NetworkServer.SendToAll(msg);
        }

        public static void HandleTurboStartClient(LamborghiniTurboStartMessage msg)
        {
            if (!NetworkClient.spawned.TryGetValue(msg.CartNetId, out var identity)) return;
            var marker = identity.GetComponent<LamborghiniMarker>();
            if (marker == null || marker.LamboModel == null) return;
            if (marker.TurboVfxInstance != null) return;

            if (AssetLoader.JetpackParticlePrefab == null) return;

            marker.TurboVfxInstance = Object.Instantiate(AssetLoader.JetpackParticlePrefab);
            marker.TurboVfxInstance.transform.SetParent(marker.LamboModel.transform, false);
            marker.TurboVfxInstance.transform.localPosition = new Vector3(0f, 0.3f, -1.5f);
            marker.TurboVfxInstance.transform.localRotation =
                Quaternion.Euler(90f, 0f, 0f);
            marker.TurboVfxInstance.SetActive(true);
        }

        public static void HandleTurboStopClient(LamborghiniTurboStopMessage msg)
        {
            if (!NetworkClient.spawned.TryGetValue(msg.CartNetId, out var identity)) return;
            var marker = identity.GetComponent<LamborghiniMarker>();
            if (marker == null) return;
            if (marker.TurboVfxInstance != null)
            {
                Object.Destroy(marker.TurboVfxInstance);
                marker.TurboVfxInstance = null;
            }
        }

        private static void ServerDestroyAll()
        {
            foreach (var go in _serverSpawnedLamborghinis)
            {
                if (go != null)
                    NetworkServer.Destroy(go);
            }

            _serverSpawnedLamborghinis.Clear();
        }

        public override void ServerHoleCleanup()
        {
            ServerDestroyAll();
        }

        public override void ClientHoleCleanup() { }

        public override void OnStopServer()
        {
            ServerDestroyAll();
        }
    }
}
