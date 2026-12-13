using System.Collections.Generic;
using UnityEngine;

namespace IssaPlugin.Items
{
    internal class LamborghiniWheelAnimator : MonoBehaviour
    {
        private Rigidbody _rb;
        private Transform _cartTransform;

        private readonly List<Transform> _pivots = new List<Transform>();
        private float _pitch;

        private const float WheelRadius = 0.35f;

        public void Initialize(GolfCartMovement movement, GameObject lamboModel)
        {
            _rb = movement.GetComponent<Rigidbody>();
            _cartTransform = movement.transform;

            var wheels = new List<Transform>();

            foreach (Transform child in lamboModel.GetComponentsInChildren<Transform>(true))
            {
                if (!child.name.ToLowerInvariant().Contains("wheel")) continue;

                if (child.GetComponent<MeshRenderer>() != null)
                {
                    wheels.Add(child);
                }
                else if (child.GetComponent<SkinnedMeshRenderer>() is SkinnedMeshRenderer smr)
                {
                    ConvertSkinnedToStatic(child, smr);
                    wheels.Add(child);
                }
            }

            foreach (var wheel in wheels)
            {
                var mf = wheel.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                // The mesh center in world space — this is where the wheel visually is.
                Vector3 meshCenter = wheel.TransformPoint(mf.sharedMesh.bounds.center);

                var pivot = new GameObject($"WheelPivot_{wheel.name}").transform;
                pivot.SetParent(wheel.parent, false);
                pivot.position = meshCenter;
                pivot.rotation = wheel.parent.rotation;

                wheel.SetParent(pivot, true);

                _pivots.Add(pivot);

                IssaPluginPlugin.Log.LogInfo(
                    $"[Lamborghini] WheelAnimator: pivot for '{wheel.name}' at {meshCenter}"
                );
            }

            IssaPluginPlugin.Log.LogInfo(
                $"[Lamborghini] WheelAnimator: created {_pivots.Count} wheel pivots"
            );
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
            if (_rb == null || _pivots.Count == 0 || _cartTransform == null) return;

            float forwardSpeed = Vector3.Dot(_rb.linearVelocity, _cartTransform.forward);
            float degreesPerSecond = (forwardSpeed / WheelRadius) * Mathf.Rad2Deg;
            _pitch += degreesPerSecond * Time.deltaTime;

            Quaternion baseOrientation = Quaternion.LookRotation(
                _cartTransform.forward, _cartTransform.up
            );
            Quaternion spin = Quaternion.AngleAxis(_pitch, _cartTransform.right);

            foreach (var pivot in _pivots)
            {
                if (pivot == null) continue;
                pivot.rotation = spin * baseOrientation;
            }
        }
    }
}
