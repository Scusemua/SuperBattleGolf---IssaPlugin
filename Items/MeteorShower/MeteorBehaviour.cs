using System.Reflection;
using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    /// <summary>
    /// Server-only behaviour attached to each spawned meteor. Drives the meteor
    /// from its spawn point toward its target position at a fixed speed, then
    /// detonates on ground impact using the temp-Rocket + ServerExplode pattern.
    /// Clients see the meteor via NetworkTransform; detonation VFX is broadcast
    /// via MeteorImpactMessage.
    /// </summary>
    public class MeteorBehaviour : MonoBehaviour
    {
        private const float MinGroundNormalY = 0.45f;
        private const float GroundProximityDistance = 4f;
        private const float Timeout = 30f;

        // ── Configuration (set by MeteorShowerNetworkBridge before Start) ─────

        public Vector3 TargetPosition;
        public float FallSpeed = 80f;
        public float Acceleration;
        public float ExplosionScale = 2f;
        public float ExplosionVfxScale = 1.5f;
        public float MeteorScale = 1f;
        public PlayerInfo ThrowerInfo;
        public ItemUseId ItemUseId;

        // ── Internal state ────────────────────────────────────────────────────

        private Rigidbody _rb;
        private Vector3 _direction;
        private bool _detonated;
        private float _elapsed;
        private float _currentSpeed;

        private static readonly RaycastHit[] _hitBuffer = new RaycastHit[8];

        private static readonly MethodInfo ServerExplodeMethod = typeof(Rocket).GetMethod(
            "ServerExplode",
            BindingFlags.NonPublic | BindingFlags.Instance
        );

        // ── Unity lifecycle ───────────────────────────────────────────────────

        private void Start()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null)
                _rb = gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = true;
            _rb.useGravity = false;

            _currentSpeed = FallSpeed;

            _direction = (TargetPosition - transform.position).normalized;
            if (_direction.sqrMagnitude < 0.001f)
                _direction = Vector3.down;

            transform.rotation = Quaternion.LookRotation(_direction)
                * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        }

        private void FixedUpdate()
        {
            if (!NetworkServer.active || _detonated)
                return;

            _elapsed += Time.fixedDeltaTime;
            if (_elapsed >= Timeout)
            {
                Detonate();
                return;
            }

            if (Acceleration > 0f)
                _currentSpeed += Acceleration * Time.fixedDeltaTime;

            float stepDist = _currentSpeed * Time.fixedDeltaTime;

            int hitCount = Physics.RaycastNonAlloc(
                transform.position,
                _direction,
                _hitBuffer,
                stepDist + GroundProximityDistance,
                ItemHelper.GroundLayerMask,
                QueryTriggerInteraction.Ignore
            );

            for (int i = 0; i < hitCount; i++)
            {
                ref RaycastHit hit = ref _hitBuffer[i];
                if (hit.normal.y < MinGroundNormalY)
                    continue;

                _rb.MovePosition(hit.point);
                Detonate();
                return;
            }

            _rb.MovePosition(transform.position + _direction * stepDist);
        }

        // ── Detonation ────────────────────────────────────────────────────────

        public void Detonate()
        {
            if (_detonated)
                return;
            _detonated = true;

            Vector3 pos = transform.position;

            NetworkServer.SendToAll(
                new MeteorImpactMessage
                {
                    Position = pos,
                    ExplosionVfxScale = ExplosionVfxScale,
                }
            );

            var tempRocket = Object.Instantiate(
                GameManager.ItemSettings.RocketPrefab,
                pos,
                Quaternion.identity
            );

            if (tempRocket != null)
            {
                tempRocket.gameObject.AddComponent<CustomSpawnedRocket>();
                tempRocket.ServerInitialize(ThrowerInfo, null, ItemUseId);
                NetworkServer.Spawn(tempRocket.gameObject, (NetworkConnectionToClient)null);
                ExplosionScaler.Register(tempRocket, ExplosionScale);

                bool immune = MeteorShowerNetworkBridge.ImmunePlayerGuids.Contains(
                    ThrowerInfo.PlayerId.Guid
                );
                if (immune)
                    MeteorShowerNetworkBridge.ImmuneExplosionIds.Add(ItemUseId);

                ServerExplodeMethod?.Invoke(tempRocket, new object[] { pos });

                if (immune)
                    MeteorShowerNetworkBridge.ImmuneExplosionIds.Remove(ItemUseId);
            }

            NetworkServer.Destroy(gameObject);
        }
    }
}
