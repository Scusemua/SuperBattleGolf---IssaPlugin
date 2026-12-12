using System.Collections.Generic;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal class LamborghiniWheelAnimator : MonoBehaviour
    {
        private Rigidbody _rb;
        private Transform _cartTransform;

        private readonly List<Transform> _wheels = new List<Transform>();
        private readonly List<Quaternion> _originalRotations = new List<Quaternion>();
        private float _pitch;
        private float _diagTimer = 3f;
        private bool _diagLogged;

        private const float WheelRadius = 0.35f;

        public void Initialize(GolfCartMovement movement, GameObject lamboModel)
        {
            _rb = movement.GetComponent<Rigidbody>();
            _cartTransform = movement.transform;

            foreach (Transform child in lamboModel.GetComponentsInChildren<Transform>(true))
            {
                if (child.childCount > 0) continue;
                if (!child.name.ToLowerInvariant().Contains("wheel")) continue;
                if (child.GetComponent<MeshRenderer>() == null
                    && child.GetComponent<MeshFilter>() == null
                    && child.GetComponent<SkinnedMeshRenderer>() == null)
                    continue;

                _wheels.Add(child);
                _originalRotations.Add(child.localRotation);
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] WheelAnimator: found {_wheels.Count} wheel meshes, "
                + $"rb={(_rb != null ? "yes" : "null")}"
            );
            for (int i = 0; i < _wheels.Count; i++)
            {
                var w = _wheels[i];
                IssaPluginPlugin.Log.LogInfo(
                    $"  [{i}] '{w.name}' localRot={_originalRotations[i].eulerAngles} "
                    + $"localPos={w.localPosition} worldPos={w.position}"
                );
            }
        }

        private void Update()
        {
            if (_rb == null || _wheels.Count == 0 || _cartTransform == null) return;

            float forwardSpeed = Vector3.Dot(
                _rb.linearVelocity, _cartTransform.forward
            );

            float degreesPerSecond = (forwardSpeed / WheelRadius) * Mathf.Rad2Deg;
            _pitch += degreesPerSecond * Time.deltaTime;

            Quaternion spin = Quaternion.Euler(_pitch, 0f, 0f);

            for (int i = 0; i < _wheels.Count; i++)
            {
                if (_wheels[i] == null) continue;
                _wheels[i].localRotation = _originalRotations[i] * spin;
            }

            if (!_diagLogged)
            {
                _diagTimer -= Time.deltaTime;
                if (_diagTimer <= 0f)
                {
                    _diagLogged = true;
                    IssaPluginPlugin.Log.LogInfo(
                        $"[Lamborghini] WheelAnimator diag: speed={forwardSpeed:F2}, "
                        + $"deg/s={degreesPerSecond:F1}, pitch={_pitch:F1}, "
                        + $"wheel0 localRot={(_wheels.Count > 0 && _wheels[0] != null ? _wheels[0].localRotation.eulerAngles.ToString() : "null")}"
                    );
                }
            }
        }
    }
}
