using UnityEngine;

namespace IssaPlugin.Items
{
    /// <summary>
    /// Server-side MonoBehaviour added dynamically to the Donut GameObject after spawn.
    /// Drives terrain-following altitude and smooth yaw rotation toward the movement
    /// direction.  All values are set by DonutNetworkBridge from incoming DonutMoveMessages.
    /// NetworkTransform syncs the resulting position to clients each frame.
    /// </summary>
    public class DonutFlyBehaviour : CustomHittable
    {
        private const string LogTag = "DonutFly";
        private const float MinGroundNormalY = 0.45f;

        /// Normalised world-space horizontal direction set each frame by the bridge.
        /// Vector3.zero = no movement.
        public Vector3 MoveInput;

        private Rigidbody _rb;

        public GameObject DonutLaserTarget;

        private static readonly RaycastHit[] _hitBuffer = new RaycastHit[8];
        private bool _loggedCeiling;

        private void Start()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _rb.useGravity = false;
                _rb.freezeRotation = true; // rotation is driven by transform, not physics
            }

            gameObject.layer = GameManager.LayerSettings.HittablesLayer;

            DonutLaserTarget = new GameObject("Donut_LaserTarget");
            DonutLaserTarget.transform.SetParent(transform);
        }

        private void FixedUpdate()
        {
            if (_rb == null)
                return;

            float speed = ModConfig.Donut.Speed.Value;
            float targetAltitude = ModConfig.Donut.Altitude.Value;
            float followSpeed = ModConfig.Donut.TerrainFollowSpeed.Value;

            // ── Terrain-following Y ──────────────────────────────────────────
            // Ray starts slightly below the Donut to avoid hitting its own
            // colliders. Uses normal filtering so ceilings are skipped.
            float targetY;
            Vector3 rayOrigin = transform.position + Vector3.down * 5f;
            if (TryFindGroundBelow(rayOrigin, 2100f, out RaycastHit groundHit))
            {
                targetY = groundHit.point.y + targetAltitude;
                DonutLaserTarget.transform.position = groundHit.point;
            }
            else
            {
                targetY = targetAltitude; // no terrain below — hold current height
            }

            float yVelocity = (targetY - transform.position.y) * followSpeed;

            // ── Horizontal velocity from player input ────────────────────────
            Vector3 horizVel = new Vector3(MoveInput.x, 0f, MoveInput.z) * speed;

            _rb.linearVelocity = new Vector3(horizVel.x, yVelocity, horizVel.z);

            // ── Yaw toward movement direction ────────────────────────────────
            if (MoveInput.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(
                    new Vector3(MoveInput.x, 0f, MoveInput.z),
                    Vector3.up
                );
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRot,
                    ModConfig.Donut.TurnSpeed.Value * Time.fixedDeltaTime
                );
            }
        }

        private bool TryFindGroundBelow(Vector3 origin, float maxDist, out RaycastHit groundHit)
        {
            groundHit = default;
            int hitCount = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                _hitBuffer,
                maxDist,
                ItemHelper.GroundLayerMask,
                QueryTriggerInteraction.Ignore
            );

            float bestDist = float.MaxValue;
            bool found = false;
            int ceilingsSkipped = 0;

            for (int i = 0; i < hitCount; i++)
            {
                ref RaycastHit hit = ref _hitBuffer[i];
                if (hit.normal.y < MinGroundNormalY)
                {
                    ceilingsSkipped++;
                    continue;
                }

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    groundHit = hit;
                    found = true;
                }
            }

            if (ceilingsSkipped > 0 && !_loggedCeiling)
            {
                IssaPluginPlugin.Log.LogInfo(
                    $"[{LogTag}] Ceiling detected: skipped {ceilingsSkipped} surface(s). "
                    + (found
                        ? $"Following ground at y={groundHit.point.y:F1}."
                        : "No ground found — holding altitude.")
                );
                _loggedCeiling = true;
            }

            return found;
        }
    }
}
