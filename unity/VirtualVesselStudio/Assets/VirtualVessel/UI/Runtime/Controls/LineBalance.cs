using UnityEngine;
using UnityEngine.UIElements;

namespace VirtualVessel.UI.Controls
{
    /// <summary>
    /// Keeps wrapped text from leaving a character or two alone on its last line (ui-guidelines.md, user's
    /// remark, 2026-12-30): after each layout it narrows the text just enough (<see cref="TextBalance.Pretty"/>),
    /// and lets it out again when its text or the room around it changes. Text that does not wrap, or keeps
    /// line breaks of its own, is left alone. Attached to the project's text elements by <see cref="QuietText"/>.
    /// </summary>
    internal sealed class LineBalance
    {
        private readonly TextElement _text;

        // The width of the parent when the text was narrowed; NaN while it is not.
        private float _parentWidth = float.NaN;

        // The parent watched while the text is narrowed: its own size no longer changes when the room grows.
        private VisualElement _parent;

        private LineBalance(TextElement text)
        {
            _text = text;
        }

        public static void Attach(TextElement text)
        {
            var balance = new LineBalance(text);
            text.RegisterCallback<GeometryChangedEvent>(balance.OnGeometryChanged);
            text.RegisterCallback<ChangeEvent<string>>(_ => balance.Release());
            text.RegisterCallback<DetachFromPanelEvent>(_ => balance.Release());
        }

        private bool Narrowed => !float.IsNaN(_parentWidth);

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            if (Narrowed)
            {
                ReleaseIfRoomChanged();
                return;
            }

            string text = _text.text;
            float width = _text.contentRect.width;
            if (_text.panel == null || _text.resolvedStyle.whiteSpace != WhiteSpace.Normal || string.IsNullOrEmpty(text) || text.IndexOf('\n') >= 0 || float.IsNaN(width) || width <= 1f)
            {
                return;
            }

            float line = Measure("あ", 0f, VisualElement.MeasureMode.Undefined).y;
            float oneLine = Measure(text, 0f, VisualElement.MeasureMode.Undefined).x;
            float narrowed = TextBalance.Pretty(w => Measure(text, w, VisualElement.MeasureMode.AtMost).y, oneLine, width, line);
            if (narrowed < width - 1f)
            {
                _parentWidth = ParentWidth();
                _parent = _text.hierarchy.parent;
                _parent?.RegisterCallback<GeometryChangedEvent>(OnParentGeometryChanged);
                _text.style.maxWidth = Mathf.Ceil(narrowed) + 1f + _text.resolvedStyle.paddingLeft + _text.resolvedStyle.paddingRight;
            }
        }

        private void OnParentGeometryChanged(GeometryChangedEvent evt)
        {
            ReleaseIfRoomChanged();
        }

        // The room changed: measured again from the whole width after the next layout.
        private void ReleaseIfRoomChanged()
        {
            if (Mathf.Abs(ParentWidth() - _parentWidth) > 0.5f)
            {
                Release();
            }
        }

        private void Release()
        {
            if (Narrowed)
            {
                _parent?.UnregisterCallback<GeometryChangedEvent>(OnParentGeometryChanged);
                _parent = null;
                _parentWidth = float.NaN;
                _text.style.maxWidth = StyleKeyword.Null;
            }
        }

        private float ParentWidth()
        {
            return _text.hierarchy.parent != null ? _text.hierarchy.parent.contentRect.width : float.NaN;
        }

        private Vector2 Measure(string text, float width, VisualElement.MeasureMode mode)
        {
            return _text.MeasureTextSize(text, width, mode, 0f, VisualElement.MeasureMode.Undefined);
        }
    }
}
