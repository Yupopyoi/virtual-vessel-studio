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

        private readonly List<Row> _rows = new List<Row>();
        private readonly VisualElement _list = new VisualElement();
        private bool _canAdd = true;

        public SavedPartsPanel(IReadOnlyObservable<IReadOnlyList<SavedPart>> saved)
        {
            if (saved == null)
            {
                throw new ArgumentNullException(nameof(saved));
            }

            AddToClassList(UssClass);
            Add(Ui.Text(StreamPartsStrings.Saved, TitleClass, "vv-text-body"));
            Add(_list);
            PanelLifetime.WhileAttached(this, _ =>
            {
                Show(saved.Value);
                return saved.Subscribe(Show);
            });
        }

        /// <summary>One is to be put on the stream.</summary>
        public event Action<SavedPart> AddPressed;

        public event Action<SavedPart> DeletePressed;

        public IReadOnlyList<Row> Rows => _rows;

        /// <summary>False while no part can be added, such as at the limit.</summary>
        public void SetCanAdd(bool canAdd)
        {
            _canAdd = canAdd;
            foreach (Row row in _rows)
            {
                row.AddButton.SetEnabled(canAdd);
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
                row.AddButton.SetEnabled(_canAdd);
                row.AddButton.clicked += () => AddPressed?.Invoke(item);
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
                AddButton = Ui.Button(StreamPartsStrings.SavedAdd).WithTooltip(StreamPartsStrings.SavedAddTip);
                Root.Add(AddButton);
                DeleteButton = Ui.Button(StreamPartsStrings.SavedDelete);
                Root.Add(DeleteButton);
            }

            public SavedPart Item { get; }

            public VisualElement Root { get; }

            public ActionButton AddButton { get; }

            public ActionButton DeleteButton { get; }
        }
    }
}
