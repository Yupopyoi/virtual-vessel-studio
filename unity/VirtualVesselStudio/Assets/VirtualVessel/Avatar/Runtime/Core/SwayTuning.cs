using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The user's change to an avatar's secondary motion (hair, clothes), kept in its avatar-profile.json
    /// (VRChat avatar import detailed design 6.11, 7.3). Each value runs from -1 to 1; 0 leaves the model
    /// author's values as they are.
    /// </summary>
    public sealed class SwayTuning : IEquatable<SwayTuning>
    {
        public const float Min = -1f;
        public const float Max = 1f;

        // At the ends the softness multiplies or divides the motion by about 2.8 (2^1.5).
        private const float SoftnessOctaves = 1.5f;

        /// <summary>Higher sways more and longer; lower is stiffer and settles sooner.</summary>
        public float Softness { get; set; }

        /// <summary>Higher hangs down more.</summary>
        public float Weight { get; set; }

        public bool IsNeutral => Softness == 0f && Weight == 0f;

        public SwayTuning Clone()
        {
            return new SwayTuning { Softness = Softness, Weight = Weight };
        }

        /// <summary>Within range, or the neutral tuning for none (a profile written before it existed). Pure.</summary>
        public static SwayTuning Normalized(SwayTuning tuning)
        {
            return new SwayTuning
            {
                Softness = Clamp(tuning?.Softness ?? 0f),
                Weight = Clamp(tuning?.Weight ?? 0f),
            };
        }

        /// <summary>
        /// A SpringBone joint's values with this tuning: softness divides the stiffness and lowers the drag by
        /// the same factor, and weight adds gravity in proportion to the stiffness, so it shows on stiff hair
        /// as on soft. Neutral returns the values unchanged. Pure.
        /// </summary>
        public static (float Stiffness, float Drag, float Gravity) Apply(float stiffness, float drag, float gravity, SwayTuning tuning)
        {
            if (tuning == null || tuning.IsNeutral)
            {
                return (stiffness, drag, gravity);
            }

            float factor = Mathf.Pow(2f, Clamp(tuning.Softness) * SoftnessOctaves);
            float softStiffness = stiffness / factor;
            float softDrag = Mathf.Clamp01(1f - (1f - drag) * factor);
            float heavier = Mathf.Max(0f, gravity + Clamp(tuning.Weight) * Mathf.Max(softStiffness, 0.5f));
            return (softStiffness, softDrag, heavier);
        }

        public bool Equals(SwayTuning other)
        {
            return other != null && Softness == other.Softness && Weight == other.Weight;
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as SwayTuning);
        }

        public override int GetHashCode()
        {
            return (Softness, Weight).GetHashCode();
        }

        private static float Clamp(float value)
        {
            return float.IsNaN(value) ? 0f : Mathf.Clamp(value, Min, Max);
        }
    }

    /// <summary>
    /// What the user can change on the avatar on the stream (<see cref="IAvatarService.Adjustments"/>): its
    /// sway when it has secondary motion, and its expression clips when it has any to choose from.
    /// </summary>
    public sealed class AvatarAdjustments
    {
        public AvatarAdjustments(
            bool hasSway,
            SwayTuning sway,
            IReadOnlyList<AvatarExpression> choosable,
            IReadOnlyList<string> clips,
            IReadOnlyDictionary<AvatarExpression, string> chosen,
            IReadOnlyList<AvatarMaterialState> materials = null,
            IReadOnlyList<AvatarMeshState> meshes = null)
        {
            Materials = materials ?? Array.Empty<AvatarMaterialState>();
            Meshes = meshes ?? Array.Empty<AvatarMeshState>();
            HasSway = hasSway;
            Sway = SwayTuning.Normalized(sway);
            Choosable = choosable ?? Array.Empty<AvatarExpression>();
            Clips = clips ?? Array.Empty<string>();
            Chosen = chosen ?? new Dictionary<AvatarExpression, string>();
        }

        public bool HasSway { get; }

        public SwayTuning Sway { get; }

        /// <summary>The expressions the user chooses clips for; empty when the model has no clips.</summary>
        public IReadOnlyList<AvatarExpression> Choosable { get; }

        public IReadOnlyList<string> Clips { get; }

        /// <summary>The clip each of <see cref="Choosable"/> shows; null for none.</summary>
        public IReadOnlyDictionary<AvatarExpression, string> Chosen { get; }

        /// <summary>The materials whose look the user can change; empty when the model offers none (VRM).</summary>
        public IReadOnlyList<AvatarMaterialState> Materials { get; }

        /// <summary>The meshes the user can show or hide; empty when the model offers none (VRM).</summary>
        public IReadOnlyList<AvatarMeshState> Meshes { get; }

        /// <summary>
        /// The adjustments of <paramref name="model"/>, with the sway kept in its profile. Reads the model and
        /// changes nothing.
        /// </summary>
        public static AvatarAdjustments Of(IAvatarModel model, SwayTuning sway)
        {
            var swayable = model as IAvatarSway;
            var choices = model?.Expressions as IAvatarExpressionChoices;
            var chosen = new Dictionary<AvatarExpression, string>();
            bool hasClips = choices != null && choices.Clips.Count > 0;
            if (hasClips)
            {
                foreach (AvatarExpression expression in choices.Choosable)
                {
                    chosen[expression] = choices.ClipOf(expression);
                }
            }

            var appearance = model as IAvatarAppearance;
            return new AvatarAdjustments(
                swayable != null && swayable.HasSway,
                sway,
                hasClips ? choices.Choosable : null,
                hasClips ? choices.Clips : null,
                chosen,
                appearance?.Materials,
                appearance?.Meshes);
        }
    }

    /// <summary>A model whose secondary motion the user can tune (<see cref="SwayTuning"/>). Main thread only.</summary>
    public interface IAvatarSway
    {
        /// <summary>Whether the model has any secondary motion to tune.</summary>
        bool HasSway { get; }

        void SetSway(SwayTuning tuning);
    }

    /// <summary>
    /// A model whose standard expressions come from clips the user can choose (VRChat avatar import detailed
    /// design 6.8): each of <see cref="Choosable"/> shows one of <see cref="Clips"/>, or none. Main thread only.
    /// </summary>
    public interface IAvatarExpressionChoices
    {
        /// <summary>The expressions the user chooses for: those tracking drives.</summary>
        IReadOnlyList<AvatarExpression> Choosable { get; }

        /// <summary>The model's clips that move its face, by the names their authors gave.</summary>
        IReadOnlyList<string> Clips { get; }

        /// <summary>The clip <paramref name="expression"/> shows, or null for none.</summary>
        string ClipOf(AvatarExpression expression);

        /// <summary>Shows <paramref name="clip"/> for <paramref name="expression"/>; null or an unknown name shows none.</summary>
        void SetClip(AvatarExpression expression, string clip);
    }
}
