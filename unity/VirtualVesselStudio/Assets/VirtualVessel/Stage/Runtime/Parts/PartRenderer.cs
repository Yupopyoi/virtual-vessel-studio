using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// Draws a design into a texture of its own with UI Toolkit (stream parts detailed design 5). The panel stays while
    /// the part shows: making it for each drawing took up to 15 ms in the frame that drew, against about 0.1 ms a frame
    /// for leaving it (measured with three parts, 2026-12-30). Main thread only.
    /// </summary>
    internal sealed class PartRenderer : IDisposable
    {
        // The panel draws at the end of the frame it gets its elements in; the second frame is for text whose size
        // is fitted to a layout that is known only then.
        private const int DrawFrames = 2;

        private readonly PartAssets _assets;
        private readonly string _id;
        private GameObject _object;
        private UIDocument _document;
        private PanelSettings _panel;
        private RenderTexture _shown;
        private RenderTexture _target;
        private int _framesLeft;
        private (PartDesign Design, bool Live, bool Flow) _built;
        private FlowingText[] _flowing = Array.Empty<FlowingText>();

        public PartRenderer(string id, PartAssets assets)
        {
            _id = id;
            _assets = assets;
        }

        /// <summary>Raised with the texture when a drawing is ready in one that was not shown before.</summary>
        public event Action<Texture> TextureChanged;

        /// <summary>The last finished drawing; null before the first.</summary>
        public Texture Texture => _shown;

        /// <summary>Whether a drawing was started and is not finished.</summary>
        public bool Drawing => _framesLeft > 0;

        /// <summary>How many drawings were started; for tests.</summary>
        internal int Drawings { get; private set; }

        /// <summary>
        /// Starts a drawing, which <see cref="Tick"/> finishes. Another size draws into a new texture, and the earlier
        /// one shows until it is ready. Call it from the frame loop, not from an event of the user interface: the first
        /// drawing makes the panel, and one made while the panels update leaves the window black for a frame.
        /// </summary>
        /// <returns>False when the texture could not be made; the earlier drawing stays.</returns>
        public bool Draw(PartDesign design, PartValues values, bool live, bool flow, (int Width, int Height, float Scale) pixels)
        {
            RenderTexture target = _target != null && Fits(_target, pixels.Width, pixels.Height) ? _target
                : _shown != null && Fits(_shown, pixels.Width, pixels.Height) ? _shown
                : Create(pixels.Width, pixels.Height);
            if (target == null)
            {
                return false;
            }

            if (_target != null && _target != target && _target != _shown)
            {
                // Its drawing is no longer wanted: the size changed again meanwhile.
                _panel.targetTexture = null;
                Release(_target);
            }

            _target = target;
            if (_panel == null)
            {
                MakePanel();
            }

            _panel.targetTexture = target;
            _panel.scale = pixels.Scale;
            _document.panelSettings = _panel;
            _object.SetActive(true);
            if (_built == (design, live, flow))
            {
                PartElements.SetTexts(_document.rootVisualElement, values);
            }
            else
            {
                Build(design, values, live, flow);
            }

            _framesLeft = DrawFrames;
            Drawings++;
            return true;
        }

        /// <summary>Takes the panel away while the part does not show; the last drawing stays.</summary>
        public void Stop()
        {
            if (_object != null)
            {
                // Its elements go with it.
                _object.SetActive(false);
            }

            _built = default;
            _flowing = Array.Empty<FlowingText>();
        }

        /// <summary>Moves the flowing texts on by <paramref name="pixels"/> of the design; the panel draws them at the end of the frame.</summary>
        public void Flow(double pixels)
        {
            foreach (FlowingText text in _flowing)
            {
                text.Move(pixels);
            }
        }

        /// <summary>Once a frame, before anything is drawn.</summary>
        public void Tick()
        {
            // Counts the ends of frames gone by since the drawing started.
            if (_framesLeft == 0 || --_framesLeft > 0)
            {
                return;
            }

            RenderTexture before = _shown;
            _shown = _target;
            _target = null;
            if (before != _shown)
            {
                TextureChanged?.Invoke(_shown);
                Release(before);
            }
        }

        public void Dispose()
        {
            _framesLeft = 0;
            if (_panel != null)
            {
                _panel.targetTexture = null;
                StageObjects.Destroy(_object);
                StageObjects.Destroy(_panel);
            }

            if (_target != _shown)
            {
                Release(_target);
            }

            Release(_shown);
            _target = null;
            _shown = null;
        }

        private void MakePanel()
        {
            _panel = UnityEngine.Object.Instantiate(_assets.Panel);
            _panel.name = "StreamPart " + _id;

            // Not a screen of the application: without this it would take the pointer over its place on the window.
            _panel.SetScreenToPanelSpaceFunction(_ => new Vector2(float.NaN, float.NaN));
            _object = new GameObject("StreamPart " + _id);
            _object.SetActive(false);
            _document = _object.AddComponent<UIDocument>();
        }

        private void Build(PartDesign design, PartValues values, bool live, bool flow)
        {
            VisualElement root = _document.rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;
            root.style.flexGrow = 1;
            VisualElement content = PartElements.Build(design.Root, values, live, flow, _assets.FontFor);
            if (content != null)
            {
                content.style.width = Length.Percent(100);
                content.style.height = Length.Percent(100);
                root.Add(content);
            }

            _flowing = root.Query<FlowingText>().ToList().ToArray();
            _built = (design, live, flow);
        }

        private static bool Fits(RenderTexture texture, int width, int height)
        {
            return texture.width == width && texture.height == height;
        }

        private RenderTexture Create(int width, int height)
        {
            // Stencil as well as color: UI Toolkit clips rounded boxes with it.
            var texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "StreamPart " + _id };
            if (texture.Create())
            {
                return texture;
            }

            StageObjects.Destroy(texture);
            return null;
        }

        private static void Release(RenderTexture texture)
        {
            if (texture != null)
            {
                texture.Release();
                StageObjects.Destroy(texture);
            }
        }
    }
}
