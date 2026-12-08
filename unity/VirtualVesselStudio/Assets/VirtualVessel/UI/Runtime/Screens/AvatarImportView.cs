using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Controls;
using VirtualVessel.UI.Localization;

namespace VirtualVessel.UI.Screens
{
    /// <summary>The text of registering a unitypackage (setup.md 5.2; VRChat avatar import detailed design 11).</summary>
    [StringKeys]
    public static class AvatarImportStrings
    {
        public const string ChooseTitle = "setup.avatar.choose.title";
        public const string ChooseBody = "setup.avatar.choose.body";
        public const string ChooseButton = "setup.avatar.choose.button";
        public const string CheckTitle = "setup.avatar.check.title";
        public const string Readable = "setup.avatar.check.readable";
        public const string Unreadable = "setup.avatar.check.unreadable";
        public const string Notice = "setup.avatar.check.notice";
        public const string TermsFiles = "setup.avatar.check.termsfiles";
        public const string ProblemNotPackage = "setup.avatar.problem.notpackage";
        public const string ProblemNoAvatar = "setup.avatar.problem.noavatar";
        public const string ProblemNotHumanoid = "setup.avatar.problem.nothumanoid";
        public const string TopicHumanBones = "setup.avatar.topic.humanbones";
        public const string TopicMissingRequiredBones = "setup.avatar.topic.missingrequiredbones";
        public const string TopicMouthShapes = "setup.avatar.topic.mouthshapes";
        public const string TopicMouthNotShapes = "setup.avatar.topic.mouthnotshapes";
        public const string TopicBlink = "setup.avatar.topic.blink";
        public const string TopicEyeBones = "setup.avatar.topic.eyebones";
        public const string TopicExpressionClips = "setup.avatar.topic.expressionclips";
        public const string TopicSecondaryMotion = "setup.avatar.topic.secondarymotion";
        public const string TopicSecondaryMotionColliders = "setup.avatar.topic.secondarymotioncolliders";
        public const string TopicConstraints = "setup.avatar.topic.constraints";
        public const string TopicUnsupportedConstraints = "setup.avatar.topic.unsupportedconstraints";
        public const string TopicMaterialsAsMade = "setup.avatar.topic.materialsasmade";
        public const string TopicMaterialsClose = "setup.avatar.topic.materialsclose";
        public const string TopicMaterialsApproximate = "setup.avatar.topic.materialsapproximate";
        public const string TopicMaterialsUnknown = "setup.avatar.topic.materialsunknown";
        public const string TopicUnreadableTextures = "setup.avatar.topic.unreadabletextures";
        public const string TopicOtherToolComponents = "setup.avatar.topic.othertoolcomponents";
        public const string TopicContacts = "setup.avatar.topic.contacts";
        public const string TopicMissingReferences = "setup.avatar.topic.missingreferences";
        public const string TopicOutfitBones = "setup.avatar.topic.outfitbones";
        public const string TopicOutfitBodyShapes = "setup.avatar.topic.outfitbodyshapes";
        public const string TopicOutfitFaceShapes = "setup.avatar.topic.outfitfaceshapes";
        public const string TopicOutfitAnimations = "setup.avatar.topic.outfitanimations";
        public const string TopicOutfitMenus = "setup.avatar.topic.outfitmenus";
        public const string TopicOutfitOtherFeatures = "setup.avatar.topic.outfitotherfeatures";
    }

    /// <summary>
    /// What registering a unitypackage shows (setup.md 5.2): the choice among the package's avatars, and what the
    /// chosen one can and cannot use, with the reminder to read its terms, as unitypackages carry no conditions.
    /// </summary>
    public static class AvatarImportView
    {
        public const string ReportClass = "vv-avatar-report";
        public const string HeadingClass = ReportClass + "__heading";
        public const string LineClass = ReportClass + "__line";

