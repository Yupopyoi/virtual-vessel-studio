using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.Outfits;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>The pure parts of wearing outfits (avatar outfits detailed design 6, 7, 14).</summary>
    public sealed class OutfitTests
    {
        [TestCase("Hips", "", "", "Hips")]
        [TestCase("Cloth_Hips", "Cloth_", "", "Hips")]
        [TestCase("Hips.001", "", ".001", "Hips")]
        [TestCase("Hips", "Cloth_", "", null)]
        [TestCase("Hips", "", ".001", null)]
        [TestCase("ab", "ab", "b", null)]
        public void StripName_RemovesThePrefixAndSuffix_OrMatchesNothingWithoutThem(string name, string prefix, string suffix, string expected)
        {
            Assert.That(OutfitAssembler.StripName(name, prefix, suffix), Is.EqualTo(expected));
        }

        [Test]
        public void Infer_FindsTheHipsByName_AndTakesThePrefixAndSuffixFromIt()
        {
            string[] outfit = { "Armature.001", "Armature.001/Armature", "Armature.001/Armature/C_Hips_R", "Armature.001/Armature/C_Hips_R/C_Spine_R", "Body" };

            OutfitMerge merge = OutfitInference.Infer(outfit, "Armature/Hips");

            Assert.That(merge.OutfitPath, Is.EqualTo("Armature.001/Armature"));
            Assert.That(merge.AvatarPath, Is.EqualTo("Armature"));
            Assert.That(merge.Prefix, Is.EqualTo("C_"));
            Assert.That(merge.Suffix, Is.EqualTo("_R"));
        }

        [Test]
        public void Infer_PrefersTheExactName_AndFindsNothingWithoutHips()
        {
            string[] outfit = { "Armature", "Armature/Hips", "Armature/Hips/HipsCloth" };

            Assert.That(OutfitInference.Infer(outfit, "Armature/Hips").Prefix, Is.Empty);
            Assert.That(OutfitInference.Infer(new[] { "Hat", "Hat/Ribbon" }, "Armature/Hips"), Is.Null);
            Assert.That(OutfitInference.Infer(outfit, null), Is.Null);
        }

        [Test]
        public void Infer_TakesTheHipsUnderWhichMostBonesFit_OverAShallowerStubChain()
        {
            string[] outfit =
            {
                "Armature", "Armature/Hips", "Armature/Hips/Spine",
                "Armature/A1", "Armature/A1/A2", "Armature/A1/A2/Hips", "Armature/A1/A2/Hips/Spine", "Armature/A1/A2/Hips/Upper Leg.L", "Armature/A1/A2/Hips/Upper Leg.R",
            };
            var avatar = new HashSet<string> { "Armature", "Armature/Hips", "Armature/Hips/Spine", "Armature/Hips/Upper Leg.L", "Armature/Hips/Upper Leg.R" };

            Assert.That(OutfitInference.Infer(outfit, "Armature/Hips", avatar).OutfitPath, Is.EqualTo("Armature/A1/A2"));
            Assert.That(OutfitInference.Infer(outfit, "Armature/Hips").OutfitPath, Is.EqualTo("Armature"), "without the avatar's names, the shallowest");
            Assert.That(OutfitInference.MatchedCount(outfit, new OutfitMerge("Armature/A1/A2", "Armature", "", ""), avatar), Is.EqualTo(4));
        }

        [Test]
        public void Match_IsTheShareOfBonesUnderTheMergeAtTheAvatarsPlaces()
        {
            string[] outfit = { "Armature", "Armature/Hips", "Armature/Hips/Spine", "Armature/Hips/Skirt", "Armature/Hips/Skirt/Skirt_end" };
            var merge = new OutfitMerge("Armature", "Armature", string.Empty, string.Empty);

            float match = OutfitInference.Match(outfit, merge, new HashSet<string> { "Armature", "Armature/Hips", "Armature/Hips/Spine", "Armature/Spine" });
            int nested = OutfitInference.MatchedCount(new[] { "Armature", "Armature/Root", "Armature/Root/Hips" }, merge, new HashSet<string> { "Armature/Hips" });

            Assert.That(match, Is.EqualTo(0.5f), "Hips and Spine of four bones");
            Assert.That(nested, Is.Zero, "a name fits only at the same place as the avatar's");
        }

        [Test]
        public void Moved_AndWithoutMoved_DropTheTrianglesWithAMovedVertex()
        {
            Vector3[] deltas = { Vector3.zero, new Vector3(0f, 0.02f, 0f), new Vector3(0.005f, 0f, 0f), Vector3.zero };
            int[] triangles = { 0, 2, 3, 0, 1, 3 };

            bool[] moved = OutfitShapes.Moved(deltas, 0.01f);
            int[] kept = OutfitShapes.WithoutMoved(triangles, moved);

            Assert.That(moved, Is.EqualTo(new[] { false, true, false, false }));
            Assert.That(kept, Is.EqualTo(new[] { 0, 2, 3 }));
            Assert.That(triangles, Is.EqualTo(new[] { 0, 2, 3, 0, 1, 3 }), "the input is not changed");
        }

        [Test]
        public void ProfileChanges_ReturnNewProfiles_AndLeaveTheOldOnesAsTheyWere()
        {
            var profile = new AvatarProfile { AvatarId = "a" };
            AvatarOutfit outfit = Outfit("1");

            AvatarProfile added = AvatarOutfits.With(profile, outfit);
            AvatarProfile off = AvatarOutfits.Worn(added, "1", false);
            AvatarProfile shape = AvatarOutfits.WithShape(off, "1", "Shrink_Chest", false);
            AvatarProfile shapeBack = AvatarOutfits.WithShape(shape, "1", "Shrink_Chest", true);
            AvatarProfile removed = AvatarOutfits.Without(shapeBack, "1");

            Assert.That(profile.Outfits, Is.Empty);
            Assert.That(added.Outfits.Single().Worn, Is.True);
            Assert.That(off.Outfits.Single().Worn, Is.False);
            Assert.That(added.Outfits.Single().Worn, Is.True, "the earlier profile keeps its outfit worn");
            Assert.That(shape.Outfits.Single().Shapes["Shrink_Chest"], Is.EqualTo(0f));
            Assert.That(shapeBack.Outfits.Single().Shapes, Is.Empty, "on is the outfit's default, so it is not kept");
            Assert.That(removed.Outfits, Is.Empty);
        }

        [Test]
        public void Requests_AreTheWornOutfitsWhoseFilesExist_OldestFirst()
        {
            var profile = new AvatarProfile { AvatarId = "a" };
            profile.Outfits.Add(Outfit("11111111111111111111111111111111"));
            AvatarOutfit off = Outfit("22222222222222222222222222222222");
            off.Worn = false;
            profile.Outfits.Add(off);
            profile.Outfits.Add(Outfit("33333333333333333333333333333333"));
            AvatarOutfit notAnId = Outfit("../elsewhere");
            profile.Outfits.Add(notAnId);
            AvatarOutfit shaped = Outfit("44444444444444444444444444444444");
            shaped.Shapes["Shrink"] = 0f;
            profile.Outfits.Add(shaped);

            IReadOnlyList<OutfitRequest> requests = AvatarOutfits.Requests(profile, id => "outfits/" + id, id => !id.StartsWith("3", StringComparison.Ordinal));

            Assert.That(requests.Select(r => r.OutfitId), Is.EqualTo(new[] { "11111111111111111111111111111111", "44444444444444444444444444444444" }));
            Assert.That(requests[0].Path, Is.EqualTo("outfits/11111111111111111111111111111111"));
            Assert.That(requests[0].PrefabGuid, Is.EqualTo("prefab"));
            Assert.That(requests[1].Shapes["Shrink"], Is.EqualTo(0f));
        }

        [Test]
        public void Views_TellWornOffFailedMissingAndLoading_AndShowTheShapesOfWornOnes()
        {
            var profile = new AvatarProfile { AvatarId = "a" };
            profile.Outfits.Add(Outfit("worn"));
            AvatarOutfit off = Outfit("off");
            off.Worn = false;
            profile.Outfits.Add(off);
            profile.Outfits.Add(Outfit("failed"));
            profile.Outfits.Add(Outfit("missing"));
            profile.Outfits.Add(Outfit("loading"));
            var states = new[]
            {
                new OutfitLoadState("worn", true, 40, 3, new[] { new OutfitShapeState("Shrink", true, false) }),
                OutfitLoadState.Failed("failed", "broken"),
            };

            IReadOnlyList<AvatarOutfitView> views = AvatarOutfits.Views(profile, states, id => id != "missing");

            Assert.That(views.Select(v => v.Status), Is.EqualTo(new[] { AvatarOutfitStatus.Worn, AvatarOutfitStatus.Off, AvatarOutfitStatus.Failed, AvatarOutfitStatus.Missing, AvatarOutfitStatus.Loading }), "One just put on, before the avatar has loaded with it, is loading.");
            Assert.That(views[0].Shapes.Single().Shape, Is.EqualTo("Shrink"));
            Assert.That(views[0].Shapes.Single().Deletes, Is.True);
            Assert.That(views[0].Shapes.Single().On, Is.False);
            Assert.That(views[2].Shapes, Is.Empty);
            Assert.That(views[0].DisplayName, Is.EqualTo("Outfit worn"));
        }

        [Test]
        public void CreateOutfit_NamesItByThePrefab_OrElseByTheFile()
        {
            var report = new AvatarImportReport(Array.Empty<AvatarImportFinding>(), Array.Empty<AvatarImportFinding>());
            var now = new DateTimeOffset(2026, 12, 4, 1, 2, 3, TimeSpan.FromHours(9));

            AvatarOutfit named = OutfitImporter.CreateOutfit("id", new OutfitCandidate("guid", " Cloth ", "Assets/Cloth.prefab", 1f, report), "dress.unitypackage", "hash", now);
            AvatarOutfit unnamed = OutfitImporter.CreateOutfit("id", new OutfitCandidate("guid", "", "", 1f, report), "dress.unitypackage", "hash", now);

            Assert.That(named.DisplayName, Is.EqualTo("Cloth"));
            Assert.That(named.PrefabGuid, Is.EqualTo("guid"));
            Assert.That(named.ImportedAt, Is.EqualTo("2026-12-03T16:02:03Z"));
            Assert.That(named.Worn, Is.True);
            Assert.That(unnamed.DisplayName, Is.EqualTo("dress"));
        }

        [Test]
        public void ProblemOf_TellsUnreadablePackagesFromStorageFailures()
        {
            Assert.That(OutfitImporter.ProblemOf(new AvatarLoadException(AvatarProblem.NotPackage, "x")), Is.EqualTo(OutfitProblem.NotPackage));
            Assert.That(OutfitImporter.ProblemOf(new FileNotFoundException()), Is.EqualTo(OutfitProblem.NotPackage));
            Assert.That(OutfitImporter.ProblemOf(new IOException()), Is.EqualTo(OutfitProblem.StorageFailed));
            Assert.That(OutfitImporter.ProblemOf(new InvalidOperationException()), Is.EqualTo(OutfitProblem.LoadFailed));
        }

        [Test]
        public void Profile_ReadsWithoutOutfits_AndClonesThemDeeply()
        {
            var profile = new AvatarProfile { AvatarId = "a", Outfits = null };

            AvatarProfile copy = profile.Clone();
            copy.Outfits.Add(Outfit("1"));
            AvatarProfile second = copy.Clone();
            second.Outfits[0].Shapes["x"] = 0f;

            Assert.That(copy.Outfits.Single().Shapes, Is.Empty);
        }

        private static AvatarOutfit Outfit(string id)
        {
            return new AvatarOutfit { OutfitId = id, DisplayName = "Outfit " + id, PrefabGuid = "prefab", Sha256 = "sha-" + id };
        }
    }
}
