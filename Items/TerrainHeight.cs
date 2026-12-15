using UnityEngine;

namespace IssaPlugin.Items
{
    /// <summary>
    /// Shared ground-height sampling for airborne items.
    ///
    /// Any item that hovers or flies at a configured altitude needs that altitude
    /// measured from the terrain, not from the world origin. Assuming y = 0 works on
    /// flat maps but puts the object underground on maps whose terrain sits well above
    /// the origin — the ice maps especially, where the Harrier was spawning inside hills.
    ///
    /// Corrections are offered at three levels, matching the flight shapes items use:
    ///   • <see cref="TrySample"/> / <see cref="GroundHeightAt"/> / <see cref="AboveGround"/>
    ///     — ground height at a single point.
    ///   • <see cref="ClearPath"/> — height that clears terrain along a whole flight path,
    ///     for items that fly level between two points and would otherwise clip a ridge
    ///     between them even when the endpoints themselves are clear.
    ///   • <see cref="HighestGroundOnRing"/> — ground height clearing a circular orbit,
    ///     which is flown entirely at a radius away from its centre.
    ///
    /// All of these correct at spawn time only. An item that holds a fixed height for its
    /// whole session can still end up too low if play moves to higher ground; continuous
    /// correction is DonutFlyBehaviour's per-frame terrain follow, not this class.
    ///
    /// Ceiling handling: on maps with a roof, a naive downward ray from high above hits
    /// the ceiling instead of the floor. TrySample uses RaycastNonAlloc and filters by
    /// surface normal — only upward-facing surfaces (normal.y ≥ 0.45) count as ground.
    /// This matches the threshold OrbBomberBehaviour.IsChaseGround already uses.
    /// </summary>
    public static class TerrainHeight
    {
        private const string LogTag = "TerrainHeight";

        /// <summary>
        /// Height above the probe point that ground rays start from.
        ///
        /// This is a genuine trade-off. Too small and a probe taken near ground level —
        /// beside a player on a slope, say — starts inside the hillside, so the ray
        /// travels away from the surface and reports no ground at all. Too large and
        /// overhead geometry (bridges, tunnel roofs) gets mistaken for ground and pushes
        /// the item far too high.
        ///
        /// 50 units clears any hill a probe is likely to start inside while staying well
        /// under normal overhead clearance. Callers probing from cruising altitude are
        /// already above terrain, so the lift costs them nothing.
        /// </summary>
        private const float ProbeStartOffset = 50f;

        /// <summary>
        /// Maximum distance a ground probe ray travels before giving up. Generous
        /// enough to reach the ground from an item's cruising altitude.
        /// </summary>
        private const float ProbeMaxDistance = 2100f;

        /// <summary>
        /// Number of samples taken along each leg of a path in <see cref="ClearPath"/>.
        /// Enough to catch a ridge without making a summon noticeably expensive.
        /// </summary>
        private const int SamplesPerLeg = 8;

        /// <summary>
        /// Minimum upward component of a hit's surface normal for it to count as
        /// ground rather than a ceiling or wall. 0.45 ≈ 63° from vertical, matching
        /// OrbBomberBehaviour.IsChaseGround.
        /// </summary>
        private const float MinGroundNormalY = 0.45f;

        private static readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

        private static bool _loggedCeilingThisSession;

        /// <summary>
        /// Casts a ray downward from <paramref name="position"/> and reports the y
        /// coordinate of the nearest upward-facing ground surface hit.
        ///
        /// Uses RaycastNonAlloc and filters by surface normal so that ceilings and
        /// roofs (downward-facing geometry) are skipped. Among qualifying hits, the
        /// nearest to the ray origin wins.
        ///
        /// Uses ItemHelper.GroundLayerMask, which matches the game's own
        /// OrbitalLaserHeightSnappingMask layers (Default, Terrain, Terrain additions,
        /// Interactables, Environment).
        ///
        /// Returns false when nothing is hit. That is an ordinary outcome, not an error:
        /// probes taken along a fly-in path routinely fall outside the terrain's bounds.
        ///
        /// Because the ray starts <see cref="ProbeStartOffset"/> above the point, the
        /// surface it finds may sit above the point itself. That is intended — callers
        /// want the height of the ground in that column, not only what is strictly below
        /// them — but it does mean a returned height can exceed position.y.
        /// </summary>
        public static bool TrySample(Vector3 position, out float groundY)
        {
            Vector3 origin = new Vector3(
                position.x,
                position.y + ProbeStartOffset,
                position.z
            );

            int hitCount = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                _hitBuffer,
                ProbeMaxDistance,
                ItemHelper.GroundLayerMask,
                QueryTriggerInteraction.Ignore
            );

