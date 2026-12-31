using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Theme;
using VirtualVessel.UI.Tooltips;

namespace VirtualVessel.UI.Controls
{
    /// <summary>
    /// One option of a <see cref="SelectField"/>: either a string table key, or text that is data and
    /// not translated, such as a device name.
    /// </summary>
    public readonly struct SelectChoice
    {
        private SelectChoice(string id, string textKey, string text)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            TextKey = textKey;
            Text = text;
        }

        public string Id { get; }

        public string TextKey { get; }

        public string Text { get; }

        public static SelectChoice FromKey(string id, string textKey)
        {
            return new SelectChoice(id, textKey ?? throw new ArgumentNullException(nameof(textKey)), null);
        }

        /// <summary>For names that come from data, such as an audio device; they are shown as they are.</summary>
        public static SelectChoice FromText(string id, string text)
        {
            return new SelectChoice(id, null, text ?? string.Empty);
        }

        /// <summary>The text to show. Pure.</summary>
        public string Resolve(ILocalizer localizer)
        {
            return TextKey == null ? Text : KeyedText.Resolve(localizer, TextKey);
        }
    }

    /// <summary>
    /// A dropdown with its label (components.md 3.6). The value is the id of the chosen option.
    /// The list opens on the nearest themed root so that it sits above other parts.
    /// </summary>
    [UxmlElement]
    public partial class SelectField : VisualElement, INotifyValueChanged<string>, ITooltipSource
    {
        public const string UssClass = "vv-select";

        public const string MenuClass = UssClass + "__menu";

        public const string OptionClass = UssClass + "__option";

        public const string HighlightClass = OptionClass + "--highlight";

        public const string ListClass = UssClass + "__list";

        // Keeps an open list off the window's edge, as the popup menu does.
        private const float MenuEdgeMargin = 8f;

        // The space between the field and its list.
        private const float MenuGap = 4f;

        private readonly KeyedText _label;
        private readonly VisualElement _box;
        private readonly Label _current;
        private readonly VisualElement _sizer;
        private float? _boxMinHeight;
        private readonly List<SelectChoice> _choices = new List<SelectChoice>();
        private VisualElement _menu;
        private ScrollView _list;
        private EventCallback<PointerDownEvent> _outsideClick;
        private Action<LocaleInfo> _onLocaleChanged;
        private ILocalizer _menuLocalizer;
        private int _highlight = -1;
        private string _value;

        public SelectField()
        {
            AddToClassList(UssClass);
            Label label = QuietText.Of(new Label());
            label.AddToClassList(UssClass + "__label");
            label.AddToClassList("vv-text-caption");
            Add(label);

            _box = new VisualElement();
            _box.AddToClassList(UssClass + "__box");
            // Choices can be data, such as device names or users' descriptions; never parse them as rich text.
            // Not balanced: the field is as wide as its longest choice, so a choice wraps only when the row is
            // too narrow for it, and narrowing it then would keep it wrapped (user's remark, 2026-12-30).
            _current = QuietText.Of(new Label { enableRichText = false }, balanced: false);
            _current.AddToClassList(UssClass + "__current");
            _current.AddToClassList("vv-text-body");

            // Every choice, invisible and zero-high, under the current text: the field is as wide as its
            // longest choice whatever is selected, so it does not jump, and the list opens no wider.
            var text = new VisualElement();
            text.AddToClassList(UssClass + "__text");
            _sizer = new VisualElement { pickingMode = PickingMode.Ignore };
            _sizer.AddToClassList(UssClass + "__sizer");
            text.Add(_current);
            text.Add(_sizer);
            var chevron = new Icon(IconName.ChevronDown);
            chevron.AddToClassList(UssClass + "__chevron");
            _box.Add(text);
            _box.Add(chevron);
            Add(_box);
            FocusRing.Attach(_box);

            // UI Toolkit keeps the box one line high when the field is narrower than its longest choice, so wrapped
            // text ran out of it (measured 2026-12-29: the text 21px high for three lines at 150px, and the box kept
            // its height even with the text's minimum set). Once the width is known, the height the text needs is
            // measured and kept as the box's minimum.
            _current.RegisterCallback<GeometryChangedEvent>(_ => FitCurrentHeight());

            _label = new KeyedText(this, value =>
            {
                label.text = value;
                label.style.display = string.IsNullOrEmpty(value) ? DisplayStyle.None : DisplayStyle.Flex;
            });

            // The current text follows the language like any keyed text.
            PanelLifetime.WhileAttached(this, services =>
            {
                RefreshCurrent();
                ILocalizer localizer = services?.Localizer;
                if (localizer == null)
                {
                    return DisposeAction.None;
                }

                Action<LocaleInfo> onChanged = _ => RefreshCurrent();
                localizer.LocaleChanged += onChanged;
                return new DisposeAction(() => localizer.LocaleChanged -= onChanged);
            });

            _box.RegisterCallback<ClickEvent>(_ => Toggle());
            _box.RegisterCallback<NavigationSubmitEvent>(_ =>
            {
                if (_menu != null && _highlight >= 0)
                {
                    Choose(_highlight);
                }
                else
                {
                    Toggle();
                }
            });
            _box.RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
            _box.RegisterCallback<NavigationCancelEvent>(_ => Close());
            RegisterCallback<DetachFromPanelEvent>(_ => Close());
        }

        [UxmlAttribute("label-key")]
        public string LabelKey
        {
            get => _label.Key;
            set => _label.Key = value;
        }

        [UxmlAttribute("tooltip-key")]
        public string TooltipKey { get; set; }

        string ITooltipSource.CurrentTooltipKey => TooltipKey;

        string ITooltipSource.Shortcut => null;

        /// <summary>Options given as text keys, comma-separated; each key is also the option id.</summary>
        [UxmlAttribute("choice-keys")]
        public string ChoiceKeys
        {
            get => string.Join(",", ChoiceIds());
            set
            {
                var choices = new List<SelectChoice>();
                foreach (string key in Segmented.SplitKeys(value))
                {
                    choices.Add(SelectChoice.FromKey(key, key));
                }

                SetChoices(choices);
            }
        }

        public IReadOnlyList<SelectChoice> Choices => _choices;

        public bool IsOpen => _menu != null;

        [UxmlAttribute("value")]
        public string value
        {
            get => _value;
            set
            {
                if (string.Equals(_value, value, StringComparison.Ordinal))
                {
                    return;
                }

                using (ChangeEvent<string> evt = ChangeEvent<string>.GetPooled(_value, value))
                {
                    evt.target = this;
                    SetValueWithoutNotify(value);
                    SendEvent(evt);
                }
            }
        }

        public string DisplayedText => _current.text;

        /// <summary>The index of <paramref name="id"/>, or -1. Pure.</summary>
        public static int IndexOf(IReadOnlyList<SelectChoice> choices, string id)
        {
            for (int i = 0; i < choices.Count; i++)
            {
                if (string.Equals(choices[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Moves the highlight by <paramref name="step"/>, stopping at the ends. Pure.</summary>
        public static int MoveHighlight(int current, int step, int count)
        {
            if (count == 0)
            {
                return -1;
            }

            return Mathf.Clamp(current < 0 ? (step > 0 ? 0 : count - 1) : current + step, 0, count - 1);
        }

        public void SetChoices(IEnumerable<SelectChoice> choices)
        {
            Close();
            _choices.Clear();
            if (choices != null)
            {
                _choices.AddRange(choices);
            }

            RefreshCurrent();
        }

        public void SetValueWithoutNotify(string newValue)
        {
            _value = newValue;
            RefreshCurrent();
        }

        public void Open()
        {
            if (_menu != null || !enabledInHierarchy || _choices.Count == 0 || panel == null)
            {
                return;
            }

            VisualElement host = MenuHost();
            _menuLocalizer = UiServices.Find(this)?.Localizer;
            _menu = new VisualElement();
            _menu.AddToClassList(MenuClass);

            // The options scroll when the window has no room for all of them.
            _list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _list.AddToClassList(ListClass);
            _menu.Add(_list);
            for (int i = 0; i < _choices.Count; i++)
            {
                int index = i;
                var option = new Label(_choices[i].Resolve(_menuLocalizer)) { enableRichText = false };
                option.AddToClassList(OptionClass);
                option.AddToClassList("vv-text-body");
                option.EnableInClassList(OptionClass + "--selected", string.Equals(_choices[i].Id, _value, StringComparison.Ordinal));
                option.RegisterCallback<PointerDownEvent>(evt =>
                {
                    Choose(index);
                    evt.StopPropagation();
                });
                option.RegisterCallback<PointerEnterEvent>(_ => Highlight(index));
                _list.Add(option);
            }

            // Below the field, as wide as it; above it when there is no room below; on the roomier side,
            // scrolling, when neither has room; and shifted left when it would pass the right edge of the
            // window.
            Rect field = host.WorldToLocal(_box.worldBound);
            _menu.style.left = field.xMin;
            _menu.style.minWidth = field.width;
            _menu.style.top = field.yMax + MenuGap;
            host.Add(_menu);
            // Placed again whenever the list or its options change size: the options are measured a frame
            // after the list, and a list held to the height they first had would never grow back.
            EventCallback<GeometryChangedEvent> place = _ =>
            {
                // Before the options are measured there is nothing to place by.
                if (_menu == null || _list.contentContainer.layout.height <= 0f)
                {
                    return;
                }

                // The height the list wants: all options, plus the frame around them.
                float frame = _menu.layout.height - _list.layout.height;
                float wanted = _list.contentContainer.layout.height + frame;
                (float top, float height) = MenuPlacement(field, wanted, host.layout.height, MenuGap, MenuEdgeMargin);
                _menu.style.top = top;
                _menu.style.maxHeight = height;
                _menu.style.left = MenuLeft(field, _menu.layout.width, host.layout.width, MenuEdgeMargin);
                ShowHighlight();
            };
            _menu.RegisterCallback(place);
            _list.contentContainer.RegisterCallback(place);

            _highlight = IndexOf(_choices, _value);
            Highlight(_highlight);
            _outsideClick = evt =>
            {
                if (evt.target is VisualElement target && !_menu.Contains(target) && !_box.Contains(target))
                {
                    Close();
                }
            };
            host.RegisterCallback(_outsideClick, TrickleDown.TrickleDown);

            // A language change while open would leave stale text; close instead.
            if (_menuLocalizer != null)
            {
                _onLocaleChanged = _ => Close();
                _menuLocalizer.LocaleChanged += _onLocaleChanged;
            }
        }

        /// <summary>
        /// Where a list <paramref name="wanted"/> high opens by <paramref name="field"/>, and the most it may
        /// be: below the field when it fits there, else above it when it fits there, else on the side with
        /// more room, as high as that room, where it scrolls. Pure.
        /// </summary>
        public static (float Top, float MaxHeight) MenuPlacement(Rect field, float wanted, float hostHeight, float gap, float margin)
        {
            float below = Mathf.Max(0f, hostHeight - margin - (field.yMax + gap));
            float above = Mathf.Max(0f, field.yMin - gap - margin);
            if (wanted <= below || below >= above)
            {
                return (field.yMax + gap, below);
            }

            float height = Mathf.Min(wanted, above);
            return (field.yMin - gap - height, above);
        }

        /// <summary>
        /// The left edge of a list <paramref name="menuWidth"/> wide under <paramref name="field"/>: at the
        /// field, or right-aligned with it when that would pass the window's edge, never past the left. Pure.
        /// </summary>
        public static float MenuLeft(Rect field, float menuWidth, float hostWidth, float margin)
        {
            float left = field.xMin + menuWidth > hostWidth - margin ? field.xMax - menuWidth : field.xMin;
            return Mathf.Max(margin, Mathf.Min(left, hostWidth - margin - menuWidth));
        }

        public void Close()
        {
            if (_menu == null)
            {
                return;
            }

            VisualElement host = _menu.hierarchy.parent;
            host?.UnregisterCallback(_outsideClick, TrickleDown.TrickleDown);
            if (_menuLocalizer != null && _onLocaleChanged != null)
            {
                _menuLocalizer.LocaleChanged -= _onLocaleChanged;
            }

            _menu.RemoveFromHierarchy();
            _menu = null;
            _list = null;
            _outsideClick = null;
            _onLocaleChanged = null;
            _menuLocalizer = null;
            _highlight = -1;
        }

        /// <summary>Chooses the option at <paramref name="index"/> and closes the list.</summary>
        public void Choose(int index)
        {
            if (index >= 0 && index < _choices.Count)
            {
                value = _choices[index].Id;
            }

            Close();
            _box.Focus();
        }

        private IEnumerable<string> ChoiceIds()
        {
            foreach (SelectChoice choice in _choices)
            {
                yield return choice.Id;
            }
        }

        private void Toggle()
        {
            if (_menu == null)
            {
                Open();
            }
            else
            {
                Close();
            }
        }

        private void OnNavigationMove(NavigationMoveEvent evt)
        {
            int step = evt.direction == NavigationMoveEvent.Direction.Down ? 1
                : evt.direction == NavigationMoveEvent.Direction.Up ? -1
                : 0;
            if (step == 0)
            {
                return;
            }

            if (_menu == null)
            {
                // Without the list open, up and down change the value directly.
                int next = MoveHighlight(IndexOf(_choices, _value), step, _choices.Count);
                if (next >= 0)
                {
                    value = _choices[next].Id;
                }
            }
            else
            {
                Highlight(MoveHighlight(_highlight, step, _choices.Count));
            }

            evt.StopPropagation();

            // StopPropagation alone leaves Unity's arrow-key focus navigation running, which would move
            // focus to the next row while the value changes.
            focusController?.IgnoreEvent(evt);
        }

        private void Highlight(int index)
        {
            _highlight = index;
            if (_menu == null)
            {
                return;
            }

            for (int i = 0; i < _list.childCount; i++)
            {
                _list[i].EnableInClassList(HighlightClass, i == index);
            }

            ShowHighlight();
        }

        // Scrolls the highlighted option into view, so the keyboard never moves to an option out of sight.
        private void ShowHighlight()
        {
            if (_list != null && _highlight >= 0 && _highlight < _list.childCount)
            {
                _list.ScrollTo(_list[_highlight]);
            }
        }

        /// <summary>
        /// The box's minimum height for text <paramref name="textHeight"/> high: the text and the box's padding and
        /// borders, never below the style's own minimum. Pure.
        /// </summary>
        public static float FittedHeight(float textHeight, float padding, float styleMinimum)
        {
            return float.IsNaN(textHeight) ? styleMinimum : Mathf.Max(styleMinimum, textHeight + padding);
        }

        private void FitCurrentHeight()
        {
            float width = _current.contentRect.width;
            if (float.IsNaN(width) || width <= 0f)
            {
                return;
            }

            IResolvedStyle box = _box.resolvedStyle;
            _boxMinHeight ??= box.minHeight.value;
            float textHeight = _current.MeasureTextSize(_current.text, width, MeasureMode.Exactly, 0f, MeasureMode.Undefined).y;
            IResolvedStyle current = _current.resolvedStyle;
            float padding = box.paddingTop + box.paddingBottom + box.borderTopWidth + box.borderBottomWidth
                + current.paddingTop + current.paddingBottom + current.marginTop + current.marginBottom;
            float fitted = FittedHeight(textHeight, padding, _boxMinHeight.Value);
            if (Mathf.Abs(fitted - box.minHeight.value) >= 0.5f)
            {
                _box.style.minHeight = fitted;
            }
        }

        private void RefreshCurrent()
        {
            ILocalizer localizer = UiServices.Find(this)?.Localizer;
            int index = IndexOf(_choices, _value);
            _current.text = index < 0 ? string.Empty : _choices[index].Resolve(localizer);
            FitCurrentHeight();

            // Rebuilt with the current texts, so the width follows the language too.
            _sizer.Clear();
            foreach (SelectChoice choice in _choices)
            {
                var sizing = new Label(choice.Resolve(localizer)) { enableRichText = false };
                sizing.AddToClassList(UssClass + "__current");
                sizing.AddToClassList("vv-text-body");
                _sizer.Add(sizing);
            }
        }

        private VisualElement MenuHost()
        {
            for (VisualElement current = this; current != null; current = current.hierarchy.parent)
            {
                if (current.ClassListContains(ThemeService.RootClass))
                {
                    return current;
                }
            }

            return panel.visualTree;
        }
    }
}
