using System;
using UnityEngine;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>A quad on the flat video layer that shows a texture at a placement (Stage detailed design 6.2).</summary>
    internal sealed class StreamQuad : IDisposable
    {
        private static readonly int s_mainTex = Shader.PropertyToID("_MainTex");
        private static readonly int s_mainTexScaleOffset = Shader.PropertyToID("_MainTex_ST");

        private readonly GameObject _object;
        private readonly MeshRenderer _renderer;
        private readonly Material _material;

        public StreamQuad(string id, IStreamScreenLayer layer, Mesh mesh, Shader shader)
        {
            _object = new GameObject("StreamScreen " + id) { layer = layer.Layer };
            _object.transform.SetParent(layer.Root, false);
            _object.AddComponent<MeshFilter>().sharedMesh = mesh;
            _renderer = _object.AddComponent<MeshRenderer>();
            _material = new Material(shader) { name = "StreamScreen " + id };
            _renderer.sharedMaterial = _material;
        }

        public Transform Transform => _object.transform;

        public Vector4 TextureScaleOffset => _material.GetVector(s_mainTexScaleOffset);

        public bool Shown
        {
            get => _renderer.enabled;
            set => _renderer.enabled = value;
        }

        public void Place(FrameLayout layout)
        {
            (Vector3 position, Vector3 scale) = ScreenPlacementMath.Quad(layout.Placement, layout.Order);
            _object.transform.localPosition = position;
            _object.transform.localScale = scale;
            _material.SetVector(s_mainTexScaleOffset, ScreenPlacementMath.TextureScaleOffset(layout.Crop, layout.FlipHorizontal));
        }

        public void SetTexture(Texture texture)
        {
            _material.SetTexture(s_mainTex, texture);
        }

        /// <summary>Sets one of the shader's own values.</summary>
        public void SetValue(int property, float value)
        {
            _material.SetFloat(property, value);
        }

        public void Dispose()
        {
            StageObjects.Destroy(_object);
            StageObjects.Destroy(_material);
        }
    }
}
