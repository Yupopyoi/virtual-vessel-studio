using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.Stage;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Tooltips;

namespace VirtualVessel.UI.Screens
{
    /// <summary>A color as a button that opens the <see cref="ColorPicker"/> (components.md 3.30; the user's request, 2026-12-30).</summary>
    public sealed class ColorSwatchButton : Button, ITooltipSource
    {
        public const string UssClass = "vv-color-swatch-button";

        private Color _color = Color.white;

        public ColorSwatchButton()
        {
            RemoveFromClassList(ussClassName);
            AddToClassList(LightingCard.SwatchClass);
            AddToClassList(UssClass);
            FocusRing.Attach(this);
            clicked += Toggle;
            RegisterCallback<DetachFromPanelEvent>(_ => Picker?.Close());
        }

        /// <summary>Raised with the code of a color chosen in the picker, at each step of a drag.</summary>
        public event Action<string> Changed;

        string ITooltipSource.CurrentTooltipKey => ColorInputStrings.PickTip;

        string ITooltipSource.Shortcut => null;

        /// <summary>The open picker; null when closed.</summary>
        public ColorPicker Picker { get; private set; }

        /// <summary>Shows a color, in the open picker too, without raising <see cref="Changed"/>.</summary>
        public void Show(Color color)
        {
            _color = color;
            style.backgroundColor = color;
            Picker?.Show(color);
        }

        private void Toggle()
        {
            if (Picker != null)
            {
                Picker.Close();
                return;
            }

            Picker = ColorPicker.Open(this, _color, code => Changed?.Invoke(code), () =>
            {
                Picker = null;
                Focus();
            });
        }
    }

    /// <summary>
    /// Colors to choose from, an area for how vivid and bright the color is, and a bar for its hue (components.md 3.30).
    /// It opens beside its button on the nearest themed root, and closes on Esc or on a press outside it.
    /// </summary>
    public sealed class ColorPicker : VisualElement
    {
        public const string UssClass = "vv-color-picker";
        public const string PresetClass = UssClass + "__preset";

        // Colors a user would start from, not the application's own look: neutrals, then around the hues, pale and strong.
        private static readonly string[] s_presets =
        {
            "#FFFFFF", "#C9C9D2", "#7C7A88", "#3A3745", "#14121C", "#000000", "#8A5A3C", "#F2E3C9",
            "#FFB3C7", "#FFC9A3", "#FFE58F", "#B5E8B0", "#A6E3E9", "#A9C8FF", "#CDB7FF", "#F5B8E8",
            "#E5395B", "#F07A1F", "#E8B500", "#3FA34D", "#189AA8", "#2F6FE4", "#7B4BE0", "#C93FB1",
        };

        private const int AreaTexture = 48;
        private const int HueTexture = 180;
        private const float KeyStep = 0.02f;
        private const float Margin = 8f;

        private readonly VisualElement _owner;
        private readonly Action<string> _changed;
        private readonly VisualElement _areaThumb;
        private readonly VisualElement _hueThumb;
        private readonly Texture2D _areaPicture;
        private readonly Texture2D _huePicture;
        private Action _closed;
        private VisualElement _root;

        // Kept beside the code: a gray has no hue, and dragging through it must not lose the one chosen.
        private Vector3 _hsv;
        private string _code;

