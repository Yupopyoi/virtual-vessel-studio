using System;
using UnityEngine;
using VirtualVessel.Core.Geometry;

namespace VirtualVessel.Stage
{
    /// <summary>What a part shows on its quad: a design drawn again as it changes, or a picture (stream parts detailed design 5).</summary>
    internal interface IPartLook : IDisposable
    {
        /// <summary>Raised with a texture that was not shown before.</summary>
        event Action<Texture> TextureChanged;

        /// <summary>Null until there is something to show.</summary>
        Texture Texture { get; }

        /// <summary>Its size on a 1920 wide stream; null while it is not known.</summary>
        (double Width, double Height)? Size { get; }

        /// <summary>Whether a drawing is under way.</summary>
        bool Drawing { get; }

        /// <summary>Draws it again if it would look different from its last drawing.</summary>
        /// <returns>False when it could not be drawn.</returns>
        bool Refresh(StreamPart part, FrameLayout layout, DateTimeOffset now, StreamLiveState live);

        /// <summary>Once a frame: finishes a drawing under way, and moves what moves by itself.</summary>
        /// <param name="seconds">Since the last time.</param>
        void Tick(double seconds);
    }

    /// <summary>The look of a clock, an elapsed time, or a telop: its design with what it says now.</summary>
    internal sealed class DesignLook : IPartLook
    {
        private readonly (int Width, int Height) _stream;
        private PartDesign _design;
        private string _signature;
        private (int, int, float) _pixels;
        private bool _flow;
        private int _flowSpeed;

        public DesignLook(PartDesign design, PartRenderer renderer, (int Width, int Height) stream)
        {
            _design = design;
            Renderer = renderer;
            _stream = stream;
        }

        public event Action<Texture> TextureChanged
        {
            add => Renderer.TextureChanged += value;
            remove => Renderer.TextureChanged -= value;
        }

        public Texture Texture => Renderer.Texture;

        public (double Width, double Height)? Size => _design.Size;

        public bool Drawing => Renderer.Drawing;

        /// <summary>With the part's colors; another one is drawn at the next refresh.</summary>
        public PartDesign Design
        {
            get => _design;
            set
            {
                if (value != _design)
                {
                    _design = value;
                    _signature = null;
                }
            }
        }

        internal PartRenderer Renderer { get; }

        public bool Refresh(StreamPart part, FrameLayout layout, DateTimeOffset now, StreamLiveState live)
        {
            _flowSpeed = part.FlowSpeed;
            if (layout.Hidden)
            {
                Renderer.Stop();
                _signature = null;
                return true;
            }

            PartValues values = PartContent.Values(part, now, live.Elapsed);
            string signature = PartContent.Signature(_design, values, live.Live);
            (int Width, int Height, float Scale) pixels = StreamPartRules.PixelsFor(layout, _design, _stream, StreamPartService.LongestDrawing);
            bool flow = part.Kind == StreamPartKind.Telop && part.TextMode == PartTextMode.Flow;
            if (signature == _signature && pixels == _pixels && flow == _flow)
            {
                return true;
            }

            // Remembered even when it fails, so that a drawing that cannot be made is not tried every second.
            _signature = signature;
            _pixels = pixels;
            _flow = flow;
            return Renderer.Draw(_design, values, live.Live, flow, pixels);
        }

        public void Tick(double seconds)
        {
            Renderer.Flow(_flowSpeed * seconds);
            Renderer.Tick();
        }

        public void Dispose()
        {
            Renderer.Dispose();
        }
    }

    /// <summary>The look of a picture part. Empty until its file is read, and when it cannot be.</summary>
    internal sealed class PictureLook : IPartLook
    {
        public const string ShaderPath = "StreamPicture";

        private RenderTexture _texture;
        private (double, double)? _size;

        public event Action<Texture> TextureChanged;

        public Texture Texture => _texture;

        public (double Width, double Height)? Size => _size;

        public bool Drawing => false;

        internal bool Disposed { get; private set; }

        /// <summary>
        /// Shows <paramref name="picture"/>, which it destroys: what is kept is a copy with its colors multiplied by their
        /// opacity, as the parts are laid over the stream, and no larger than a part is ever drawn.
        /// </summary>
        public void Show(Texture2D picture, Shader premultiply)
        {
            (int width, int height) = StreamPartRules.WithinLongest(picture.width, picture.height, StreamPartService.LongestDrawing);

            // Mipmaps keep it smooth when it is shown small.
            _texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = picture.name,
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            _size = (picture.width, picture.height);
            var material = new Material(premultiply);
            RenderTexture active = RenderTexture.active;
            bool write = GL.sRGBWrite;
            GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Graphics.Blit(picture, _texture, material);
            GL.sRGBWrite = write;
            RenderTexture.active = active;
            StageObjects.Destroy(material);
            StageObjects.Destroy(picture);
            TextureChanged?.Invoke(_texture);
        }

        public bool Refresh(StreamPart part, FrameLayout layout, DateTimeOffset now, StreamLiveState live)
        {
            return true;
        }

        public void Tick(double seconds)
        {
        }

        public void Dispose()
        {
            Disposed = true;
            if (_texture != null)
            {
                _texture.Release();
                StageObjects.Destroy(_texture);
                _texture = null;
            }
        }
    }
}
