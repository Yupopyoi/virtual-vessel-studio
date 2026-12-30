using System;
using System.Collections.Generic;
using System.Linq;
using VirtualVessel.Core.State;
using VirtualVessel.Diagnostics.Logging;
using VirtualVessel.ProjectData.Records;

namespace VirtualVessel.Stage
{
    /// <summary>What the scenes need of the stage, which holds the settings and shows them.</summary>
    internal interface ISceneStage
    {
        /// <summary>The settings, with the placement of everything as it is now.</summary>
        StageSettings SceneSettings { get; }

        /// <summary>Takes and saves settings that look the same.</summary>
        void SaveScenes(StageSettings settings);

        /// <summary>Takes, shows, and saves the settings of another scene.</summary>
        void ShowScene(StageSettings settings);

        /// <summary>Lets go of what is kept elsewhere for a deleted scene.</summary>
        void ForgetScene(string id);
    }

    /// <summary>The operations on the scenes (Stage detailed design 7.7); <see cref="SceneRules"/> decides what they do.</summary>
    internal sealed class StageScenes : IStageScenes
    {
        private readonly ISceneStage _stage;
        private readonly ILog _log;
        private readonly ObservableValue<IReadOnlyList<StageScene>> _scenes;
        private readonly ObservableValue<string> _current;

        public StageScenes(ISceneStage stage, ILog log)
        {
            _stage = stage ?? throw new ArgumentNullException(nameof(stage));
            _log = log;
            StageSettings settings = stage.SceneSettings;
            _scenes = new ObservableValue<IReadOnlyList<StageScene>>(SceneRules.ListOf(settings));
            _current = new ObservableValue<string>(SceneRules.CurrentOf(settings));
        }

        public event Action Changing;

        public IReadOnlyObservable<IReadOnlyList<StageScene>> Scenes => _scenes;

        public IReadOnlyObservable<string> Current => _current;

        public CrudResult Use(string id)
        {
            if (!Has(id))
            {
                return Missing(id);
            }

            if (id != _current.Value)
            {
                Show(settings => SceneRules.Switched(settings, id));
            }

            return CrudResult.Success;
        }

        public CrudResult<StageScene> Add(string name)
        {
            if (_scenes.Value.Count >= SceneRules.MaxScenes)
            {
                return CrudResult<StageScene>.Fail(CrudError.Invalid, $"There are {SceneRules.MaxScenes} scenes already.");
            }

            string id = SceneRules.NewId(Guid.NewGuid());
            Show(settings => SceneRules.Added(settings, id, name));
            return CrudResult<StageScene>.Success(_scenes.Value.First(scene => scene.Id == id));
        }

        public CrudResult Rename(string id, string name)
        {
            return Change(id, settings => SceneRules.Renamed(settings, id, name));
        }

        public CrudResult Move(string id, int step)
        {
            return Change(id, settings => SceneRules.Moved(settings, id, step));
        }

        public CrudResult Delete(string id)
        {
            if (!Has(id))
            {
                return Missing(id);
            }

            if (_scenes.Value.Count == 1)
            {
                return CrudResult.Fail(CrudError.Invalid, "The last scene cannot be deleted.");
            }

            if (id == _current.Value)
            {
                Use(SceneRules.NeighborOf(_scenes.Value, id));
            }

            CrudResult deleted = Change(id, settings => SceneRules.Without(settings, id));
            _stage.ForgetScene(id);
            return deleted;
        }

        private static CrudResult Missing(string id)
        {
            return CrudResult.Fail(CrudError.NotFound, $"There is no scene {id}.");
        }

        private bool Has(string id)
        {
            return _scenes.Value.Any(scene => scene.Id == id);
        }

        private CrudResult Change(string id, Func<StageSettings, StageSettings> change)
        {
            if (!Has(id))
            {
                return Missing(id);
            }

            StageSettings next = change(_stage.SceneSettings);
            _stage.SaveScenes(next);
            Tell(next);
            return CrudResult.Success;
        }

        private void Show(Func<StageSettings, StageSettings> change)
        {
            Changing?.Invoke();
            StageSettings next = change(_stage.SceneSettings);
            _stage.ShowScene(next);
            Tell(next);
            _log?.Information($"Scene {_current.Value} of {_scenes.Value.Count} shown.");
        }

        private void Tell(StageSettings settings)
        {
            IReadOnlyList<StageScene> scenes = SceneRules.ListOf(settings);
            if (!scenes.SequenceEqual(_scenes.Value))
            {
                _scenes.Value = scenes;
            }

            _current.Value = SceneRules.CurrentOf(settings);
        }
    }
}
