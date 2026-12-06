using System.Collections.Generic;

namespace VirtualVessel.Avatar.Mmd
{
    /// <summary>
    /// What an MMD model can use, for the registration dialog. A PMX file states no conditions of use, so
    /// the dialog shows this with the reminder to read the model's terms, as for a unitypackage.
    /// </summary>
    internal static class MmdReport
    {
        private static readonly AvatarExpression[] s_mouth =
        {
            AvatarExpression.Aa, AvatarExpression.Ih, AvatarExpression.Ou, AvatarExpression.Ee, AvatarExpression.Oh,
        };

        private static readonly AvatarExpression[] s_moods =
        {
            AvatarExpression.Happy, AvatarExpression.Angry, AvatarExpression.Sad, AvatarExpression.Relaxed, AvatarExpression.Surprised,
        };

        /// <summary>
        /// The report from what was read: mapped bones, the expressions found, whether the eyes turn, rigid
        /// bodies that physics moves, materials, and textures that could not be read. Pure.
        /// </summary>
        public static AvatarImportReport Build(int humanBones, IAvatarExpressions expressions, bool eyes, int swaying, int materials, int missingTextures)
        {
            var readable = new List<AvatarImportFinding> { new AvatarImportFinding(AvatarImportTopic.HumanBones, humanBones, null) };
            var unreadable = new List<AvatarImportFinding>();
            int mouth = Count(expressions, s_mouth);
            if (mouth > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.MouthShapes, mouth, null));
            }
            else
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.MouthNotShapes, 0, null));
            }

            if (expressions.Has(AvatarExpression.Blink) || (expressions.Has(AvatarExpression.BlinkLeft) && expressions.Has(AvatarExpression.BlinkRight)))
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.Blink, 1, null));
            }

            if (eyes)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.EyeBones, 1, null));
            }

            int moods = Count(expressions, s_moods);
            if (moods > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.ExpressionClips, moods, null));
            }

            if (swaying > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.SecondaryMotion, swaying, null));
            }

            if (materials > 0)
            {
                readable.Add(new AvatarImportFinding(AvatarImportTopic.MaterialsClose, materials, null));
            }

            if (missingTextures > 0)
            {
                unreadable.Add(new AvatarImportFinding(AvatarImportTopic.UnreadableTextures, missingTextures, null));
            }

            return new AvatarImportReport(readable, unreadable);
        }

        private static int Count(IAvatarExpressions expressions, AvatarExpression[] wanted)
        {
            int count = 0;
            foreach (AvatarExpression expression in wanted)
            {
                if (expressions.Has(expression))
                {
                    count++;
                }
            }

            return count;
        }
    }
}