        private ColorPicker(VisualElement owner, Action<string> changed, Action closed)
        {
            _owner = owner;
            _changed = changed;
            _closed = closed;
            AddToClassList(UssClass);
            style.position = Position.Absolute;
            Presets = s_presets.Select(Preset).ToArray();
            var presets = new VisualElement();
            presets.AddToClassList(UssClass + "__presets");
            foreach (Button preset in Presets)
            {
                presets.Add(preset);
            }

            Add(presets);

            _areaPicture = Picture(AreaTexture, AreaTexture);
            Area = Surface("__area", _areaPicture, out _areaThumb, (x, y) => Choose(new Vector3(_hsv.x, x, 1f - y)), (dx, dy) => Choose(new Vector3(_hsv.x, _hsv.y + dx, _hsv.z - dy)));
            _huePicture = Picture(HueTexture, 1);
            _huePicture.SetPixels32(HuePixels(HueTexture));
            _huePicture.Apply();
            Hue = Surface("__hue", _huePicture, out _hueThumb, (x, _) => Choose(new Vector3(x, _hsv.y, _hsv.z)), (dx, _) => Choose(new Vector3(_hsv.x + dx, _hsv.y, _hsv.z)));

            RegisterCallback<GeometryChangedEvent>(_ => Reposition());
            RegisterCallback<NavigationCancelEvent>(CloseOn);
            RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    CloseOn(evt);
                }
            });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                UnityEngine.Object.Destroy(_areaPicture);
                UnityEngine.Object.Destroy(_huePicture);
            });
        }

        public IReadOnlyList<Button> Presets { get; }

        /// <summary>How vivid the color is from left to right, and how bright from bottom to top.</summary>
        public VisualElement Area { get; }

        public VisualElement Hue { get; }

        /// <summary>Opens a picker beside <paramref name="owner"/>, starting from <paramref name="color"/>.</summary>
        /// <param name="closed">Runs once when it closes.</param>
        public static ColorPicker Open(VisualElement owner, Color color, Action<string> changed, Action closed)
        {
            VisualElement root = ThemedRoot.Of(owner);
            var picker = new ColorPicker(owner, changed, closed) { _root = root };
            picker.Set(ToHsv(color), StageLightColors.ToCode(color), hueChanged: true);
            root.Add(picker);
            root.RegisterCallback<PointerDownEvent>(picker.OnRootPointerDown, TrickleDown.TrickleDown);

            // After the event that opened it: a pointer press focuses its target when it finishes.
            picker.schedule.Execute(picker.Area.Focus);
            return picker;
        }

        /// <summary>Shows a color set elsewhere, such as by the sliders behind.</summary>
        public void Show(Color color)
        {
            string code = StageLightColors.ToCode(color);
            if (code != _code)
            {
                Set(ToHsv(color), code, hueChanged: true);
            }
        }

        public void Close()
        {
            if (_root == null)
            {
                return;
            }

            _root.UnregisterCallback<PointerDownEvent>(OnRootPointerDown, TrickleDown.TrickleDown);
            _root = null;
            RemoveFromHierarchy();
            Action closed = _closed;
            _closed = null;
            closed?.Invoke();
        }

        /// <summary>
        /// The top-left corner for a panel of <paramref name="size"/> next to <paramref name="anchor"/>: below it, above it
        /// without room below, and always inside <paramref name="bounds"/>. Pure.
        /// </summary>
        public static Vector2 Place(Rect anchor, Vector2 size, Rect bounds, float margin)
        {
            float below = anchor.yMax + margin;
            float above = anchor.yMin - margin - size.y;
            float y = below + size.y <= bounds.yMax - margin || above < bounds.yMin + margin ? below : above;
            return new Vector2(
                Mathf.Max(bounds.xMin + margin, Mathf.Min(anchor.xMin, bounds.xMax - margin - size.x)),
                Mathf.Max(bounds.yMin + margin, Mathf.Min(y, bounds.yMax - margin - size.y)));
        }

        /// <summary>Hue, saturation, and value, each from 0 to 1. Pure.</summary>
        public static Vector3 ToHsv(Color color)
        {
            Color.RGBToHSV(color, out float h, out float s, out float v);
            return new Vector3(h, s, v);
        }

        /// <summary>The area's picture for a hue: white to the hue from left to right, black at the bottom. Pure.</summary>
        internal static Color32[] AreaPixels(float hue, int size)
        {
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.HSVToRGB(hue, (i % size) / (size - 1f), (i / size) / (size - 1f));
            }

            return pixels;
        }

        private static Color32[] HuePixels(int width)
        {
            return Enumerable.Range(0, width).Select(x => (Color32)Color.HSVToRGB(x / (width - 1f), 1f, 1f)).ToArray();
        }

        private static Texture2D Picture(int width, int height)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "ColorPicker", wrapMode = TextureWrapMode.Clamp };
        }

        private Button Preset(string code)
        {
            var preset = new Button(() => _changed(code)) { userData = code };
            preset.RemoveFromClassList(Button.ussClassName);
            preset.AddToClassList(PresetClass);
            FocusRing.Attach(preset);
            StageLightColors.TryParse(code, out Color color);
            preset.style.backgroundColor = color;
            return preset;
        }

        // A picture to press or drag on, or move over with the arrow keys; positions run from 0 to 1 from the top left.
        private VisualElement Surface(string name, Texture2D picture, out VisualElement thumb, Action<float, float> press, Action<float, float> move)
        {
            var surface = new VisualElement();
            surface.AddToClassList(UssClass + name);
            surface.style.backgroundImage = picture;
            thumb = new VisualElement { pickingMode = PickingMode.Ignore };
            thumb.AddToClassList(UssClass + "__thumb");
            surface.Add(thumb);
            FocusRing.Attach(surface);
            surface.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0)
                {
                    surface.CapturePointer(evt.pointerId);
                    Press(evt.localPosition);
                    evt.StopPropagation();
                }
            });
            surface.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (surface.HasPointerCapture(evt.pointerId))
                {
                    Press(evt.localPosition);
                }
            });
            surface.RegisterCallback<PointerUpEvent>(evt => surface.ReleasePointer(evt.pointerId));
            surface.RegisterCallback<NavigationMoveEvent>(evt =>
            {
                // The screen's down is positive, as the pointer's. Tab goes on to the next control.
                Vector2 step = evt.direction switch
                {
                    NavigationMoveEvent.Direction.Left => new Vector2(-KeyStep, 0),
                    NavigationMoveEvent.Direction.Right => new Vector2(KeyStep, 0),
                    NavigationMoveEvent.Direction.Up => new Vector2(0, -KeyStep),
                    NavigationMoveEvent.Direction.Down => new Vector2(0, KeyStep),
                    _ => Vector2.zero,
                };
                if (step != Vector2.zero)
                {
                    move(step.x, step.y);
                    evt.StopPropagation();
                    focusController?.IgnoreEvent(evt);
                }
            });
            Add(surface);
            return surface;

            void Press(Vector2 at)
            {
                Rect room = surface.contentRect;
                press(Mathf.Clamp01(at.x / Mathf.Max(1f, room.width)), Mathf.Clamp01(at.y / Mathf.Max(1f, room.height)));
            }
        }

        private void Choose(Vector3 hsv)
        {
            var next = new Vector3(Mathf.Clamp01(hsv.x), Mathf.Clamp01(hsv.y), Mathf.Clamp01(hsv.z));
            string code = StageLightColors.ToCode(Color.HSVToRGB(next.x, next.y, next.z));
            bool changed = code != _code;
            Set(next, code, hueChanged: next.x != _hsv.x);
            if (changed)
            {
                _changed(code);
            }
        }

        private void Set(Vector3 hsv, string code, bool hueChanged)
        {
            _hsv = hsv;
            _code = code;
            if (hueChanged)
            {
                _areaPicture.SetPixels32(AreaPixels(hsv.x, AreaTexture));
                _areaPicture.Apply();
            }

            _areaThumb.style.left = Length.Percent(hsv.y * 100f);
            _areaThumb.style.top = Length.Percent((1f - hsv.z) * 100f);
            _hueThumb.style.left = Length.Percent(hsv.x * 100f);
            _hueThumb.style.top = Length.Percent(50f);
        }

        private void CloseOn(EventBase evt)
        {
            Close();
            evt.StopPropagation();
        }

        private void OnRootPointerDown(PointerDownEvent evt)
        {
            // The button closes it itself: closed here already, the same press would open it again.
            if (!(evt.target is VisualElement target) || !(Contains(target) || target == _owner || _owner.Contains(target)))
            {
                Close();
            }
        }

        private void Reposition()
        {
            if (_root == null || float.IsNaN(layout.width))
            {
                return;
            }

            Vector2 position = Place(_root.WorldToLocal(_owner.worldBound), layout.size, new Rect(Vector2.zero, _root.layout.size), Margin);
            style.left = position.x;
            style.top = position.y;
        }
    }
}
