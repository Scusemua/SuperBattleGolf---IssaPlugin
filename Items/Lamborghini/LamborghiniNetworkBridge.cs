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

            if (fromRemoteClient)
            {
                if (
                    inventory == null
                    || ItemRegistry.GetItemTypeAtSlot(inventory, equippedSlotIndex)
                        != ItemRegistry.LamborghiniItemType
                )
                {
                    IssaPluginPlugin.Log.LogWarning(
                        "[Lamborghini] Spawn request from a player without the item."
                    );
                    return;
                }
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

            LamborghiniVisualSwap.ApplyFull(cart);

            NetworkServer.SendToAll(
                new LamborghiniApplyVisualsMessage { CartNetId = cart.netId }
            );

            float lifetime = ModConfig.Lamborghini.Lifetime.Value;
            if (lifetime > 0f)
                cart.gameObject
                    .AddComponent<LaunchedGolfCartDespawner>()
                    .Initialize(lifetime);

            _serverSpawnedLamborghinis.RemoveAll(c => c == null);
            _serverSpawnedLamborghinis.Add(cart.gameObject);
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
