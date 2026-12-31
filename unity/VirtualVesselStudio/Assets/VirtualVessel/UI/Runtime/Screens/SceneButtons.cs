using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Stage;
using VirtualVessel.UI.Binding;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Icons;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>String table keys of the scenes (docs/&lt;lang&gt;/ui/screens/stream-screen.md 6).</summary>
    [StringKeys]
    public static class SceneStrings
    {
        public const string Title = "scenes.title";
        public const string First = "scenes.first";
        public const string UseTip = "scenes.use.tip";
        public const string Add = "scenes.add";
        public const string AddTip = "scenes.add.tip";
        public const string Name = "scenes.name";
        public const string ShortcutHelp = "scenes.shortcut.help";
        public const string Settings = "scenes.settings";

        /// <summary>Over what belongs to the scene shown, with its {name}.</summary>
        public const string Contents = "scenes.contents";

        /// <summary>The same for a scene without a name.</summary>
        public const string ContentsFirst = "scenes.contents.first";
        public const string ShortcutTaken = "scenes.shortcut.taken";
        public const string Order = "scenes.order";
        public const string Earlier = "scenes.earlier";
        public const string Later = "scenes.later";
        public const string Delete = "scenes.delete";
        public const string DeleteTitle = "scenes.delete.title";
        public const string DeleteBody = "scenes.delete.body";
    }

    /// <summary>One button for each scene; the one on the stream, or on its way there, has a check mark. The live screen and the stream screen editor each have one.</summary>
    public sealed class SceneButtons : VisualElement
    {
        public const string UssClass = "vv-scene-buttons";
        public const string CheckClass = UssClass + "__check";

        private readonly IStageScenes _scenes;
        private readonly List<ActionButton> _buttons = new List<ActionButton>();

        public SceneButtons(IStageScenes scenes)
        {
            _scenes = scenes ?? throw new ArgumentNullException(nameof(scenes));
            AddToClassList(UssClass);
            PanelLifetime.WhileAttached(this, _ =>
            {
                Rebuild();
                return _scenes.Scenes.Subscribe(_ => Rebuild());
            });
            PanelLifetime.WhileAttached(this, _ => _scenes.Target.Subscribe(_ => Refresh()));
        }

        /// <summary>In the order of the scenes.</summary>
        public IReadOnlyList<ActionButton> Buttons => _buttons;

        /// <summary>The key of the name of a scene without one; null when the user named it. Pure.</summary>
        public static string NameKey(StageScene scene)
        {
            return scene.Name.Length == 0 ? SceneStrings.First : null;
        }

        private void Rebuild()
        {
            IReadOnlyList<StageScene> scenes = _scenes.Scenes.Value;

            // Kept while only names change, as when one is typed; taking a button out takes its focus.
            while (_buttons.Count > scenes.Count)
            {
                _buttons[_buttons.Count - 1].RemoveFromHierarchy();
                _buttons.RemoveAt(_buttons.Count - 1);
            }

            while (_buttons.Count < scenes.Count)
            {
                int index = _buttons.Count;
                ActionButton button = Ui.Button(null).WithTooltip(SceneStrings.UseTip);
                var check = new Icon(IconName.Check) { pickingMode = PickingMode.Ignore };
                check.AddToClassList(CheckClass);
                button.Insert(0, check);
                button.clicked += () => Use(index);
                _buttons.Add(button);
                Add(button);
            }

            for (int i = 0; i < scenes.Count; i++)
            {
                string key = NameKey(scenes[i]);
                if (key == null)
                {
                    _buttons[i].TextKey = null;
                    _buttons[i].PlainText = scenes[i].Name;
                }
                else if (_buttons[i].TextKey != key)
                {
                    // In this order, and only once: taking the plain text away empties the button.
                    _buttons[i].PlainText = null;
                    _buttons[i].TextKey = key;
                }
            }

            Refresh();
        }

        private void Refresh()
        {
            IReadOnlyList<StageScene> scenes = _scenes.Scenes.Value;
            for (int i = 0; i < Math.Min(scenes.Count, _buttons.Count); i++)
            {
                // At the press, not when its transition has covered the stream.
                bool current = scenes[i].Id == _scenes.Target.Value;
                _buttons[i].Variant = current ? ButtonVariant.Primary : ButtonVariant.Secondary;
                _buttons[i].Q(className: CheckClass).style.display = current ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void Use(int index)
        {
            StageScene scene = _scenes.Scenes.Value.ElementAtOrDefault(index);
            CrudResult used = _scenes.Use(scene.Id);
            if (!used.Ok)
            {
                // The buttons follow the scenes, so this is a bug; the stream stays as it is.
                UiServices.Find(this)?.Log?.Warning($"Going to a scene failed ({used.Error}): {used.Detail}");
            }
        }
    }
}
