using Mirror;
using UnityEngine;

namespace IssaPlugin.Items
{
    /// Attached server-side to a Rocket when a player fires the rocket launcher
    /// while locked onto a custom item. Steers the rocket toward the item
    /// Transform each FixedUpdate using the same RotateTowards logic the base
    /// game uses for player-to-player homing.
    ///
    /// Mirrors the rocket's velocity direction only — speed is preserved.
    /// Destroyed automatically when the rocket's GameObject is destroyed.
    /// Used by: AC-130, Stealth Bomber, Donut, Bear, Harrier.
    public class RocketHomingBehaviour : MonoBehaviour
    {
        /// The item Transform to home toward. Set immediately after AddComponent.
        public Transform Target;

        /// Proximity-fuse distance in metres. When the rocket closes to within
        /// this range it detonates even if no collision occurs (the target may
        /// have no physics collider). Set by the caller after AddComponent;
        /// defaults to ModConfig.AC130.RocketProximityFuse when left at -1.
        public float ProximityFuse = -1f;

        private Rigidbody _rb;
        private float _timeSinceStart;

        private void Start()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null)
                IssaPluginPlugin.Log.LogWarning("[RocketHomingBehaviour] No Rigidbody on rocket.");

            if (ProximityFuse < 0f)
                ProximityFuse = ModConfig.AC130.RocketProximityFuse.Value;
        }

        private void FixedUpdate()
        {
            if (!NetworkServer.active)
                return;
            if (_rb == null || Target == null)
                return;

            Vector3 toTarget = Target.position - _rb.worldCenterOfMass;
            float distToTarget = toTarget.magnitude;

            // The custom item may not have a physics collider,
            // in which case the rocket never collides with it.
            // Detonate via proximity fuse when close enough.
            if (distToTarget <= ProximityFuse)
            {
                var rocket = GetComponent<Rocket>();
                if (rocket != null)
                    PredatorMissileItem.ServerExplode(rocket);
                return;
            }

            if (distToTarget < 0.01f)
                return;

            _timeSinceStart += Time.fixedDeltaTime;

            // Match the base game's homing ramp-up: Rocket.ApplyHoming scales
            // turn rate by Min(1, timeSince / RocketPostLaunchFullHomingTime)
            // so rockets don't snap to target immediately after launch.
            float rampFactor = Mathf.Min(
                1f,
                _timeSinceStart / GameManager.ItemSettings.RocketPostLaunchFullHomingTime
            );

            float maxRadiansDelta =
                rampFactor
                * GameManager.ItemSettings.RocketMaxVelocityRotationPerSecond
                * Time.fixedDeltaTime
                * Mathf.Deg2Rad;

            _rb.linearVelocity = Vector3.RotateTowards(
                _rb.linearVelocity,
                toTarget.normalized * _rb.linearVelocity.magnitude,
                maxRadiansDelta,
                0f
            );
        }
    }
}
