using System.Collections.Generic;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal class LamborghiniWheelAnimator : MonoBehaviour
    {
        private Rigidbody _rb;
        private Transform _cartTransform;
        private GolfCartMovement _movement;

        private readonly List<Transform> _rearPivots = new List<Transform>();
        private readonly List<Transform> _frontPivots = new List<Transform>();
        private float _pitch;

        private const float WheelRadius = 0.35f;

        public void Initialize(GolfCartMovement movement, GameObject lamboModel)
        {
            _rb = movement.GetComponent<Rigidbody>();
            _cartTransform = movement.transform;
            _movement = movement;

            var wheels = new List<(Transform t, bool isFront)>();

            foreach (Transform child in lamboModel.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.ToLowerInvariant().Contains("wheel")) continue;

                if (child.GetComponent<MeshRenderer>() != null)
                {
                    wheels.Add((child, IsFrontWheel(child.name)));
                }
                else if (child.GetComponent<SkinnedMeshRenderer>() is SkinnedMeshRenderer smr)
                {
                    ConvertSkinnedToStatic(child, smr);
                    wheels.Add((child, IsFrontWheel(child.name)));
                }
            }

            foreach (var (wheel, isFront) in wheels)
            {
                var mf = wheel.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                Vector3 meshCenter = wheel.TransformPoint(mf.sharedMesh.bounds.center);

                var pivot = new GameObject($"WheelPivot_{wheel.name}").transform;
                pivot.SetParent(wheel.parent, false);
                pivot.position = meshCenter;
                pivot.rotation = wheel.parent.rotation;

                wheel.SetParent(pivot, true);

                if (isFront)
                    _frontPivots.Add(pivot);
                else
                    _rearPivots.Add(pivot);

                IssaPluginPlugin.Log.LogInfo(
                    $"[Lamborghini] WheelAnimator: {(isFront ? "front" : "rear")} pivot "
                    + $"for '{wheel.name}' at {meshCenter}"
                );
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] WheelAnimator: {_frontPivots.Count} front, "
                + $"{_rearPivots.Count} rear wheel pivots"
            );
        }

        // wheelfr.smd.012 = front right, .015 = front left
        // wheelfr.smd.013 = back right,  .014 = back left
        private static bool IsFrontWheel(string name)
        {
            return name.Contains(".012") || name.Contains(".015");
        }

        private static void ConvertSkinnedToStatic(Transform wheel, SkinnedMeshRenderer smr)
        {
            var bakedMesh = new Mesh();
            smr.BakeMesh(bakedMesh);

            var localToWorld = wheel.localToWorldMatrix;
            var rendererToWorld = Matrix4x4.TRS(
                wheel.position, wheel.rotation, Vector3.one
            );
            var correction = localToWorld.inverse * rendererToWorld;

            if (correction != Matrix4x4.identity)
            {
                var verts = bakedMesh.vertices;
                var norms = bakedMesh.normals;
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] = correction.MultiplyPoint3x4(verts[i]);
                    if (norms != null && i < norms.Length)
                        norms[i] = correction.MultiplyVector(norms[i]).normalized;
                }
                bakedMesh.vertices = verts;
                if (norms != null && norms.Length > 0)
                    bakedMesh.normals = norms;
                bakedMesh.RecalculateBounds();
            }

            var materials = smr.sharedMaterials;
            Object.DestroyImmediate(smr);

            var meshFilter = wheel.gameObject.AddComponent<MeshFilter>();
            var meshRenderer = wheel.gameObject.AddComponent<MeshRenderer>();
            meshFilter.sharedMesh = bakedMesh;
            meshRenderer.sharedMaterials = materials;
        }

        private void Update()
        {
            if (_rb == null || _cartTransform == null) return;
            if (_frontPivots.Count == 0 && _rearPivots.Count == 0) return;

            float forwardSpeed = Vector3.Dot(_rb.linearVelocity, _cartTransform.forward);
            float degreesPerSecond = (forwardSpeed / WheelRadius) * Mathf.Rad2Deg;
            _pitch += degreesPerSecond * Time.deltaTime;

            float steerAngle = 0f;
            if (_movement != null)
                steerAngle = _movement.SmoothedSteering * ModConfig.Lamborghini.MaxSteeringAngle.Value;

            Quaternion spin = Quaternion.AngleAxis(_pitch, _cartTransform.right);
            Quaternion baseOrientation = Quaternion.LookRotation(
                _cartTransform.forward, _cartTransform.up
            );

            Quaternion rearRot = spin * baseOrientation;

            Quaternion steer = Quaternion.AngleAxis(steerAngle, _cartTransform.up);
            Quaternion frontRot = steer * rearRot;

            foreach (var pivot in _rearPivots)
            {
                if (pivot == null) continue;
                pivot.rotation = rearRot;
            }

            foreach (var pivot in _frontPivots)
            {
                if (pivot == null) continue;
                pivot.rotation = frontRot;
            }
        }
    }
}
