using UnityEngine.UIElements;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// A break between two groups of Cards in a column: an icon, what the Cards under it are about, and a line across
    /// the rest of the column (docs/&lt;lang&gt;/ui/screens/stream-screen.md 2).
    /// </summary>
    public sealed class SectionDivider : VisualElement
    {
        public const string UssClass = "vv-section-divider";
        public const string IconClass = UssClass + "__icon";
        public const string LineClass = UssClass + "__line";

        private readonly KeyedText _text;

        public SectionDivider(IconName iconName, string key = null)
        {
            AddToClassList(UssClass);
            var icon = new Icon(iconName);
            icon.AddToClassList(IconClass);
            Add(icon);
            Label = QuietText.Of(new Label());
            Label.AddToClassList("vv-text-body");
            Label.AddToClassList("vv-bold");
            Add(Label);
            var line = new VisualElement();
            line.AddToClassList(LineClass);
            Add(line);
            _text = new KeyedText(Label, value => Label.text = value) { Key = key };
        }

        public Label Label { get; }

        /// <summary>Changes what it says, with the values the text takes.</summary>
        public void SetText(string key, params (string, object)[] args)
        {
            _text.Args = args;
            _text.Key = key;
        }
    }
}
