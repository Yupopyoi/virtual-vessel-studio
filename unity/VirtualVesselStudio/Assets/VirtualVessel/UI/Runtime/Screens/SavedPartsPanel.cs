using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The parts registered for every project, each put on the stream with one press (docs/&lt;lang&gt;/ui/screens/stream-screen.md
    /// 4.2). Not shown while there are none.
    /// </summary>
    public sealed class SavedPartsPanel : VisualElement
    {
        public const string UssClass = "vv-saved-parts";
        public const string TitleClass = UssClass + "__title";
        public const string RowClass = UssClass + "__row";
        public const string NameClass = UssClass + "__name";
        public const string ButtonsClass = UssClass + "__buttons";

        private readonly List<Row> _rows = new List<Row>();
        private readonly VisualElement _list = new VisualElement();
        private readonly HashSet<string> _shown = new HashSet<string>();
        private bool _canAdd = true;
        private string _open;

        public SavedPartsPanel(IReadOnlyObservable<IReadOnlyList<SavedPart>> saved)
        {
            if (saved == null)
            {
                throw new ArgumentNullException(nameof(saved));
            }

            AddToClassList(UssClass);
            var title = new VisualElement();
            title.AddToClassList(TitleClass);
            title.Add(Ui.Text(StreamPartsStrings.Saved, "vv-text-body"));
            title.Add(new HelpHint(StreamPartsStrings.SavedHelp));
            Add(title);
            Add(_list);
            PanelLifetime.WhileAttached(this, _ =>
            {
                Show(saved.Value);
                return saved.Subscribe(Show);
            });
        }

        /// <summary>One is to be put on the stream.</summary>
        public event Action<SavedPart> AddPressed;

        /// <summary>One is to be taken off the stream.</summary>
        public event Action<SavedPart> HidePressed;

        /// <summary>The settings of one are to be opened, or closed while they are open.</summary>
        public event Action<SavedPart> SettingsPressed;

        public event Action<SavedPart> DeletePressed;

        public IReadOnlyList<Row> Rows => _rows;

        /// <param name="shown">The registrations on the stream now, which can be taken off it.</param>
        /// <param name="canAdd">False while no part can be added, such as at the limit.</param>
        public void SetShown(IEnumerable<string> shown, bool canAdd)
        {
            _shown.Clear();
            _shown.UnionWith(shown);
            _canAdd = canAdd;
            foreach (Row row in _rows)
            {
                row.Show(_shown.Contains(row.Item.Id), canAdd);
            }
        }

        /// <param name="id">The registration whose settings show; null for none.</param>
        public void SetOpen(string id)
        {
            _open = id;
            foreach (Row row in _rows)
            {
                row.ShowOpen(row.Item.Id == id);
            }
        }

        private void Show(IReadOnlyList<SavedPart> items)
        {
            // Changing a part changes its registration with every key typed; the rows show only the names.
            if (items.Select(item => (item.Id, item.Name)).SequenceEqual(_rows.Select(row => (row.Item.Id, row.Item.Name))))
            {
                style.display = items.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                return;
            }

            _rows.Clear();
            _list.Clear();
            foreach (SavedPart item in items)
            {
                var row = new Row(item);
                row.Show(_shown.Contains(item.Id), _canAdd);
                row.ShowOpen(item.Id == _open);
                row.SettingsButton.clicked += () => SettingsPressed?.Invoke(item);
                row.ShowButton.clicked += () => (row.Shown ? HidePressed : AddPressed)?.Invoke(item);
                row.DeleteButton.clicked += () => DeletePressed?.Invoke(item);
                _rows.Add(row);
                _list.Add(row.Root);
            }

            style.display = items.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public sealed class Row
        {
            internal Row(SavedPart item)
            {
                Item = item;
                Root = new VisualElement();
                Root.AddToClassList(RowClass);
                Label name = item.Name.Length > 0
                    ? QuietText.Of(new Label(item.Name) { tooltip = item.Name })
                    : Ui.Text(StreamPartsStrings.KindName(item.Part.Kind));
                name.AddToClassList(NameClass);
                name.AddToClassList("vv-text-body");
                Root.Add(name);
                var buttons = new VisualElement();
                buttons.AddToClassList(ButtonsClass);
                Root.Add(buttons);
                SettingsButton = Ui.Button(StreamPartsStrings.SavedSettings);
                buttons.Add(SettingsButton);
                ShowButton = Ui.Button(StreamPartsStrings.SavedAdd).WithTooltip(StreamPartsStrings.SavedAddTip);
                buttons.Add(ShowButton);
                DeleteButton = Ui.Button(StreamPartsStrings.SavedDelete);
                buttons.Add(DeleteButton);
            }

            public SavedPart Item { get; }

            public VisualElement Root { get; }

            /// <summary>Opens and closes its settings; only while it is on the stream, where the changes can be seen.</summary>
            public ActionButton SettingsButton { get; }

            /// <summary>Puts it on the stream, or takes it off while it is there.</summary>
            public ActionButton ShowButton { get; }

            public bool Shown { get; private set; }

            public ActionButton DeleteButton { get; }

            internal void Show(bool shown, bool canAdd)
            {
                Shown = shown;
                ShowButton.TextKey = shown ? StreamPartsStrings.SavedHide : StreamPartsStrings.SavedAdd;
                ShowButton.TooltipKey = shown ? StreamPartsStrings.RemoveTip : StreamPartsStrings.SavedAddTip;
                ShowButton.SetEnabled(shown || canAdd);
                SettingsButton.SetEnabled(shown);
            }

            internal void ShowOpen(bool open)
            {
                SettingsButton.TextKey = open ? StreamPartsStrings.SavedSettingsClose : StreamPartsStrings.SavedSettings;
                SettingsButton.TooltipKey = open ? StreamPartsStrings.SavedSettingsCloseTip : StreamPartsStrings.SavedSettingsTip;
            }
        }
    }
}