            float bestDist = float.MaxValue;
            bool found = false;
            groundY = 0f;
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
                    groundY = hit.point.y;
                    found = true;
                }
            }

            if (ceilingsSkipped > 0)
            {
                if (!_loggedCeilingThisSession)
                {
                    IssaPluginPlugin.Log.LogInfo(
                        $"[{LogTag}] Ceiling detected: skipped {ceilingsSkipped} downward-facing surface(s) "
                        + $"at ({position.x:F0}, {position.y:F0}, {position.z:F0}). "
                        + (found ? $"Ground found at y={groundY:F1}." : "No ground found after filtering.")
                    );
                    _loggedCeilingThisSession = true;
                }
            }

            if (hitCount >= _hitBuffer.Length)
            {
                IssaPluginPlugin.Log.LogWarning(
                    $"[{LogTag}] Hit buffer full ({_hitBuffer.Length}) at ({position.x:F0}, {position.z:F0}). "
                    + "Ground result may be inaccurate — some hits were dropped."
                );
            }

            return found;
        }

        /// <summary>
        /// Resets per-session state so ceiling detection logs again on the next map.
        /// Called from Plugin.OnMatchStateChanged at hole transitions.
        /// </summary>
        public static void ResetSession()
        {
            _loggedCeilingThisSession = false;
        }

        /// <summary>
        /// Ground height beneath <paramref name="position"/>, or
        /// <paramref name="fallbackY"/> when no ground is found there.
        /// </summary>
        public static float GroundHeightAt(Vector3 position, float fallbackY)
        {
            return TrySample(position, out float groundY) ? groundY : fallbackY;
        }

        /// <summary>
        /// Returns <paramref name="position"/> with its y set to
        /// <paramref name="altitude"/> above the ground beneath it. If no ground is
        /// found, the point's existing y is used as the base — a far better estimate
        /// than the world origin.
        /// </summary>
        public static Vector3 AboveGround(Vector3 position, float altitude)
        {
            float baseY = GroundHeightAt(position, position.y);
            float resultY = baseY + altitude;
            IssaPluginPlugin.Log.LogDebug(
                $"[{LogTag}] AboveGround({position.x:F0},{position.y:F0},{position.z:F0}) "
                + $"groundY={baseY:F1} + alt={altitude:F0} → y={resultY:F1}"
            );
            position.y = resultY;
            return position;
        }

        /// <summary>
        /// Returns the y coordinate at which level flight along
        /// <paramref name="start"/> → <paramref name="via"/> → <paramref name="end"/>
        /// stays <paramref name="altitude"/> above the highest terrain anywhere on that
        /// path.
        ///
        /// Correcting only the destination is not enough: an item that approaches from
        /// far off-map at a fixed height can fly straight through a ridge while both its
        /// spawn point and its hover point are perfectly clear.
        /// </summary>
        public static float ClearPath(Vector3 start, Vector3 via, Vector3 end, float altitude)
        {
            // Seed with the ground under the waypoint itself, so a path entirely off the
            // terrain still produces a sensible height.
            float highestGround = GroundHeightAt(via, via.y - altitude);

            // Samples that hit nothing are skipped — they are off the edge of the
            // terrain, so there is no ground there to clear.
            for (int i = 1; i <= SamplesPerLeg; i++)
            {
                float t = i / (float)SamplesPerLeg;

                if (TrySample(Vector3.Lerp(start, via, t), out float inboundY))
                    highestGround = Mathf.Max(highestGround, inboundY);

                if (TrySample(Vector3.Lerp(via, end, t), out float outboundY))
                    highestGround = Mathf.Max(highestGround, outboundY);
            }

            float result = highestGround + altitude;
            IssaPluginPlugin.Log.LogDebug(
                $"[{LogTag}] ClearPath via=({via.x:F0},{via.z:F0}) "
                + $"highestGround={highestGround:F1} + alt={altitude:F0} → y={result:F1}"
            );
            return result;
        }

        /// <summary>
        /// Returns the highest ground height found anywhere on a circle of
        /// <paramref name="radius"/> around <paramref name="center"/>, including the
        /// centre itself.
        ///
        /// Sampling the ring matters as much as sampling the centre: an orbit is flown
        /// entirely at <paramref name="radius"/> away from the centre, so terrain under
        /// the centre says little about what the item actually flies over.
        ///
        /// This returns a *ground* height, not a flight height — callers add their own
        /// altitude. Orbit code typically stores a centre whose y is a base that altitude
        /// is added to later, and returning the base directly avoids adding altitude here
        /// only for the caller to subtract it straight back off.
        /// </summary>
        public static float HighestGroundOnRing(Vector3 center, float radius)
        {
            float highestGround = GroundHeightAt(center, center.y);

            // 12 samples puts one every 30° — dense enough to catch a ridge crossing
            // the ring without making the summon expensive.
            const int RingSamples = 12;
            for (int i = 0; i < RingSamples; i++)
            {
                float rad = (i / (float)RingSamples) * Mathf.PI * 2f;
                Vector3 point = new Vector3(
                    center.x + Mathf.Cos(rad) * radius,
                    center.y,
                    center.z + Mathf.Sin(rad) * radius
                );

                if (TrySample(point, out float ringY))
                    highestGround = Mathf.Max(highestGround, ringY);
            }

            IssaPluginPlugin.Log.LogDebug(
                $"[{LogTag}] HighestGroundOnRing center=({center.x:F0},{center.z:F0}) "
                + $"r={radius:F0} → highestGround={highestGround:F1}"
            );
            return highestGround;
        }
    }
}