        private static readonly Dictionary<AvatarImportTopic, string> s_topicKeys = new Dictionary<AvatarImportTopic, string>
        {
            [AvatarImportTopic.HumanBones] = AvatarImportStrings.TopicHumanBones,
            [AvatarImportTopic.MissingRequiredBones] = AvatarImportStrings.TopicMissingRequiredBones,
            [AvatarImportTopic.NotHumanoid] = AvatarImportStrings.ProblemNotHumanoid,
            [AvatarImportTopic.MouthShapes] = AvatarImportStrings.TopicMouthShapes,
            [AvatarImportTopic.MouthNotShapes] = AvatarImportStrings.TopicMouthNotShapes,
            [AvatarImportTopic.Blink] = AvatarImportStrings.TopicBlink,
            [AvatarImportTopic.EyeBones] = AvatarImportStrings.TopicEyeBones,
            [AvatarImportTopic.ExpressionClips] = AvatarImportStrings.TopicExpressionClips,
            [AvatarImportTopic.SecondaryMotion] = AvatarImportStrings.TopicSecondaryMotion,
            [AvatarImportTopic.SecondaryMotionColliders] = AvatarImportStrings.TopicSecondaryMotionColliders,
            [AvatarImportTopic.Constraints] = AvatarImportStrings.TopicConstraints,
            [AvatarImportTopic.UnsupportedConstraints] = AvatarImportStrings.TopicUnsupportedConstraints,
            [AvatarImportTopic.MaterialsAsMade] = AvatarImportStrings.TopicMaterialsAsMade,
            [AvatarImportTopic.MaterialsClose] = AvatarImportStrings.TopicMaterialsClose,
            [AvatarImportTopic.MaterialsApproximate] = AvatarImportStrings.TopicMaterialsApproximate,
            [AvatarImportTopic.MaterialsUnknown] = AvatarImportStrings.TopicMaterialsUnknown,
            [AvatarImportTopic.UnreadableTextures] = AvatarImportStrings.TopicUnreadableTextures,
            [AvatarImportTopic.OtherToolComponents] = AvatarImportStrings.TopicOtherToolComponents,
            [AvatarImportTopic.Contacts] = AvatarImportStrings.TopicContacts,
            [AvatarImportTopic.MissingReferences] = AvatarImportStrings.TopicMissingReferences,
            [AvatarImportTopic.OutfitBones] = AvatarImportStrings.TopicOutfitBones,
            [AvatarImportTopic.OutfitBodyShapes] = AvatarImportStrings.TopicOutfitBodyShapes,
            [AvatarImportTopic.OutfitFaceShapes] = AvatarImportStrings.TopicOutfitFaceShapes,
            [AvatarImportTopic.OutfitAnimations] = AvatarImportStrings.TopicOutfitAnimations,
            [AvatarImportTopic.OutfitMenus] = AvatarImportStrings.TopicOutfitMenus,
            [AvatarImportTopic.OutfitOtherFeatures] = AvatarImportStrings.TopicOutfitOtherFeatures,
        };

        /// <summary>The line of each finding: its text key and count, in the report's order. Pure.</summary>
        public static IReadOnlyList<(string Key, int Count)> Lines(IReadOnlyList<AvatarImportFinding> findings)
        {
            return (findings ?? Array.Empty<AvatarImportFinding>())
                .Where(f => s_topicKeys.ContainsKey(f.Topic))
                .Select(f => (s_topicKeys[f.Topic], f.Count))
                .ToList();
        }

        /// <summary>
        /// The report of <paramref name="info"/> for the registration dialog: a heading, what can be used, what
        /// cannot yet, and the files that look like terms. Developer detail is never shown.
        /// </summary>
        public static VisualElement Report(AvatarModelInfo info, ILocalizer localizer)
        {
            return Report(info.Report, info.TermsFiles, localizer);
        }

        /// <summary>The same report for an outfit, or anything else read from a package (avatar outfits detailed design 8.1).</summary>
        public static VisualElement Report(AvatarImportReport findings, IReadOnlyList<string> termsFiles, ILocalizer localizer)
        {
            var report = new ScrollView(ScrollViewMode.Vertical);
            report.AddToClassList(ReportClass);
            report.Add(Ui.Text(AvatarImportStrings.CheckTitle, "vv-bold", HeadingClass));
            AddGroup(report, AvatarImportStrings.Readable, Lines(findings?.Readable), localizer);
            AddGroup(report, AvatarImportStrings.Unreadable, Lines(findings?.Unreadable), localizer);
            if (termsFiles != null && termsFiles.Count > 0)
            {
                // File names are the author's, shown as written.
                var terms = new Label(Text(localizer, AvatarImportStrings.TermsFiles, ("names", string.Join(", ", termsFiles)))) { enableRichText = false };
                terms.AddToClassList("vv-text-body");
                terms.AddToClassList(LineClass);
                report.Add(terms);
            }

            return report;
        }

        /// <summary>The choice among a package's avatars, the full versions first; the first is chosen.</summary>
        public static SelectField Choice(IReadOnlyList<AvatarCandidate> candidates)
        {
            SelectField select = Ui.Select(null);

            // Prefab names are the author's and are not translated.
            select.SetChoices(candidates.Select(c => SelectChoice.FromText(c.Id, c.Name)));
            select.SetValueWithoutNotify(candidates.Count > 0 ? candidates[0].Id : string.Empty);
            return select;
        }

        private static void AddGroup(VisualElement into, string headingKey, IReadOnlyList<(string Key, int Count)> lines, ILocalizer localizer)
        {
            if (lines.Count == 0)
            {
                return;
            }

            into.Add(Ui.Text(headingKey, "vv-text-body", HeadingClass));
            foreach ((string key, int count) in lines)
            {
                var line = new Label(Text(localizer, key, ("count", count)));
                line.AddToClassList("vv-text-body");
                line.AddToClassList(LineClass);
                into.Add(line);
            }
        }

        private static string Text(ILocalizer localizer, string key, params (string Name, object Value)[] args)
        {
            return KeyedText.Resolve(localizer, key, args);
        }
    }
}
