using System.Collections;
using System.Collections.Generic;
using IssaPlugin.Network;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    public class MeteorShowerNetworkBridge : NetworkBridgeBase
    {
        // ── Server state ──────────────────────────────────────────────────────

        private readonly List<GameObject> _activeMeteors = new List<GameObject>();
        private bool _serverSessionActive;
        private Coroutine _serverRoutine;
        private ulong _sessionThrowerGuid;

        private static int NextUseIndex() => MeteorShowerItem.NextUseIndex();

        // ── Thrower immunity ──────────────────────────────────────────────────
        // ItemUseIds of active meteor explosions whose thrower should be immune.
        // Populated by MeteorBehaviour.Detonate, checked by MeteorHitImmunityPatch.
        internal static readonly HashSet<ItemUseId> ImmuneExplosionIds = new HashSet<ItemUseId>();
        // GUIDs of players who have an active ExcludeThrower meteor shower.
        // Used by ExplosionPatches to skip bonus knockback on the thrower.
        internal static readonly HashSet<ulong> ImmunePlayerGuids = new HashSet<ulong>();

        // ── Mirror lifecycle ──────────────────────────────────────────────────

        public override void OnStopServer()
        {
            if (_serverSessionActive)
                ForceServerCleanup();
        }

        // ── Server entry point ────────────────────────────────────────────────

        public void ServerActivate()
        {
            if (_serverSessionActive)
            {
                IssaPluginPlugin.Log.LogWarning(
                    "[MeteorShower] Session already active — ignoring."
                );
                return;
            }

            var inventory = GetComponent<PlayerInventory>();
            if (inventory == null)
            {
                IssaPluginPlugin.Log.LogError(
                    "[MeteorShower] No PlayerInventory on bridge object."
                );
                return;
            }

            if (AssetLoader.MeteorPrefab == null)
            {
                IssaPluginPlugin.Log.LogError("[MeteorShower] MeteorPrefab not loaded.");
                return;
            }

            ItemHelper.ConsumeEquippedItem(inventory);

            if (ModConfig.MeteorShower.ExcludeThrower.Value)
                ImmunePlayerGuids.Add(inventory.PlayerInfo.PlayerId.Guid);

            float duration = ModConfig.MeteorShower.ShowerDuration.Value;
            float frequency = ModConfig.MeteorShower.MeteorsPerSecond.Value;
            int totalMeteors = Mathf.Max(1, Mathf.RoundToInt(duration * frequency));

            _serverSessionActive = true;
            _sessionThrowerGuid = inventory.PlayerInfo.PlayerId.Guid;
            _serverRoutine = StartCoroutine(
                ServerShowerRoutine(inventory.PlayerInfo, totalMeteors, duration)
            );

            ItemWarningBroadcaster.Broadcast(
                inventory.PlayerInfo.PlayerId.PlayerName,
                ItemRegistry.MeteorShowerItemType,
                "Meteor Shower",
                senderNetId: netId
            );

            NetworkServer.SendToAll(
                new MeteorShowerBeginClientMessage
                {
                    MeteorCount = totalMeteors,
                    Duration = duration,
                }
            );

            IssaPluginPlugin.Log.LogInfo(
                $"[MeteorShower] Started: {totalMeteors} meteors over {duration:F1}s."
            );
        }

        // ── Server shower routine ─────────────────────────────────────────────

        private IEnumerator ServerShowerRoutine(
            PlayerInfo summoner,
            int totalMeteors,
            float duration
        )
        {
            float interval = totalMeteors > 1 ? duration / totalMeteors : 0f;
            float spawnHeight = ModConfig.MeteorShower.SpawnHeight.Value;
            float spread = ModConfig.MeteorShower.TargetSpread.Value;
            float maxAngleRad = Mathf.Clamp(ModConfig.MeteorShower.MaxApproachAngle.Value, 0f, 80f)
                * Mathf.Deg2Rad;

            for (int i = 0; i < totalMeteors; i++)
            {
                if (!_serverSessionActive)
                    yield break;

                Vector3 targetPos = PickTargetPosition(summoner, spread);

                float angleRad = Random.Range(0f, maxAngleRad);
                float azimuth = Random.Range(0f, 2f * Mathf.PI);
                float horizontalOffset = spawnHeight * Mathf.Tan(angleRad);
                Vector3 spawnPos = new Vector3(
                    targetPos.x + Mathf.Cos(azimuth) * horizontalOffset,
                    targetPos.y + spawnHeight,
                    targetPos.z + Mathf.Sin(azimuth) * horizontalOffset
                );

                SpawnOneMeteor(spawnPos, targetPos, summoner);

                if (i < totalMeteors - 1 && interval > 0f)
                    yield return new WaitForSeconds(interval);
            }

            // Wait for all remaining meteors to detonate or timeout.
            float timeout = (spawnHeight / Mathf.Max(ModConfig.MeteorShower.FallSpeed.Value, 1f))
                + 15f;
            float elapsed = 0f;
            while (_activeMeteors.Count > 0 && elapsed < timeout)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            EndServerSession();
        }

        private void SpawnOneMeteor(Vector3 spawnPos, Vector3 targetPos, PlayerInfo summoner)
        {
            var meteorGo = Object.Instantiate(
                AssetLoader.MeteorPrefab,
                spawnPos,
                Quaternion.identity
            );

            var itemUseId = new ItemUseId(
                summoner.PlayerId.Guid,
                NextUseIndex(),
                ItemType.RocketLauncher,
                false
            );

            float baseScale = ModConfig.MeteorShower.MeteorScale.Value;
            float variance = ModConfig.MeteorShower.MeteorScaleVariance.Value;
            float meteorScale = Mathf.Max(0.1f, Random.Range(baseScale - variance, baseScale + variance));
            float scaleFactor = meteorScale / Mathf.Max(baseScale, 0.1f);

            var behaviour = meteorGo.AddComponent<MeteorBehaviour>();
            behaviour.TargetPosition = targetPos;
            behaviour.FallSpeed = ModConfig.MeteorShower.FallSpeed.Value;
            behaviour.Acceleration = ModConfig.MeteorShower.Acceleration.Value;
            behaviour.ExplosionScale = ModConfig.MeteorShower.ExplosionScale.Value * scaleFactor;
            behaviour.ExplosionVfxScale = ModConfig.MeteorShower.ExplosionVfxScale.Value * scaleFactor;
            behaviour.MeteorScale = meteorScale;
            behaviour.ThrowerInfo = summoner;
            behaviour.ItemUseId = itemUseId;

            meteorGo.transform.localScale = Vector3.one * meteorScale;

            ServerAuthoritativeTransform.Apply(meteorGo, "MeteorShower");
            ItemHelper.SetLayerRecursive(meteorGo, GameManager.LayerSettings.ItemsLayer);
            NetworkServer.Spawn(meteorGo);

            _activeMeteors.Add(meteorGo);
            StartCoroutine(WatchMeteor(meteorGo));
        }

        private IEnumerator WatchMeteor(GameObject meteorGo)
        {
            while (meteorGo != null)
                yield return null;

            _activeMeteors.Remove(meteorGo);

            if (_serverSessionActive && _activeMeteors.Count == 0)
                EndServerSession();
        }

        // ── Target selection ──────────────────────────────────────────────────

        private static readonly List<Transform> _candidateScratch = new List<Transform>();

        private Vector3 PickTargetPosition(PlayerInfo summoner, float spread)
        {
            _candidateScratch.Clear();

            bool excludeThrower = ModConfig.MeteorShower.ExcludeThrower.Value;

            var local = GameManager.LocalPlayerInfo;
            if (local != null && IsValidTarget(local, summoner, excludeThrower))
                _candidateScratch.Add(local.transform);

            var remotes = GameManager.RemotePlayers;
            if (remotes != null)
                foreach (var p in remotes)
                    if (IsValidTarget(p, summoner, excludeThrower))
                        _candidateScratch.Add(p.transform);

            Vector3 basePos;
            if (_candidateScratch.Count > 0)
            {
                var target = _candidateScratch[Random.Range(0, _candidateScratch.Count)];
                basePos = target.position;
            }
            else
            {
                basePos = transform.position;
            }

            basePos.x += Random.Range(-spread, spread);
            basePos.z += Random.Range(-spread, spread);
            return basePos;
        }

        private static bool IsValidTarget(
            PlayerInfo player,
            PlayerInfo summoner,
            bool excludeThrower
        )
        {
            if (player == null || !player.gameObject.activeInHierarchy)
                return false;

            if (
                excludeThrower
                && summoner != null
                && player.PlayerId.Guid == summoner.PlayerId.Guid
            )
                return false;

            if (player.AsGolfer?.MatchResolution == PlayerMatchResolution.Scored)
                return false;

            if (player.IsSmokeBombInvisibilityActive)
                return false;

            return true;
        }

        // ── Session end / cleanup ─────────────────────────────────────────────

        private void EndServerSession()
        {
            if (!_serverSessionActive)
                return;

            _serverSessionActive = false;
            ImmunePlayerGuids.Remove(_sessionThrowerGuid);

            if (_serverRoutine != null)
            {
                StopCoroutine(_serverRoutine);
                _serverRoutine = null;
            }

            var toDestroy = new List<GameObject>(_activeMeteors);
            _activeMeteors.Clear();

            foreach (var meteor in toDestroy)
                if (meteor != null)
                    NetworkServer.Destroy(meteor);

            NetworkServer.SendToAll(new MeteorShowerEndClientMessage());

            IssaPluginPlugin.Log.LogInfo("[MeteorShower] Server session ended.");
        }

        public override void ServerHoleCleanup()
        {
            if (_serverSessionActive)
                ForceServerCleanup();
        }

        public override void ClientHoleCleanup()
        {
            MeteorShowerSkyDimmer.ForceRestore();
        }

        private void ForceServerCleanup()
        {
            if (_serverRoutine != null)
            {
                StopCoroutine(_serverRoutine);
                _serverRoutine = null;
            }

            foreach (var meteor in _activeMeteors)
                if (meteor != null)
                    NetworkServer.Destroy(meteor);

            _activeMeteors.Clear();
            _serverSessionActive = false;
            ImmunePlayerGuids.Remove(_sessionThrowerGuid);

            NetworkServer.SendToAll(new MeteorShowerEndClientMessage());
        }

        // ── Static client message handlers ────────────────────────────────────

        public static void HandleMeteorImpact(MeteorImpactMessage msg)
        {
            // VFX and screen shake are already handled by the base game's OnExploded
            // (default-scale) and by ExplosionPatches (scaled). This handler is kept
            // for future client-side meteor-specific effects (e.g. a unique sound).
        }

        public static void HandleBeginClient(MeteorShowerBeginClientMessage msg)
        {
            IssaPluginPlugin.Log.LogInfo(
                $"[MeteorShower] Shower started — {msg.MeteorCount} meteor(s) over {msg.Duration:F1}s."
            );
            MeteorShowerSkyDimmer.Begin(IssaPluginPlugin.Instance, msg.Duration);
        }

        public static void HandleEndClient(MeteorShowerEndClientMessage msg)
        {
            IssaPluginPlugin.Log.LogInfo("[MeteorShower] Shower ended.");
            MeteorShowerSkyDimmer.End();
        }
    }
}
