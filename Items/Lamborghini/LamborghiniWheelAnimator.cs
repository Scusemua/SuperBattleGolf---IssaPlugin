using System.Collections.Generic;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal class LamborghiniWheelAnimator : MonoBehaviour
    {
        private Rigidbody _rb;
        private Transform _cartTransform;

        private readonly List<Transform> _wheelTransforms = new List<Transform>();
        private float _pitch;

        private const float WheelRadius = 0.35f;

        public void Initialize(GolfCartMovement movement, GameObject lamboModel)
        {
            _rb = movement.GetComponent<Rigidbody>();
            _cartTransform = movement.transform;

            foreach (Transform child in lamboModel.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.ToLowerInvariant().Contains("wheel")) continue;
                if (child.GetComponent<MeshRenderer>() == null
                    && child.GetComponent<MeshFilter>() == null)
                    continue;

                _wheelTransforms.Add(child);
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] WheelAnimator: found {_wheelTransforms.Count} wheel meshes"
            );
        }

        private void Update()
        {
            if (_rb == null || _wheelTransforms.Count == 0 || _cartTransform == null) return;

            float forwardSpeed = Vector3.Dot(_rb.linearVelocity, _cartTransform.forward);
            float degreesPerSecond = (forwardSpeed / WheelRadius) * Mathf.Rad2Deg;
            _pitch += degreesPerSecond * Time.deltaTime;

            foreach (var wheel in _wheelTransforms)
            {
                if (wheel == null) continue;
                wheel.localRotation = Quaternion.AngleAxis(_pitch, Vector3.right);
            }
        }
    }
}
