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
using VirtualVessel.UI.Localization;
using VirtualVessel.UI.Shortcuts;

namespace VirtualVessel.UI.Screens
{
    /// <summary>
    /// The scenes over the preview of the stream screen editor (docs/&lt;lang&gt;/ui/screens/stream-screen.md 6): going to
    /// one, adding one, and the name, place, and deletion of the one shown. The latter only while there are several.
    /// </summary>
    public sealed class ScenesPanel : VisualElement
    {
        public const string UssClass = "vv-scenes";
        public const string RowClass = UssClass + "__row";
        public const string LabelClass = UssClass + "__label";
        public const string SettingsClass = UssClass + "__settings";
        public const string ShortcutClass = UssClass + "__shortcut";

        // How often it is looked at whether another app has the keys.
        private const long RefusedIntervalMs = 500;

        // The id of the choice that a scene has none of its own.
        private const string Usual = "usual";

        private readonly IStageScenes _scenes;
        private readonly IStageTransitions _transitions;
        private readonly IGlobalShortcuts _keys;
        private readonly VisualElement _settings;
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
            var row = new VisualElement();
            row.AddToClassList(RowClass);
            row.Add(Ui.Text(SceneStrings.Title, LabelClass, "vv-text-body"));
            Buttons = new SceneButtons(scenes);
            row.Add(Buttons);
            AddButton = Ui.Button(SceneStrings.Add).WithTooltip(SceneStrings.AddTip);
            AddButton.clicked += AddScene;
            row.Add(AddButton);
            Add(row);

            _settings = new VisualElement();
            _settings.AddToClassList(SettingsClass);
            NameInput = Ui.TextField(SceneStrings.Name);
            NameInput.MaxLength = SceneRules.MaxNameLength;
            NameInput.RegisterValueChangedCallback(evt => Report("Naming a scene", _scenes.Rename(_scenes.Current.Value, evt.newValue)));
            _settings.Add(NameInput);
            EarlierButton = Ui.Button(SceneStrings.Earlier);
            EarlierButton.clicked += () => Report("Moving a scene", _scenes.Move(_scenes.Current.Value, -1));
            _settings.Add(EarlierButton);
            LaterButton = Ui.Button(SceneStrings.Later);
            LaterButton.clicked += () => Report("Moving a scene", _scenes.Move(_scenes.Current.Value, 1));
            _settings.Add(LaterButton);
            DeleteButton = Ui.Button(SceneStrings.Delete);
            DeleteButton.clicked += () => _ = DeleteAsync();
            _settings.Add(DeleteButton);
            Add(_settings);
            if (transitions != null)
            {
                TransitionChoice = Ui.Select(TransitionStrings.OfScene);
                TransitionChoice.TooltipKey = TransitionStrings.OfSceneTip;
                TransitionChoice.RegisterValueChangedCallback(evt => Report("Choosing a scene's transition", _scenes.SetTransition(_scenes.Current.Value, evt.newValue == Usual ? null : evt.newValue)));
                _settings.Insert(1, TransitionChoice);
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
                _settings.Insert(_settings.IndexOf(EarlierButton), shortcut);
                ShortcutProblem = Ui.Chip(StatusKind.Warning, SceneStrings.ShortcutTaken);
                Add(ShortcutProblem);
                PanelLifetime.WhileAttached(this, _ => new DisposeAction(schedule.Execute(ShowProblem).Every(RefusedIntervalMs).Pause));
            }

            PanelLifetime.WhileAttached(this, _ =>
            {
                Show();
                return _scenes.Scenes.Subscribe(_ => Show());
            });
            PanelLifetime.WhileAttached(this, _ => _scenes.Current.Subscribe(_ => Show()));
        }

        public SceneButtons Buttons { get; }

        public ActionButton AddButton { get; }

        /// <summary>The name of the scene shown.</summary>
        public TextInput NameInput { get; }

        /// <summary>What the scene shown comes with; null without transitions.</summary>
        public SelectField TransitionChoice { get; }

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
            Report("Adding a scene", _scenes.Add(NewName(word, _scenes.Scenes.Value.Select(scene => scene.Name))).WithoutValue);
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
            _settings.style.display = scenes.Count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (index < 0)
            {
                // Between the list and the current one, which are told one after the other.
                return;
            }

            EarlierButton.SetEnabled(index > 0);
            LaterButton.SetEnabled(index < scenes.Count - 1);

            if (TransitionChoice != null)
            {
                // One whose registration is gone comes with the usual one.
                IReadOnlyList<SavedTransition> items = _transitions.Items.Value;
                string own = scenes[index].Transition;
                TransitionChoice.SetChoices(TransitionsCard.Choices(items).Prepend(SelectChoice.FromKey(Usual, TransitionStrings.OfSceneUsual)));
                TransitionChoice.SetValueWithoutNotify(TransitionRules.IsChoice(own, items.Select(item => item.Id)) ? own : Usual);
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
