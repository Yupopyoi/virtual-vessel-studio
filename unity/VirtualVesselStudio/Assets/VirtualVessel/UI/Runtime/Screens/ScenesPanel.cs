using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine.UIElements;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Dialogs;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Shortcuts;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The scenes at the top of the stream screen editor's column (docs/&lt;lang&gt;/ui/screens/stream-screen.md 6), as
    /// everything under them belongs to one: going to one and adding one, a Card with what is set for the one shown
    /// (<see cref="Settings"/>), and the heading of what is on it. The last two show only while there are several.
    /// </summary>
    public sealed class ScenesPanel : VisualElement
    {
        public const string UssClass = "vv-scenes";
        public const string RowClass = UssClass + "__row";
        public const string ContentsClass = UssClass + "__contents";
        public const string ContentsIconClass = ContentsClass + "-icon";
        public const string ContentsLineClass = ContentsClass + "-line";
        public const string CardClass = "vv-scenes-card";
        public const string SettingsClass = UssClass + "__settings";
        public const string OrderClass = UssClass + "__order";
        public const string OrderTitleClass = OrderClass + "-title";
        public const string ShortcutClass = UssClass + "__shortcut";

        // How often it is looked at whether another app has the keys.
        private const long RefusedIntervalMs = 500;

        private readonly IStageScenes _scenes;
        private readonly IStageTransitions _transitions;
        private readonly IGlobalShortcuts _keys;
        private readonly KeyedText _contents;
        private string _shownId;
        private bool _taken;

        /// <param name="transitions">What a scene can come with; null leaves that choice out.</param>
        /// <param name="keys">The keys that work from any app; null leaves the scenes' shortcuts out.</param>
        public ScenesPanel(IStageScenes scenes, IStageTransitions transitions = null, IGlobalShortcuts keys = null)
        {
            _transitions = transitions;
            _keys = keys;
            _scenes = scenes ?? throw new ArgumentNullException(nameof(scenes));
            AddToClassList(UssClass);
            Card card = Ui.Card(SceneStrings.Title);
            Add(card);
            var row = new VisualElement();
            row.AddToClassList(RowClass);
            card.Add(row);
            Buttons = new SceneButtons(scenes);
            row.Add(Buttons);
            AddButton = Ui.Button(SceneStrings.Add).WithTooltip(SceneStrings.AddTip);
            AddButton.clicked += AddScene;
            row.Add(AddButton);

            // Closed until wanted, as it is set once and then in the way of the scene's contents.
            Settings = new Card(SceneStrings.Settings, collapsible: true) { Expanded = false };
            Settings.AddToClassList(CardClass);
            var settings = new VisualElement();
            settings.AddToClassList(SettingsClass);
            Settings.Add(settings);
            NameInput = Ui.TextField(SceneStrings.Name);
            NameInput.MaxLength = SceneRules.MaxNameLength;
            NameInput.RegisterValueChangedCallback(evt => Report("Naming a scene", _scenes.Rename(_scenes.Current.Value, evt.newValue)));
            settings.Add(NameInput);
            if (transitions != null)
            {
                TransitionChoice = Ui.Select(TransitionStrings.OfScene);
                TransitionChoice.TooltipKey = TransitionStrings.OfSceneTip;
                TransitionChoice.RegisterValueChangedCallback(evt => Report("Choosing a scene's transition", _scenes.SetTransition(_scenes.Current.Value, evt.newValue)));
                settings.Add(TransitionChoice);
                TransitionOfAllButton = Ui.Button(TransitionStrings.OfAll).WithTooltip(TransitionStrings.OfAllTip);
                TransitionOfAllButton.clicked += () => Report("Choosing every scene's transition", _scenes.SetTransitionOfAll(TransitionChoice.value));
                settings.Add(TransitionOfAllButton);
                PanelLifetime.WhileAttached(this, _ => transitions.Items.Subscribe(_ => Show()));
            }

            if (keys != null)
            {
                Shortcut = new ShortcutButton(null, keys, SceneStrings.ShortcutHelp);
                Shortcut.Chosen += ChooseShortcut;
                var shortcut = new VisualElement();
                shortcut.AddToClassList(ShortcutClass);
                shortcut.Add(Ui.Text(ShortcutStrings.Column, "vv-text-caption"));
                shortcut.Add(Shortcut);
                settings.Add(shortcut);
                ShortcutProblem = Ui.Chip(StatusKind.Warning, SceneStrings.ShortcutTaken);
                settings.Add(ShortcutProblem);
                PanelLifetime.WhileAttached(this, _ => new DisposeAction(schedule.Execute(ShowProblem).Every(RefusedIntervalMs).Pause));
            }

            settings.Add(Ui.Text(SceneStrings.Order, OrderTitleClass, "vv-text-caption"));
            var order = new VisualElement();
            order.AddToClassList(OrderClass);
            EarlierButton = Ui.Button(SceneStrings.Earlier);
            EarlierButton.clicked += () => Report("Moving a scene", _scenes.Move(_scenes.Current.Value, -1));
            order.Add(EarlierButton);
            LaterButton = Ui.Button(SceneStrings.Later);
            LaterButton.clicked += () => Report("Moving a scene", _scenes.Move(_scenes.Current.Value, 1));
            order.Add(LaterButton);
            settings.Add(order);
            DeleteButton = Ui.Button(SceneStrings.Delete, ButtonVariant.Danger);
            DeleteButton.clicked += () => _ = DeleteAsync();
            settings.Add(DeleteButton);
            Add(Settings);

            // A line across the column with the name on it: a break between the scenes and what is on one.
            Contents = new VisualElement();
            Contents.AddToClassList(ContentsClass);
            var icon = new Icon(IconName.StreamScreen);
            icon.AddToClassList(ContentsIconClass);
            Contents.Add(icon);
            ContentsLabel = QuietText.Of(new Label());
            ContentsLabel.AddToClassList("vv-text-body");
            ContentsLabel.AddToClassList("vv-bold");
            Contents.Add(ContentsLabel);
            var line = new VisualElement();
            line.AddToClassList(ContentsLineClass);
            Contents.Add(line);
            _contents = new KeyedText(ContentsLabel, value => ContentsLabel.text = value);
            Add(Contents);

            PanelLifetime.WhileAttached(this, _ =>
            {
                Show();
                return _scenes.Scenes.Subscribe(_ => Show());
            });
            PanelLifetime.WhileAttached(this, _ => _scenes.Current.Subscribe(_ => Show()));
        }

        /// <summary>What is set for the scene shown.</summary>
        public Card Settings { get; }

        /// <summary>The heading over what is on the scene shown, which the screen places under this.</summary>
        public VisualElement Contents { get; }

        public Label ContentsLabel { get; }

        public SceneButtons Buttons { get; }

        public ActionButton AddButton { get; }

        /// <summary>The name of the scene shown.</summary>
        public TextInput NameInput { get; }

        /// <summary>What the scene shown comes with; null without transitions.</summary>
        public SelectField TransitionChoice { get; }

        /// <summary>Gives every scene the transition of the one shown; null without transitions.</summary>
        public ActionButton TransitionOfAllButton { get; }

        /// <summary>The keys that go to the scene shown; null without them.</summary>
        public ShortcutButton Shortcut { get; }

        /// <summary>Why the keys chosen do nothing: another scene or another app has them.</summary>
        public StatusChip ShortcutProblem { get; }

        public ActionButton EarlierButton { get; }

        public ActionButton LaterButton { get; }

        public ActionButton DeleteButton { get; }

        /// <summary>A name for a new scene: the word with the first number no scene has, counting from the second. Pure.</summary>
        public static string NewName(string word, IEnumerable<string> taken)
        {
            var names = new HashSet<string>(taken);
            int number = 2;
            while (names.Contains(word + " " + number))
            {
                number++;
            }

            return word + " " + number;
        }

        private void AddScene()
        {
            string word = UiServices.Find(this)?.Localizer?.Get(SceneStrings.Title) ?? string.Empty;
            CrudResult added = _scenes.Add(NewName(word, _scenes.Scenes.Value.Select(scene => scene.Name))).WithoutValue;
            Report("Adding a scene", added);
            if (added.Ok)
            {
                // A new scene wants a name.
                Settings.Expanded = true;
            }
        }

        private void ChooseShortcut(string shortcut)
        {
            _taken = SceneShortcuts.IsTaken(_scenes.Scenes.Value, _scenes.Current.Value, shortcut);
            if (!_taken)
            {
                Report("Choosing a scene's shortcut", _scenes.SetShortcut(_scenes.Current.Value, shortcut));
            }

            ShowProblem();
        }

        private void ShowProblem()
        {
            if (_keys == null)
            {
                return;
            }

            IReadOnlyList<StageScene> scenes = _scenes.Scenes.Value;
            KeyChord? chord = KeyChord.Parse(scenes.FirstOrDefault(scene => scene.Id == _scenes.Current.Value).Shortcut);
            bool elsewhere = chord.HasValue && _keys.Refused.Contains(chord.Value);
            ShortcutProblem.TextKey = _taken ? SceneStrings.ShortcutTaken : ShortcutStrings.HeldElsewhere;
            ShortcutProblem.style.display = scenes.Count > 1 && (_taken || elsewhere) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private async Task DeleteAsync()
        {
            // The one asked about, even if a scene is changed meanwhile.
            StageScene scene = _scenes.Scenes.Value.First(candidate => candidate.Id == _scenes.Current.Value);
            UiServices services = UiServices.Find(this);
            string name = scene.Name.Length > 0 ? scene.Name : services?.Localizer?.Get(SceneStrings.First) ?? string.Empty;
            if (services?.Dialogs != null && !await services.Dialogs.ConfirmAsync(SceneStrings.DeleteTitle, SceneStrings.DeleteBody, SceneStrings.Delete, ConfirmStyle.Danger, bodyArgs: new (string, object)[] { ("name", name) }))
            {
                return;
            }

            Report("Deleting a scene", _scenes.Delete(scene.Id));
        }

        private void Show()
        {
            IReadOnlyList<StageScene> scenes = _scenes.Scenes.Value;
            int index = scenes.ToList().FindIndex(scene => scene.Id == _scenes.Current.Value);
            AddButton.SetEnabled(scenes.Count < SceneRules.MaxScenes);
            Settings.style.display = scenes.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            Contents.style.display = Settings.style.display;
            if (index < 0)
            {
                // Between the list and the current one, which are told one after the other.
                return;
            }

            string name = scenes[index].Name;
            _contents.Args = new (string, object)[] { ("name", name) };
            _contents.Key = name.Length > 0 ? SceneStrings.Contents : SceneStrings.ContentsFirst;
            EarlierButton.SetEnabled(index > 0);
            LaterButton.SetEnabled(index < scenes.Count - 1);

            if (TransitionChoice != null)
            {
                IReadOnlyList<SavedTransition> items = _transitions.Items.Value;
                string[] ids = items.Select(item => item.Id).ToArray();
                string choice = TransitionRules.ChoiceOf(scenes[index].Transition, ids);
                TransitionChoice.SetChoices(TransitionsCard.Choices(items));
                TransitionChoice.SetValueWithoutNotify(choice);
                TransitionOfAllButton.SetEnabled(scenes.Any(scene => TransitionRules.ChoiceOf(scene.Transition, ids) != choice));
            }

            Shortcut?.SetShortcut(scenes[index].Shortcut);

            // Not while it is typed: the name is kept without the space just typed after it.
            if (_shownId != scenes[index].Id)
            {
                _shownId = scenes[index].Id;
                _taken = false;
                NameInput.SetValueWithoutNotify(scenes[index].Name);
            }

            ShowProblem();
        }

        private void Report(string what, CrudResult result)
        {
            if (!result.Ok)
            {
                // The buttons that cannot be used are disabled, so this is a bug.
                UiServices.Find(this)?.Log?.Warning($"{what} failed ({result.Error}): {result.Detail}");
            }
        }
    }
}
