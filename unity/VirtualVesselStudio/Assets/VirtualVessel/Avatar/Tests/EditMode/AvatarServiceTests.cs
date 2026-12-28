using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Outfits;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.Core.Time;
using VirtualVessel.ProjectData.Config;
using VirtualVessel.ProjectData.Records;
using VirtualVessel.Tracking;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>Choosing, placing, and removing avatars (avatar detailed design 5.1, 8, 12) with a fake loader.</summary>
    public sealed class AvatarServiceTests
    {
        private static readonly byte[] s_glb = { 0x67, 0x6C, 0x54, 0x46, 2, 0, 0, 0 };
        private static readonly Pose s_spawn = new Pose(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 180f, 0f));

        private string _root;
        private string _config;
        private FakeLoader _loader;
        private AvatarService _service;
        private int _files;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vv-avatar-service-" + Guid.NewGuid().ToString("N"));
            _config = Path.Combine(_root, "config");
            Directory.CreateDirectory(_root);
            _loader = new FakeLoader();
        }

        [TearDown]
        public void TearDown()
        {
            // As the application does, writes are waited for before the folder goes; a profile written on another
            // thread otherwise sometimes held the folder while it was deleted.
            _service?.ShutdownAsync(CancellationToken.None).Wait();
            _service?.Dispose();
            _loader.DestroyAll();
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }

        [Test]
        public async Task TheFirstAvatarRegistered_IsPutOnTheStream_AtTheSpawnPoint_InTheRestPose()
        {
            _service = await StartAsync();
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.None));

            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);

            Assert.That(result.Imported, Is.True);
            Assert.That(_service.Avatars.Value, Has.Count.EqualTo(1));
            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(result.Entry.Id));
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Ready));
            FakeModel model = (FakeModel)_service.Model;
            Assert.That(model.Visible, Is.True);
            Assert.That(model.Root.position, Is.EqualTo(s_spawn.position));
            Assert.That(model.Child.layer, Is.EqualTo(5), "Every part is on the avatar layer.");
            Assert.That(model.Rotations[AvatarBone.LeftUpperArm], Is.EqualTo(AvatarRestPose.UpperArm(true, AvatarRestPose.DefaultArmDownDegrees)), "Arms down, not the T pose.");
        }

        [Test]
        public async Task TheAvatarInUse_IsSaved_AndLoadedAtTheNextStart()
        {
            _service = await StartAsync();
            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);
            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();

            _service = await StartAsync();

            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(result.Entry.Id));
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Ready));
            Assert.That(_service.Model, Is.Not.Null);
        }

        [Test]
        public async Task ASecondAvatar_IsRegisteredWithoutBeingPutInUse_AndSelectingItSwapsTheAvatars()
        {
            _service = await StartAsync();
            AvatarImportResult first = await _service.ImportAsync(Source(), null, CancellationToken.None);
            AvatarImportResult second = await _service.ImportAsync(Source(), null, CancellationToken.None);
            FakeModel old = (FakeModel)_service.Model;

            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(first.Entry.Id));

            await _service.SelectAsync(second.Entry.Id, CancellationToken.None);

            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(second.Entry.Id));
            Assert.That(old.Disposed, Is.True, "The old avatar goes once the new one is ready.");
            Assert.That(_service.Model, Is.Not.SameAs(old));
        }

        [Test]
        public async Task ASwapThatFails_KeepsTheAvatarOnTheStream()
        {
            _service = await StartAsync();
            AvatarImportResult first = await _service.ImportAsync(Source(), null, CancellationToken.None);
            AvatarImportResult second = await _service.ImportAsync(Source(), null, CancellationToken.None);
            IAvatarModel old = _service.Model;
            _loader.Failure = new AvatarLoadException(AvatarProblem.LoadFailed, "broken");

            await _service.SelectAsync(second.Entry.Id, CancellationToken.None);

            Assert.That(_service.Model, Is.SameAs(old));
            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(first.Entry.Id));
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Ready));
            Assert.That(_service.Problem.Value, Is.EqualTo(AvatarProblem.LoadFailed));
        }

        [Test]
        public async Task TheAvatarInUse_FailingAtStart_IsAnError_AndAnotherCanBeChosen()
        {
            _service = await StartAsync();
            AvatarImportResult first = await _service.ImportAsync(Source(), null, CancellationToken.None);
            AvatarImportResult second = await _service.ImportAsync(Source(), null, CancellationToken.None);
            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _loader.Failure = new AvatarLoadException(AvatarProblem.LoadFailed, "broken");

            _service = await StartAsync();

            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Error));
            Assert.That(_service.CurrentAvatarId.Value, Is.EqualTo(first.Entry.Id), "Still the chosen one, so the user sees which failed.");
            _loader.Failure = null;
            await _service.SelectAsync(second.Entry.Id, CancellationToken.None);
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Ready));
        }

        [Test]
        public async Task AModelThatFailsItsCheck_IsDisposed_WhateverTheFailure()
        {
            _service = await StartAsync();
            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);
            await _service.SelectAsync(null, CancellationToken.None);
            _loader.BrokenRig = true;

            await _service.SelectAsync(result.Entry.Id, CancellationToken.None);

            Assert.That(_loader.Last.Disposed, Is.True, "Not left in the scene.");
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Error));
        }

        [Test]
        public async Task RemovingTheAvatarInUse_TakesItOffTheStream_AndDeletesItsFolder()
        {
            _service = await StartAsync();
            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);
            FakeModel model = (FakeModel)_service.Model;
            string folder = Path.Combine(_root, "Avatars", result.Entry.Id);

            await _service.RemoveAsync(result.Entry.Id, CancellationToken.None);

            Assert.That(model.Disposed, Is.True);
            Assert.That(_service.Model, Is.Null);
            Assert.That(_service.CurrentAvatarId.Value, Is.Null);
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.None));
            Assert.That(_service.Avatars.Value, Is.Empty);
            Assert.That(Directory.Exists(folder), Is.False);
        }

        [Test]
        public async Task SelectingNone_TakesTheAvatarAway()
        {
            _service = await StartAsync();
            await _service.ImportAsync(Source(), null, CancellationToken.None);

            await _service.SelectAsync(null, CancellationToken.None);

            Assert.That(_service.Model, Is.Null);
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.None));
        }

        [Test]
        public async Task AnAvatarInUseThatIsNoLongerRegistered_IsForgotten()
        {
            Directory.CreateDirectory(_config);
            File.WriteAllText(Path.Combine(_config, AvatarSettings.FileName), "{\"schemaVersion\": 1, \"currentAvatarId\": \"" + AvatarStore.NewId() + "\"}");

            _service = await StartAsync();

            Assert.That(_service.CurrentAvatarId.Value, Is.Null);
            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.None));
        }

        [Test]
        public void ListHelpers_AreCopies()
        {
            var a = new AvatarEntry("a", null, null);
            var b = new AvatarEntry("b", null, null);
            IReadOnlyList<AvatarEntry> list = new[] { a };

            Assert.That(AvatarService.With(list, b), Is.EqualTo(new[] { a, b }));
            Assert.That(AvatarService.Without(new[] { a, b }, "a"), Is.EqualTo(new[] { b }));
            Assert.That(list, Is.EqualTo(new[] { a }));
        }

        [Test]
        public async Task FingerTuning_AppliesToTheAvatarAtOnce_AndIsSavedForTheNextStart()
        {
            _service = await StartAsync();
            await _service.ImportAsync(Source(), null, CancellationToken.None);
            var tuning = new FingerTuning { Bend = 1.4f, Thumb = 0.8f };

            _service.SetFingerTuning(tuning);

            Assert.That(_service.FingerTuning.Value, Is.EqualTo(tuning));
            Assert.That(_service.Controller.FingerTuning, Is.EqualTo(tuning), "The avatar on the stream uses it now.");
            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();

            _service = await StartAsync();
            Assert.That(_service.FingerTuning.Value, Is.EqualTo(tuning), "It belongs to the user and stays across starts.");
        }

        [Test]
        public async Task FaceTuning_AppliesToTheAvatarAtOnce_AndIsSavedForTheNextStart()
        {
            _service = await StartAsync();
            await _service.ImportAsync(Source(), null, CancellationToken.None);
            FaceTuning tuning = new FaceTuning().With(FaceTuningPart.Eyes, 2f);

            _service.SetFaceTuning(tuning);

            Assert.That(_service.FaceTuning.Value, Is.EqualTo(tuning));
            Assert.That(_service.Controller.Mapping.Blink, Is.EqualTo(ExpressionMapping.Default.Blink.Sensitive(2f)), "The avatar on the stream uses it now.");
            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();

            _service = await StartAsync();
            Assert.That(_service.FaceTuning.Value, Is.EqualTo(tuning), "It belongs to the user and stays across starts.");
            Assert.That(_service.Controller.Mapping.Blink, Is.EqualTo(ExpressionMapping.Default.Blink.Sensitive(2f)));
        }

        [Test]
        public async Task EveryFrame_TheTrackedFaceTurnsTheHead_MirroredByTheTrackingOption()
        {
            var tracking = new FakeTracking();
            var loop = new FrameLoop();
            var clock = new ManualClock();
            _service = await StartAsync(tracking, loop, clock);
            await _service.ImportAsync(Source(), null, CancellationToken.None);
            FakeModel model = (FakeModel)_service.Model;
            Assert.That(model.Rotations.ContainsKey(AvatarBone.Head), Is.False, "Placing leaves the head as it is.");

            FacePose face = tracking.Current.Face;
            face.Status = TrackingStatus.Tracked;
            face.Timestamp = 10.0;
            face.HeadRotation = Quaternion.AngleAxis(30f, Vector3.up);
            clock.Seconds = 10.0;
            loop.Tick(null);
            clock.Seconds = 10.5;
            loop.Tick(null);

            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.Head], Quaternion.AngleAxis(-30f, Vector3.up)), Is.LessThan(0.01f), "Mirrored by default.");

            tracking.SetOptions(TrackingOptions.Default.WithMirror(false));
            face.Timestamp = 10.6;
            clock.Seconds = 10.6;
            loop.Tick(null);
            clock.Seconds = 11.0;
            loop.Tick(null);
            Assert.That(Quaternion.Angle(model.Rotations[AvatarBone.Head], Quaternion.AngleAxis(30f, Vector3.up)), Is.LessThan(0.01f), "Not mirrored once the option is off.");

            // Ticking also saves the settings on a worker thread; let it finish before the folder goes.
            await _service.ShutdownAsync(CancellationToken.None);
        }

        private async Task<AvatarService> StartAsync(ITrackingSource tracking = null, FrameLoop loop = null, IMonotonicClock clock = null)
        {
            ConfigFileStore<AvatarSettings> store = AvatarService.CreateStore(_config, new UtcSystemClock());
            var saves = new ConfigSaveScheduler<AvatarSettings>(store, new StopwatchMonotonicClock(), TimeSpan.Zero, null);
            var service = new AvatarService(
                new AvatarLoaders(_loader),
                new AvatarStore(Path.Combine(_root, "Avatars"), new UtcSystemClock()),
                store.Load().Value,
                saves,
                () => new AvatarPlacement(5, s_spawn),
                loop ?? new FrameLoop(),
                clock ?? new StopwatchMonotonicClock(),
                new UtcSystemClock(),
                null,
                null,
                tracking);
            await service.InitializeAsync(CancellationToken.None);
            return service;
        }

        private string Source()
        {
            // Different bytes each time, so each counts as a different file.
            string path = Path.Combine(_root, $"source{_files}.vrm");
            var bytes = new byte[s_glb.Length + 1];
            s_glb.CopyTo(bytes, 0);
            bytes[s_glb.Length] = (byte)_files++;
            File.WriteAllBytes(path, bytes);
            return path;
        }

        [Test]
        public async Task AnOutfit_IsStoredWithTheAvatar_PutOn_AndWornAgainAtTheNextStart()
        {
            _service = await StartAsync();
            string avatarId = (await _service.ImportAsync(Source(), null, CancellationToken.None)).Entry.Id;
            _loader.OutfitCandidates.Add(Candidate("dress"));
            OutfitInfo shown = null;
            string file = OutfitSource();

            OutfitImportResult result = await _service.AddOutfitAsync(avatarId, file, null, info =>
            {
                shown = info;
                return Task.FromResult(true);
            }, CancellationToken.None);

            Assert.That(result.Added, Is.True);
            Assert.That(shown.Name, Is.EqualTo("Dress"));
            Assert.That(shown.TermsFiles, Is.EqualTo(new[] { "Terms.txt" }));
            Assert.That(File.Exists(Path.Combine(_root, "Avatars", avatarId, "outfits", result.OutfitId, "source.unitypackage")), Is.True);
            AvatarOutfit saved = AvatarEntries.Find(_service.Avatars.Value, avatarId).Profile.Outfits.Single();
            Assert.That(saved.PrefabGuid, Is.EqualTo("dress"));
            Assert.That(saved.SourceFileName, Is.EqualTo(Path.GetFileName(file)));
            Assert.That(((FakeModel)_service.Model).Outfits.Single().OutfitId, Is.EqualTo(result.OutfitId), "the avatar reloaded wearing it");
            Assert.That(_service.Outfits.Value.Single().Status, Is.EqualTo(AvatarOutfitStatus.Worn));
            Assert.That(_service.CanWearOutfits.Value, Is.True);

            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _service = await StartAsync();

            Assert.That(((FakeModel)_service.Model).Outfits.Single().OutfitId, Is.EqualTo(result.OutfitId));
            Assert.That(_service.Outfits.Value.Single().Shapes.Single().On, Is.True);
        }

        [Test]
        public async Task AddingAnOutfit_LeavesNothingBehind_WhenItIsDeclinedFitsNothingOrWasAddedBefore()
        {
            _service = await StartAsync();
            string avatarId = (await _service.ImportAsync(Source(), null, CancellationToken.None)).Entry.Id;
            string file = OutfitSource();
            string outfits = Path.Combine(_root, "Avatars", avatarId, "outfits");

            OutfitImportResult none = await _service.AddOutfitAsync(avatarId, file, null, null, CancellationToken.None);
            _loader.OutfitCandidates.Add(Candidate("a"));
            _loader.OutfitCandidates.Add(Candidate("b"));
            OutfitImportResult notChosen = await _service.AddOutfitAsync(avatarId, file, _ => Task.FromResult<OutfitCandidate>(null), null, CancellationToken.None);
            OutfitImportResult declined = await _service.AddOutfitAsync(avatarId, file, c => Task.FromResult(c[1]), _ => Task.FromResult(false), CancellationToken.None);
            OutfitImportResult added = await _service.AddOutfitAsync(avatarId, file, c => Task.FromResult(c[1]), null, CancellationToken.None);
            OutfitImportResult again = await _service.AddOutfitAsync(avatarId, file, null, null, CancellationToken.None);
            OutfitImportResult notPackage = await _service.AddOutfitAsync(avatarId, Source(), null, null, CancellationToken.None);

            Assert.That(none.Problem, Is.EqualTo(OutfitProblem.NoOutfit));
            Assert.That(notChosen.Declined && declined.Declined, Is.True);
            Assert.That(again.Problem, Is.EqualTo(OutfitProblem.AlreadyAdded));
            Assert.That(notPackage.Problem, Is.EqualTo(OutfitProblem.NotPackage));
            Assert.That(Directory.GetDirectories(outfits).Select(Path.GetFileName), Is.EqualTo(new[] { added.OutfitId }), "only the added one's folder");
            Assert.That(AvatarEntries.Find(_service.Avatars.Value, avatarId).Profile.Outfits.Single().PrefabGuid, Is.EqualTo("b"), "the chosen one");
        }

        [Test]
        public async Task AnOutfit_CanBeTakenOff_ItsBodyShapeUndone_AndRemoved()
        {
            _service = await StartAsync();
            string avatarId = (await _service.ImportAsync(Source(), null, CancellationToken.None)).Entry.Id;
            _loader.OutfitCandidates.Add(Candidate("dress"));
            string outfitId = (await _service.AddOutfitAsync(avatarId, OutfitSource(), null, null, CancellationToken.None)).OutfitId;

            CrudResult shape = await _service.SetOutfitShapeAsync(avatarId, outfitId, "Shrink", false, CancellationToken.None);
            Assert.That(shape.Ok, Is.True);
            Assert.That(_service.Outfits.Value.Single().Shapes.Single().On, Is.False);

            CrudResult off = await _service.WearOutfitAsync(avatarId, outfitId, false, CancellationToken.None);
            Assert.That(off.Ok, Is.True);
            Assert.That(((FakeModel)_service.Model).Outfits, Is.Empty, "reloaded without it");
            Assert.That(_service.Outfits.Value.Single().Status, Is.EqualTo(AvatarOutfitStatus.Off));

            CrudResult removed = await _service.RemoveOutfitAsync(avatarId, outfitId, CancellationToken.None);
            Assert.That(removed.Ok, Is.True, removed.ToString());
            Assert.That(_service.Outfits.Value, Is.Empty);
            Assert.That(Directory.Exists(Path.Combine(_root, "Avatars", avatarId, "outfits", outfitId)), Is.False);

            CrudResult gone = await _service.WearOutfitAsync(avatarId, outfitId, true, CancellationToken.None);
            CrudResult otherAvatar = await _service.WearOutfitAsync("other", outfitId, true, CancellationToken.None);
            Assert.That(gone.Error, Is.EqualTo(CrudError.NotFound));
            Assert.That(otherAvatar.Error, Is.EqualTo(CrudError.Busy));
        }

        [Test]
        public async Task AnOutfitWhoseFileIsGone_IsLeftOff_AndShownAsMissing()
        {
            _service = await StartAsync();
            string avatarId = (await _service.ImportAsync(Source(), null, CancellationToken.None)).Entry.Id;
            _loader.OutfitCandidates.Add(Candidate("dress"));
            string outfitId = (await _service.AddOutfitAsync(avatarId, OutfitSource(), null, null, CancellationToken.None)).OutfitId;
            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            Directory.Delete(Path.Combine(_root, "Avatars", avatarId, "outfits", outfitId), true);

            _service = await StartAsync();

            Assert.That(_service.State.Value, Is.EqualTo(AvatarState.Ready));
            Assert.That(((FakeModel)_service.Model).Outfits, Is.Empty);
            Assert.That(_service.Outfits.Value.Single().Status, Is.EqualTo(AvatarOutfitStatus.Missing));
        }

        private static OutfitCandidate Candidate(string id)
        {
            var report = new AvatarImportReport(new[] { new AvatarImportFinding(AvatarImportTopic.OutfitBones, 10, string.Empty) }, Array.Empty<AvatarImportFinding>());
            return new OutfitCandidate(id, char.ToUpperInvariant(id[0]) + id.Substring(1), $"Assets/{id}.prefab", 1f, report);
        }

        private string OutfitSource()
        {
            string path = Path.Combine(_root, $"outfit{_files++}.unitypackage");
            File.WriteAllBytes(path, new byte[] { 0x1F, 0x8B, (byte)_files });
            return path;
        }

        [Test]
        public async Task SwayAndExpressionClips_AreSavedWithTheAvatar_AndGivenToItAtTheNextStart()
        {
            _service = await StartAsync();
            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);

            Assert.That(_service.Adjustments.Value.HasSway, Is.True);
            Assert.That(_service.Adjustments.Value.Chosen[AvatarExpression.Happy], Is.EqualTo("smile"), "the model's own guess");

            Assert.That(_service.Adjustments.Value.SwayParts, Is.EqualTo(new[] { "Hair", "Ear" }));

            // "Tail" is not on this model: kept all the same, as another outfit may bring it back.
            _service.SetSway(new SwayTuning { Softness = 0.5f, Weight = -2f }.WithPart("Hair", 0.3f, 0f).WithPart("Tail", 0f, 0.2f));
            _service.SetExpressionClip(AvatarExpression.Happy, "grin");
            _service.SetExpressionClip(AvatarExpression.Sad, null);

            Assert.That(((FakeModel)_service.Model).Sway.Weight, Is.EqualTo(-1f), "held within range");
            Assert.That(_service.Adjustments.Value.Chosen[AvatarExpression.Happy], Is.EqualTo("grin"));
            Assert.That(AvatarEntries.Find(_service.Avatars.Value, result.Entry.Id).Profile.Sway.Softness, Is.EqualTo(0.5f));
            Assert.That(_service.Avatars.Value, Has.Count.EqualTo(1), "the entry is replaced, not added");

            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _service = await StartAsync();

            var model = (FakeModel)_service.Model;
            Assert.That(model.Sway.Softness, Is.EqualTo(0.5f));
            Assert.That(model.Sway.PartOf("Hair").Softness, Is.EqualTo(0.3f));
            Assert.That(model.Sway.PartOf("Tail").Weight, Is.EqualTo(0.2f));
            Assert.That(_service.Adjustments.Value.Sway, Is.EqualTo(model.Sway));
            Assert.That(model.ClipOf(AvatarExpression.Happy), Is.EqualTo("grin"));
            Assert.That(model.ClipOf(AvatarExpression.Sad), Is.Null, "an empty name in the profile shows none");
        }

        [Test]
        public async Task TheBodyMotion_IsSavedWithTheAvatar_AndMovesItAtOnceAndAtTheNextStart()
        {
            _service = await StartAsync();
            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None);

            Assert.That(_service.Adjustments.Value.Idle, Is.EqualTo(new IdleTuning()));
            Assert.That(_service.Controller.IdleTuning, Is.EqualTo(new IdleTuning()));

            _service.SetIdle(new IdleTuning { Breathing = 5f, Shift = 0.5f, Follow = 0f });

            var kept = new IdleTuning { Breathing = IdlePose.MaxAmount, Shift = 0.5f, Follow = 0f };
            Assert.That(_service.Controller.IdleTuning, Is.EqualTo(kept), "held within range, used at once");
            Assert.That(_service.Adjustments.Value.Idle, Is.EqualTo(kept));
            Assert.That(AvatarEntries.Find(_service.Avatars.Value, result.Entry.Id).Profile.Idle, Is.EqualTo(kept));

            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _service = await StartAsync();

            Assert.That(_service.Controller.IdleTuning, Is.EqualTo(kept), "each amount is kept, 0 too");
            Assert.That(_service.Adjustments.Value.Idle, Is.EqualTo(kept));
        }

        [Test]
        public async Task MaterialLooksAndMeshes_AreSavedWithTheAvatar_AndGivenToItAtTheNextStart()
        {
            _service = await StartAsync();
            await _service.ImportAsync(Source(), null, CancellationToken.None);

            Assert.That(_service.Adjustments.Value.Materials.Single().Shader, Is.EqualTo(AvatarShaderChoice.Toon));

            _service.SetMaterialLook("m1", new MaterialLookOverride { Shader = "lit", ShadowStrength = 2f });
            _service.SetMeshShown("Coat", false);

            Assert.That(_service.Adjustments.Value.Materials.Single().Shader, Is.EqualTo(AvatarShaderChoice.Lit));
            Assert.That(((FakeModel)_service.Model).Looks["m1"].ShadowStrength, Is.EqualTo(1f), "held within range");

            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _service = await StartAsync();

            var model = (FakeModel)_service.Model;
            Assert.That(model.Looks["m1"].Shader, Is.EqualTo("lit"));
            Assert.That(model.Shown["Coat"], Is.False);

            _service.SetMaterialLook("m1", null);
            Assert.That(model.Looks.ContainsKey("m1"), Is.False, "back to the author's");
        }

        [Test]
        public async Task TheAvatarChosenFromAPackage_IsKeptInTheProfile_AndLoadedAtTheNextStart()
        {
            var report = new AvatarImportReport(new[] { new AvatarImportFinding(AvatarImportTopic.HumanBones, 55, string.Empty) }, new AvatarImportFinding[0]);
            _loader.Variants.Add(new AvatarCandidate("p1", "PC", "Assets/PC.prefab", false, report));
            _loader.Variants.Add(new AvatarCandidate("p2", "Quest", "Assets/Quest.prefab", true, report));
            _service = await StartAsync();
            IReadOnlyList<AvatarCandidate> offered = null;

            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None, candidates =>
            {
                offered = candidates;
                return Task.FromResult(candidates[1]);
            });

            Assert.That(offered.Select(c => c.Id), Is.EqualTo(new[] { "p1", "p2" }));
            Assert.That(result.Entry.Profile.Vrchat.PrefabGuid, Is.EqualTo("p2"));

            await _service.ShutdownAsync(CancellationToken.None);
            _service.Dispose();
            _loader.LoadedVariants.Clear();
            _service = await StartAsync();

            Assert.That(_loader.LoadedVariants, Is.EqualTo(new[] { "p2" }), "the chosen avatar, not the package's first");
        }

        [Test]
        public async Task CancelingTheChoice_RegistersNothing()
        {
            var report = new AvatarImportReport(new[] { new AvatarImportFinding(AvatarImportTopic.HumanBones, 55, string.Empty) }, new AvatarImportFinding[0]);
            _loader.Variants.Add(new AvatarCandidate("p1", "PC", "Assets/PC.prefab", false, report));
            _loader.Variants.Add(new AvatarCandidate("p2", "Quest", "Assets/Quest.prefab", true, report));
            _service = await StartAsync();

            AvatarImportResult result = await _service.ImportAsync(Source(), null, CancellationToken.None, _ => Task.FromResult<AvatarCandidate>(null));

            Assert.That(result.Declined, Is.True);
            Assert.That(_service.Avatars.Value, Is.Empty);
        }

        [Test]
        public void ChosenClips_ReadTheProfilesNames_AndAnEmptyOneMeansNone()
        {
            var profile = new AvatarProfile { Vrchat = new AvatarVrchatProfile() };
            profile.Vrchat.Expressions["happy"] = "Smile";
            profile.Vrchat.Expressions["sad"] = string.Empty;
            profile.Vrchat.Expressions["unknown"] = "x";

            IReadOnlyDictionary<AvatarExpression, string> chosen = StreamedAvatarProfile.ChosenClips(profile);

            Assert.That(chosen[AvatarExpression.Happy], Is.EqualTo("Smile"));
            Assert.That(chosen[AvatarExpression.Sad], Is.EqualTo(string.Empty));
            Assert.That(chosen.ContainsKey(AvatarExpression.Angry), Is.False, "left out: the model's guess stays");
            Assert.That(StreamedAvatarProfile.ChosenClips(new AvatarProfile()), Is.Empty);
        }

        [Test]
        public void SwayTuning_NeutralKeepsTheAuthorsValues_SoftnessScales_WeightAddsGravity()
        {
            Assert.That(SwayTuning.Apply(1f, 0.4f, 0f, new SwayTuning()), Is.EqualTo((1f, 0.4f, 0f)));

            (float stiffness, float drag, float gravity) = SwayTuning.Apply(1f, 0.4f, 0f, new SwayTuning { Softness = 1f });
            Assert.That(stiffness, Is.EqualTo(1f / Mathf.Pow(2f, 1.5f)).Within(1e-5f));
            Assert.That(drag, Is.EqualTo(SwayTuning.MinDrag).Within(1e-5f), "0.6 of motion kept, times 2.83, is all of it, but some drag stays");

            (_, float stiffDrag, _) = SwayTuning.Apply(1f, 0.4f, 0f, new SwayTuning { Softness = -1f });
            Assert.That(stiffDrag, Is.EqualTo(1f - 0.6f / Mathf.Pow(2f, 1.5f)).Within(1e-5f));

            Assert.That(SwayTuning.Apply(2f, 0.4f, 0.1f, new SwayTuning { Weight = 1f }).Gravity, Is.EqualTo(2.1f).Within(1e-5f));
            Assert.That(SwayTuning.Apply(2f, 0.4f, 0.1f, new SwayTuning { Weight = -1f }).Gravity, Is.EqualTo(0f), "never below zero");
            Assert.That(SwayTuning.Normalized(null).IsNeutral, Is.True);
        }

        [Test]
        public void SwayTuning_GivesAJointWithNoDragTheLeastDrag()
        {
            // otoha-chan's coat, exported with no drag, swung on while it stood still (2026-12-23).
            Assert.That(SwayTuning.Apply(0.75f, 0f, 0f, new SwayTuning()), Is.EqualTo((0.75f, SwayTuning.MinDrag, 0f)));
            Assert.That(SwayTuning.Apply(0.75f, 0f, 0f, null).Drag, Is.EqualTo(SwayTuning.MinDrag));
            Assert.That(SwayTuning.Apply(0.75f, 0.02f, 0f, new SwayTuning { Softness = -1f }).Drag, Is.GreaterThan(SwayTuning.MinDrag), "stiffer raises it past the least");
            Assert.That(SwayTuning.Apply(0.75f, 0.4f, 0f, new SwayTuning()).Drag, Is.EqualTo(0.4f), "more than the least stays as the author gave it");
        }

        [Test]
        public void SwayTuning_APartAddsToTheWhole_AndAPartThatChangesNothingIsLeftOut()
        {
            SwayTuning tuning = new SwayTuning { Softness = 0.4f, Weight = -0.2f }.WithPart("髪", 0.8f, 0.5f);

            SwayTuning hair = tuning.For("髪");
            Assert.That(hair.Softness, Is.EqualTo(1f), "held within range");
            Assert.That(hair.Weight, Is.EqualTo(0.3f).Within(1e-6f));
            Assert.That(tuning.For("耳"), Is.EqualTo(new SwayTuning { Softness = 0.4f, Weight = -0.2f }), "a part left out sways as the whole");
            Assert.That(tuning.For(null).Parts, Is.Empty);

            SwayTuning reset = tuning.WithPart("髪", 0f, 0f);
            Assert.That(reset.Parts, Is.Empty);
            Assert.That(reset, Is.EqualTo(new SwayTuning { Softness = 0.4f, Weight = -0.2f }));
            Assert.That(tuning.WithWhole(0f, 0f).PartOf("髪").Softness, Is.EqualTo(0.8f), "the parts stay");
            Assert.That(tuning, Is.Not.EqualTo(reset));
            Assert.That(SwayTuning.Normalized(new SwayTuning { Parts = null }).Parts, Is.Empty, "a profile written before parts existed");
        }

        [TestCase("髪1_L", "髪")]
        [TestCase("髪2_R", "髪")]
        [TestCase("左耳", "耳")]
        [TestCase("耳_右", "耳")]
        [TestCase("前髪３", "前髪")]
        [TestCase("Hair_01_L", "Hair")]
        [TestCase("hair.003.R", "hair")]
        [TestCase("EarLeft", "Ear")]
        [TestCase("LeftEar", "Ear")]
        [TestCase("SkirtR", "Skirt")]
        [TestCase("Skirt_Front_2", "Skirt_Front")]
        [TestCase("Collar", "Collar")]
        [TestCase("L", "L")]
        [TestCase("12", "12")]
        public void SwayParts_NameAChainAfterItsFirstBone_WithoutNumbersOrSide(string bone, string part)
        {
            Assert.That(SwayParts.KeyOf(bone), Is.EqualTo(part));
        }

        [Test]
        public void SwayParts_AreEachListedOnce_InTheirOrder()
        {
            Assert.That(SwayParts.Of(new[] { "耳_L", "髪1", "耳_R", "髪2" }), Is.EqualTo(new[] { "耳", "髪" }));
        }

        [TestCase("J_Sec_L_Bust1")]
        [TestCase("J_Sec_R_Bust2")]
        [TestCase("左胸")]
        [TestCase("右胸上")]
        [TestCase("leftbreastlower")]
        [TestCase("Breast_L")]
        [TestCase("Oppai_R")]
        public void SwayParts_PutTheBreastsInTheAppsOwnPart(string bone)
        {
            Assert.That(SwayParts.KeyOf(bone), Is.EqualTo(SwayParts.Other));
        }

        [TestCase("leftbreastリボン1_1", "leftbreastリボン")]
        [TestCase("胸リボン_1-1_L", "胸リボン")]
        [TestCase("胸元フリル", "胸元フリル")]
        [TestCase("Chest_Cloth", "Chest_Cloth")]
        [TestCase("_other", "other")]
        public void SwayParts_KeepWhatIsWornOnTheChest_AndNoBoneNameGivesTheAppsPart(string bone, string part)
        {
            Assert.That(SwayParts.KeyOf(bone), Is.EqualTo(part));
        }

        [Test]
        public void SwayParts_ListTheAppsOwnPartLast_AndItsTuningReachesItsChains()
        {
            string[] bones = { "J_Sec_L_Bust1", "髪1", "J_Sec_R_Bust1", "耳_L" };
            Assert.That(SwayParts.Of(bones), Is.EqualTo(new[] { "髪", "耳", SwayParts.Other }));
            SwayTuning tuning = new SwayTuning().WithPart(SwayParts.Other, -0.5f, 0.5f);
            Assert.That(tuning.For(SwayParts.KeyOf("J_Sec_R_Bust1")).Softness, Is.EqualTo(-0.5f).Within(1e-6f));
            Assert.That(tuning.For(SwayParts.KeyOf("J_Sec_R_Bust1")).Weight, Is.EqualTo(0.5f).Within(1e-6f));
            Assert.That(tuning.For(SwayParts.KeyOf("髪1")).IsNeutral, Is.True);
        }

        [Test]
        public void SwayTuning_MovesABreastPartSavedByItsName_IntoTheAppsOwnPart()
        {
            var saved = new SwayTuning
            {
                Parts = new Dictionary<string, SwayTuning>
                {
                    ["leftbreast"] = new SwayTuning { Softness = 0.6f },
                    ["J_Sec_Bust"] = new SwayTuning { Softness = 0.4f },
                    ["髪"] = new SwayTuning { Weight = 0.2f },
                },
            };

            SwayTuning read = SwayTuning.Normalized(saved);
            Assert.That(read.Parts.Keys, Is.EquivalentTo(new[] { "髪", SwayParts.Other }));
            Assert.That(read.PartOf(SwayParts.Other).Softness, Is.EqualTo(0.4f).Within(1e-6f), "of several, the first by name");

            saved.Parts[SwayParts.Other] = new SwayTuning { Softness = -0.3f };
            Assert.That(SwayTuning.Normalized(saved).PartOf(SwayParts.Other).Softness, Is.EqualTo(-0.3f).Within(1e-6f), "a change made to Other stays");
            Assert.That(SwayTuning.Normalized(saved).WithPart(SwayParts.Other, 0f, 0f).Parts.Keys, Is.EquivalentTo(new[] { "髪" }), "reset stays reset");
        }

        private sealed class FakeLoader : IAvatarLoader, IAvatarVariantLoader, IAvatarOutfitLoader
        {
            private readonly List<FakeModel> _made = new List<FakeModel>();

            /// <summary>What an outfit package holds for the avatar.</summary>
            public List<OutfitCandidate> OutfitCandidates { get; } = new List<OutfitCandidate>();

            public Task<OutfitScan> FindOutfitsAsync(string path, OutfitTarget target, CancellationToken cancellationToken)
            {
                Assert.That(File.Exists(path), Is.True, "scanned from the stored copy");
                return Task.FromResult(new OutfitScan(OutfitCandidates.ToList(), new[] { "Terms.txt" }));
            }

            public async Task<IAvatarModel> LoadAsync(string path, string variant, IReadOnlyList<OutfitRequest> outfits, CancellationToken cancellationToken)
            {
                var model = (FakeModel)await LoadAsync(path, cancellationToken);
                model.Outfits = outfits
                    .Select(r => new OutfitLoadState(r.OutfitId, true, 10, 0, new[] { new OutfitShapeState("Shrink", true, AvatarOutfits.IsOn(r.Shapes, "Shrink")) }))
                    .ToList();
                return model;
            }

            /// <summary>The avatars the file holds; empty for a file of one, as a VRM file.</summary>
            public List<AvatarCandidate> Variants { get; } = new List<AvatarCandidate>();

            /// <summary>The variant each load asked for, null for the plain load.</summary>
            public List<string> LoadedVariants { get; } = new List<string>();

            public Task<IReadOnlyList<AvatarCandidate>> FindVariantsAsync(string path, CancellationToken cancellationToken)
            {
                IReadOnlyList<AvatarCandidate> found = Variants.Count > 0
                    ? Variants
                    : new[] { new AvatarCandidate("only", "Only", "Assets/Only.prefab", false, new AvatarImportReport(new[] { new AvatarImportFinding(AvatarImportTopic.HumanBones, 55, string.Empty) }, new AvatarImportFinding[0])) };
                return Task.FromResult(found);
            }

            public Task<IAvatarModel> LoadAsync(string path, string variant, CancellationToken cancellationToken)
            {
                LoadedVariants.Add(variant);
                return LoadAsync(path, cancellationToken);
            }

            public Exception Failure { get; set; }

            /// <summary>Models made from now on throw when asked for a bone, as a broken rig would.</summary>
            public bool BrokenRig { get; set; }

            public FakeModel Last => _made.Count == 0 ? null : _made[_made.Count - 1];

            public string Format => "vrm";

            public IReadOnlyList<string> Extensions { get; } = new[] { ".vrm" };

            public Task<IAvatarModel> LoadAsync(string path, CancellationToken cancellationToken)
            {
                if (Failure != null)
                {
                    throw Failure;
                }

                var model = new FakeModel(new AvatarModelInfo("Fake", "vrm", "1.0", false, null, null)) { BrokenRig = BrokenRig };
                _made.Add(model);
                return Task.FromResult<IAvatarModel>(model);
            }

            public void DestroyAll()
            {
                foreach (FakeModel model in _made)
                {
                    model.Dispose();
                }
            }
        }

        private sealed class FakeModel : IAvatarModel, IAvatarRig, IAvatarExpressions, IAvatarSway, IAvatarExpressionChoices, IAvatarAppearance, IAvatarOutfits
        {
            public IReadOnlyList<OutfitLoadState> Outfits { get; set; } = Array.Empty<OutfitLoadState>();

            public Dictionary<string, MaterialLookOverride> Looks { get; } = new Dictionary<string, MaterialLookOverride>();

            public Dictionary<string, bool> Shown { get; } = new Dictionary<string, bool> { ["Coat"] = true };

            public IReadOnlyList<AvatarMaterialState> Materials => new[]
            {
                new AvatarMaterialState("m1", "Body", MaterialLookOverride.ShaderOf(Looks.TryGetValue("m1", out MaterialLookOverride o) ? o?.Shader : null) ?? AvatarShaderChoice.Toon, 1f, 0f, 0f, Looks.ContainsKey("m1")),
            };

            public IReadOnlyList<AvatarMeshState> Meshes => Shown.Select(p => new AvatarMeshState(p.Key, p.Key, p.Value)).ToList();

            public void SetMaterial(string key, MaterialLookOverride change)
            {
                if (change == null)
                {
                    Looks.Remove(key);
                }
                else
                {
                    Looks[key] = change;
                }
            }

            public void SetMeshShown(string path, bool shown)
            {
                Shown[path] = shown;
            }

            private readonly Dictionary<AvatarExpression, string> _clips = new Dictionary<AvatarExpression, string> { [AvatarExpression.Happy] = "smile" };

            private readonly GameObject _root = new GameObject("FakeAvatar");

            public FakeModel(AvatarModelInfo info)
            {
                Info = info;
                Child = new GameObject("Part");
                Child.transform.SetParent(_root.transform, false);
            }

            public GameObject Child { get; }

            public bool Visible { get; private set; }

            public bool Disposed { get; private set; }

            public bool BrokenRig { get; set; }

            public Dictionary<AvatarBone, Quaternion> Rotations { get; } = new Dictionary<AvatarBone, Quaternion>();

            public Transform Root => _root.transform;

            public IAvatarRig Rig => this;

            public IAvatarExpressions Expressions => this;

            public IAvatarFaceShapes FaceShapes => null;

            public AvatarBodyShape BodyShape => null;

            public AvatarModelInfo Info { get; }

            public IReadOnlyList<string> CustomNames { get; } = Array.Empty<string>();

            public bool Has(AvatarBone bone)
            {
                if (BrokenRig)
                {
                    throw new InvalidOperationException("The rig is broken.");
                }

                return true;
            }

            public float BoneLength(AvatarBone bone)
            {
                return 0.3f;
            }

            public void SetRotation(AvatarBone bone, Quaternion rotation)
            {
                Rotations[bone] = rotation;
            }

            public bool TryGetRotation(AvatarBone bone, out Quaternion rotation)
            {
                return Rotations.TryGetValue(bone, out rotation);
            }

            public void SetRootPosition(Vector3 position)
            {
            }

            public void ResetPose()
            {
                Rotations.Clear();
            }

            public bool Has(AvatarExpression expression)
            {
                return true;
            }

            public void SetWeight(AvatarExpression expression, float weight)
            {
            }

            public void SetLook(float yaw, float pitch)
            {
            }

            public void SetVisible(bool visible)
            {
                Visible = visible;
            }

            public bool HasSway => true;

            public IReadOnlyList<string> SwayParts { get; } = new[] { "Hair", "Ear" };

            public SwayTuning Sway { get; private set; }

            public void SetSway(SwayTuning tuning)
            {
                Sway = tuning;
            }

            public IReadOnlyList<AvatarExpression> Choosable { get; } = new[] { AvatarExpression.Happy, AvatarExpression.Sad };

            public IReadOnlyList<string> Clips { get; } = new[] { "grin", "smile" };

            public string ClipOf(AvatarExpression expression)
            {
                return _clips.TryGetValue(expression, out string clip) ? clip : null;
            }

            public void SetClip(AvatarExpression expression, string clip)
            {
                _clips[expression] = clip != null && ((IList<string>)Clips).Contains(clip) ? clip : null;
            }

            public void Apply()
            {
            }

            public void Dispose()
            {
                Disposed = true;
                if (_root != null)
                {
                    UnityEngine.Object.DestroyImmediate(_root);
                }
            }
        }
    
        private sealed class ManualClock : IMonotonicClock
        {
            public double Seconds { get; set; }

            public long Frequency => 1_000_000;

            public long GetTimestamp()
            {
                return (long)(Seconds * Frequency);
            }

            public TimeSpan GetElapsed(long startTimestamp, long endTimestamp)
            {
                return TimeSpan.FromSeconds((endTimestamp - startTimestamp) / (double)Frequency);
            }
        }

        private sealed class FakeTracking : ITrackingSource
        {
            private readonly ObservableValue<TrackingState> _state = new ObservableValue<TrackingState>(TrackingState.Running);
            private readonly ObservableValue<TrackingProblem> _problem = new ObservableValue<TrackingProblem>(TrackingProblem.None);
            private readonly ObservableValue<TrackingOptions> _options = new ObservableValue<TrackingOptions>(TrackingOptions.Default);

            public IReadOnlyObservable<TrackingState> State => _state;

            public IReadOnlyObservable<TrackingProblem> Problem => _problem;

            public TrackingRegions Supported => TrackingRegions.All;

            public IReadOnlyObservable<TrackingOptions> Options => _options;

            public double ObservationsPerSecond => 30;

            public TrackingFrame Current { get; } = new TrackingFrame();

            public void Start()
            {
            }

            public void Stop()
            {
            }

            public void SetOptions(TrackingOptions options)
            {
                _options.Value = options;
            }
        }
    }
}
