using System;
using UnityEngine;
using VirtualVessel.Core.Geometry;
using VirtualVessel.Video;

namespace VirtualVessel.Stage
{
    /// <summary>The quad over the whole stream that shows a transition, in front of everything else.</summary>
    internal sealed class TransitionScreen : ITransitionScreen, IDisposable
    {
        private static readonly int s_opacity = Shader.PropertyToID("_Opacity");
        private static readonly int s_solid = Shader.PropertyToID("_Solid");

        private readonly StreamQuad _quad;
        private readonly Func<double> _aspect;
        private int _order;

        /// <param name="aspect">The stream's width over its height.</param>
        public TransitionScreen(IStreamScreenLayer layer, Mesh mesh, Shader shader, Func<double> aspect)
        {
            _aspect = aspect ?? throw new ArgumentNullException(nameof(aspect));
            _quad = new StreamQuad("transition", layer, mesh, shader) { Shown = false };
        }

        public bool Shown => _quad.Shown;

        /// <summary>The order it is drawn at, which must be in front of everything else's.</summary>
        public int Order
        {
            get => _order;
            set
            {
                if (value != _order)
                {
                    _order = value;
                    Place();
                }
            }
        }

        private Texture Texture { get; set; }

        public void Show(Texture texture, float opacity, bool solid)
        {
            if (texture != Texture)
            {
                Texture = texture;
                _quad.SetTexture(texture);
                Place();
            }

            _quad.SetValue(s_opacity, opacity);
            _quad.SetValue(s_solid, solid ? 1f : 0f);
            _quad.Shown = true;
        }

        public void Hide()
        {
            _quad.Shown = false;
            _quad.SetTexture(null);
            Texture = null;
        }

        public void Dispose()
        {
            _quad.Dispose();
        }

        private void Place()
        {
            double aspect = Texture != null ? (double)Texture.width / Texture.height : 0;
            _quad.Place(new FrameLayout(NormalizedRect.Full, TransitionRules.CoveringCrop(aspect, _aspect()), order: _order));
        }
    }
}
