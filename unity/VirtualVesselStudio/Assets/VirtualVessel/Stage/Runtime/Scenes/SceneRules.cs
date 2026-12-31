using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.Stage
{
    /// <summary>
    /// One scene in stage-settings.json (Stage detailed design 6.3). What the current scene shows is in the file's own
    /// fields; its entry is brought up to date when another scene comes.
    /// </summary>
    public sealed class SceneSettings : ExtensibleSettings
    {
        public string Id { get; set; }

        public string Name { get; set; }

        public Dictionary<string, ScreenSettings> Screens { get; set; }

        /// <summary>What the backdrop shows, without the lists of added files, which the scenes share.</summary>
        public BackdropSettings Backdrop { get; set; }

        /// <summary>The transition it comes with (7.8); null until chosen, which is the fade.</summary>
        public string Transition { get; set; }

        /// <summary>The keys that go to it from any app, such as "Ctrl+Alt+1"; null for none.</summary>
        public string Shortcut { get; set; }

        public SceneSettings Clone()
        {
            var copy = (SceneSettings)CloneFields();
            copy.Screens = StageSettings.CloneScreens(Screens);
            copy.Backdrop = Backdrop?.Clone();
            return copy;
        }
    }

    /// <summary>The scenes in the stage's settings (Stage detailed design 7.7). Pure functions; none changes its arguments.</summary>
    public static class SceneRules
    {
        public const string IdPrefix = "scene-";

        /// <summary>The scene of a project that never had another one: the file has no entry for it.</summary>
        public const string FirstId = IdPrefix + "first";

        public const int MaxScenes = 20;

        public const int MaxNameLength = 50;

        public const int MaxShortcutLength = 40;

        public static string NewId(Guid guid)
        {
            return IdPrefix + guid.ToString("N");
        }

        /// <summary>The scenes in order; never none.</summary>
        public static IReadOnlyList<StageScene> ListOf(StageSettings settings)
        {
            return Entries(settings).Select(entry => new StageScene(entry.Id, entry.Name, entry.Transition, entry.Shortcut)).ToArray();
        }

        public static string CurrentOf(StageSettings settings)
        {
            List<SceneSettings> entries = Entries(settings);
            return entries.Exists(entry => entry.Id == settings.Scene) ? settings.Scene : entries[0].Id;
        }

        /// <summary>The backdrops of the scenes not shown, as they come when theirs is; a null one is the default.</summary>
        public static IReadOnlyList<BackdropSettings> OtherBackdrops(StageSettings settings)
        {
            string current = CurrentOf(settings);
            return Entries(settings)
                .Where(entry => entry.Id != current)
                .Select(entry => BackdropRules.InScene(settings.Backdrop, entry.Backdrop))
                .ToArray();
        }

        /// <summary>The settings with another of the scenes shown.</summary>
        public static StageSettings Switched(StageSettings settings, string id)
        {
            StageSettings next = Kept(settings);
            SceneSettings scene = next.Scenes.Find(entry => entry.Id == id);
            next.Scene = id;
            next.Screens = StageSettings.CloneScreens(scene.Screens);
            next.Backdrop = BackdropRules.InScene(settings.Backdrop, scene.Backdrop);
            return next;
        }

        /// <summary>The settings with a copy of the current scene at the end, shown.</summary>
        public static StageSettings Added(StageSettings settings, string id, string name)
        {
            StageSettings next = Kept(settings);
            string current = CurrentOf(settings);
            SceneSettings copy = next.Scenes.Find(entry => entry.Id == current).Clone();
            copy.Id = id;
            copy.Name = NameOf(name);

            // Keys go to one scene.
            copy.Shortcut = null;
            next.Scenes.Add(copy);
            next.Scene = id;
            return next;
        }

        public static StageSettings Renamed(StageSettings settings, string id, string name)
        {
            StageSettings next = Kept(settings);
            next.Scenes.Find(entry => entry.Id == id).Name = NameOf(name);
            return next;
        }

        public static StageSettings WithTransition(StageSettings settings, string id, string transition)
        {
            StageSettings next = Kept(settings);
            next.Scenes.Find(entry => entry.Id == id).Transition = transition;
            return next;
        }

        public static StageSettings WithTransitionOfAll(StageSettings settings, string transition)
        {
            StageSettings next = Kept(settings);
            next.Scenes.ForEach(entry => entry.Transition = transition);
            return next;
        }

        /// <param name="shortcut">Null or empty for none.</param>
        public static StageSettings WithShortcut(StageSettings settings, string id, string shortcut)
        {
            StageSettings next = Kept(settings);
            next.Scenes.Find(entry => entry.Id == id).Shortcut = string.IsNullOrWhiteSpace(shortcut) ? null : shortcut.Trim();
            return next;
        }

        public static StageSettings Moved(StageSettings settings, string id, int step)
        {
            StageSettings next = Kept(settings);
            int from = next.Scenes.FindIndex(entry => entry.Id == id);
            int to = Math.Max(0, Math.Min(next.Scenes.Count - 1, from + step));
            SceneSettings scene = next.Scenes[from];
            next.Scenes.RemoveAt(from);
            next.Scenes.Insert(to, scene);
            return next;
        }

        /// <summary>The settings without a scene that is not the current one.</summary>
        public static StageSettings Without(StageSettings settings, string id)
        {
            StageSettings next = Kept(settings);
            next.Scenes.RemoveAll(entry => entry.Id == id);
            return next;
        }

        /// <summary>The scene that comes when one is deleted: the next one, or the one before the last.</summary>
        public static string NeighborOf(IReadOnlyList<StageScene> scenes, string id)
        {
            int index = scenes.ToList().FindIndex(scene => scene.Id == id);
            return scenes[index + 1 < scenes.Count ? index + 1 : index - 1].Id;
        }

        /// <summary>A name without spaces around it, cut to the limit.</summary>
        public static string NameOf(string name)
        {
            return StreamPartRules.Cut((name ?? string.Empty).Trim(), MaxNameLength);
        }

        // Every scene with its entry, the current one's as it is now.
        private static StageSettings Kept(StageSettings settings)
        {
            StageSettings next = settings.Clone();
            next.Scenes = Entries(settings);
            next.Scene = CurrentOf(settings);
            SceneSettings current = next.Scenes.Find(entry => entry.Id == next.Scene);
            current.Screens = StageSettings.CloneScreens(settings.Screens);
            current.Backdrop = BackdropRules.ChoiceOf(settings.Backdrop);
            return next;
        }

        private static List<SceneSettings> Entries(StageSettings settings)
        {
            var ids = new HashSet<string>();
            List<SceneSettings> entries = (settings?.Scenes ?? new List<SceneSettings>())
                .Where(entry => !string.IsNullOrEmpty(entry?.Id) && ids.Add(entry.Id))
                .Select(entry => entry.Clone())
                .ToList();
            if (entries.Count == 0)
            {
                entries.Add(new SceneSettings { Id = FirstId, Name = string.Empty });
            }

            return entries;
        }
    }
}
