using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// The user's change to an avatar's secondary motion (hair, clothes), kept in its avatar-profile.json
    /// (VRChat avatar import detailed design 6.11, 7.3). Each value runs from -1 to 1; 0 leaves the model
    /// author's values as they are, but for a drag below <see cref="MinDrag"/>. <see cref="Parts"/> adds a
    /// change for each part on top of the whole (avatar detailed design 6.3).
    /// </summary>
    public sealed class SwayTuning : IEquatable<SwayTuning>
    {
        public const float Min = -1f;
        public const float Max = 1f;

        /// <summary>
        /// The least drag a joint sways with. A joint with none keeps any swing it once got: otoha-chan's coat,
        /// exported with none, swung on at up to 0.19 m/s while it stood still (the user's request, 2026-12-23).
        /// VRoid's 0.05, the least the other registered avatars give and the least VRChat's PhysBones are taken
        /// as, brings a part to rest within a second or two.
        /// </summary>
        public const float MinDrag = 0.05f;

        /// <summary>
        /// How many times as wide <see cref="SwayParts.Other"/> swings at its own softness 1. Its joints only
        /// turn, and on the registered MMD model the user tried, the mesh follows them at most halfway (each
        /// vertex's weight on them is 0.6 at most), so softening them showed nothing: at 1 the chest moved
        /// 0.5 mm standing and less than before in a motion (2026-12-24, the user found no difference).
        /// Widening keeps the springs as the model author made them and makes the swing larger as drawn.
        /// </summary>
        public const float MaxSwing = 4f;

        /// <summary>
        /// How long the swing of <see cref="SwayParts.Other"/> as drawn rings until it is a tenth as wide, and
        /// how fast. The user found the breasts stopping at once (2026-12-24): the MMD model's drag of 0.6 takes
        /// a third of a swing every frame, so a swing was gone in 0.08 s. They chose about a second with two or
        /// three rebounds. The swing as drawn is a spring of its own thrown by the body's movement; the springs
        /// keep the author's values, as ringing them made a swing two to fifteen times as wide, depending on the
        /// model.
        /// </summary>
        public const float RingSeconds = 1f;

        /// <inheritdoc cref="RingSeconds"/>
        public const float RingHertz = 1.5f;

        // From this own softness of Other on, its swing as drawn is its own spring's only; below, it goes over
        // from the springs' as the softness rises, so a little softness does not change the swing at once.
        private const float FullRingSoftness = 0.25f;

        // At the ends the softness multiplies or divides the motion by about 2.8 (2^1.5).
        private const float SoftnessOctaves = 1.5f;

        /// <summary>Higher sways more and longer; lower is stiffer and settles sooner.</summary>
        public float Softness { get; set; }

        /// <summary>Higher hangs down more.</summary>
        public float Weight { get; set; }

        /// <summary>
        /// Each part's change added to the whole, by part name (<see cref="SwayParts.KeyOf"/>); a part left out
        /// sways as the whole. Parts the model in use lacks are kept: another outfit may bring them back.
        /// Empty in profiles written before parts existed.
        /// </summary>
        public Dictionary<string, SwayTuning> Parts { get; set; } = new Dictionary<string, SwayTuning>();

        /// <summary>Whether the whole leaves the author's values; says nothing about <see cref="Parts"/>.</summary>
        public bool IsNeutral => Softness == 0f && Weight == 0f;

        public SwayTuning Clone()
        {
            return Normalized(this);
        }

        /// <summary>
        /// Within range, or the neutral tuning for none (a profile written before it existed). Parts lose
        /// their own parts, and a part that changes nothing is left out, as it sways as the whole. Pure.
        /// </summary>
        public static SwayTuning Normalized(SwayTuning tuning)
        {
            var parts = new Dictionary<string, SwayTuning>();
            string moved = null;
            SwayTuning movedPart = null;
            foreach (KeyValuePair<string, SwayTuning> pair in tuning?.Parts ?? new Dictionary<string, SwayTuning>())
            {
                if (string.IsNullOrEmpty(pair.Key) || pair.Value == null)
                {
                    continue;
                }

                var part = new SwayTuning { Softness = Clamp(pair.Value.Softness), Weight = Clamp(pair.Value.Weight) };
                if (part.IsNeutral)
                {
                    continue;
                }

                // A part named after the breasts, written before they went into SwayParts.Other (2026-12-23),
                // moves there, as no model gives that name any more: of several, the first by name, and none
                // over a change already made to Other.
                if (pair.Key != SwayParts.Other && SwayParts.KeyOf(pair.Key) == SwayParts.Other)
                {
                    if (moved == null || string.CompareOrdinal(pair.Key, moved) < 0)
                    {
                        moved = pair.Key;
                        movedPart = part;
                    }

                    continue;
                }

                parts[pair.Key] = part;
            }

            if (movedPart != null && !parts.ContainsKey(SwayParts.Other))
            {
                parts[SwayParts.Other] = movedPart;
            }

            return new SwayTuning
            {
                Softness = Clamp(tuning?.Softness ?? 0f),
                Weight = Clamp(tuning?.Weight ?? 0f),
                Parts = parts,
            };
        }

        /// <summary>
        /// The change for the joints' values of <paramref name="part"/>: the whole plus the part's own, within
        /// range. The own softness of <see cref="SwayParts.Other"/> above 0 widens its swing instead
        /// (<see cref="SwingOf"/>), so it is left out here. Pure.
        /// </summary>
        public SwayTuning For(string part)
        {
            SwayTuning own = part != null && Parts != null && Parts.TryGetValue(part, out SwayTuning found) ? found : null;
            float ownSoftness = Clamp(own?.Softness ?? 0f);
            if (part == SwayParts.Other)
            {
                ownSoftness = Mathf.Min(ownSoftness, 0f);
            }

            return new SwayTuning
            {
                Softness = Clamp(Clamp(Softness) + ownSoftness),
                Weight = Clamp(Clamp(Weight) + Clamp(own?.Weight ?? 0f)),
            };
        }

        /// <summary>
        /// How many times as wide the joints of <paramref name="part"/> swing from where they rest: 1, but for
        /// <see cref="SwayParts.Other"/>, whose own softness above 0 widens its swing up to <see cref="MaxSwing"/>
        /// times at 1. Pure.
        /// </summary>
        public float SwingOf(string part)
        {
            return part == SwayParts.Other ? 1f + ((MaxSwing - 1f) * Mathf.Max(0f, PartOf(part).Softness)) : 1f;
        }

        /// <summary>
        /// How far the swing of the joints of <paramref name="part"/> as drawn has gone from the springs' over to
        /// a spring of its own (<see cref="RingSeconds"/>): 0, but for <see cref="SwayParts.Other"/>, whose own
        /// softness above 0 takes it there, all of it from a quarter. Pure.
        /// </summary>
        public float RingOf(string part)
        {
            return part == SwayParts.Other ? Mathf.Clamp01(PartOf(part).Softness / FullRingSoftness) : 0f;
        }

        /// <summary>The part's own change, neutral when it has none. Pure.</summary>
        public SwayTuning PartOf(string part)
        {
            SwayTuning own = part != null && Parts != null && Parts.TryGetValue(part, out SwayTuning found) ? found : null;
            return new SwayTuning { Softness = Clamp(own?.Softness ?? 0f), Weight = Clamp(own?.Weight ?? 0f) };
        }

        /// <summary>This tuning with <paramref name="part"/>'s own change replaced; neutral removes it. Pure.</summary>
        public SwayTuning WithPart(string part, float softness, float weight)
        {
            SwayTuning next = Normalized(this);
            if (string.IsNullOrEmpty(part))
            {
                return next;
            }

            next.Parts[part] = new SwayTuning { Softness = softness, Weight = weight };
            return Normalized(next);
        }

        /// <summary>This tuning with the whole replaced; the parts stay. Pure.</summary>
        public SwayTuning WithWhole(float softness, float weight)
        {
            SwayTuning next = Normalized(this);
            next.Softness = Clamp(softness);
            next.Weight = Clamp(weight);
            return next;
        }

        /// <summary>
        /// A SpringBone joint's values with this tuning: softness divides the stiffness and lowers the drag by
        /// the same factor, and weight adds gravity in proportion to the stiffness, so it shows on stiff hair
        /// as on soft. Neutral returns the values unchanged, but the drag is never below <see cref="MinDrag"/>.
        /// Pure.
        /// </summary>
        public static (float Stiffness, float Drag, float Gravity) Apply(float stiffness, float drag, float gravity, SwayTuning tuning)
        {
            if (tuning == null || tuning.IsNeutral)
            {
                return (stiffness, Mathf.Max(drag, MinDrag), gravity);
            }

            float factor = Mathf.Pow(2f, Clamp(tuning.Softness) * SoftnessOctaves);
            float softStiffness = stiffness / factor;
            float softDrag = Mathf.Clamp01(1f - (1f - drag) * factor);
            float heavier = Mathf.Max(0f, gravity + Clamp(tuning.Weight) * Mathf.Max(softStiffness, 0.5f));
            return (softStiffness, Mathf.Max(softDrag, MinDrag), heavier);
        }

        public bool Equals(SwayTuning other)
        {
            return other != null && Softness == other.Softness && Weight == other.Weight && SameParts(Parts, other.Parts);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as SwayTuning);
        }

        public override int GetHashCode()
        {
            return (Softness, Weight).GetHashCode();
        }

        private static bool SameParts(Dictionary<string, SwayTuning> a, Dictionary<string, SwayTuning> b)
        {
            int countA = a?.Count ?? 0;
            int countB = b?.Count ?? 0;
            if (countA != countB)
            {
                return false;
            }

            if (countA == 0)
            {
                return true;
            }

            foreach (KeyValuePair<string, SwayTuning> pair in a)
            {
                if (!b.TryGetValue(pair.Key, out SwayTuning other) || !Equals(pair.Value, other))
                {
                    return false;
                }
            }

            return true;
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
            IReadOnlyList<AvatarMeshState> meshes = null,
            IReadOnlyList<string> swayParts = null,
            IdleTuning idle = null)
        {
            SwayParts = swayParts ?? Array.Empty<string>();
            Idle = IdleTuning.Normalized(idle);
            Materials = materials ?? Array.Empty<AvatarMaterialState>();
            Meshes = meshes ?? Array.Empty<AvatarMeshState>();
            HasSway = hasSway;
            Sway = SwayTuning.Normalized(sway);
            Choosable = choosable ?? Array.Empty<AvatarExpression>();
            Clips = clips ?? Array.Empty<string>();
            Chosen = chosen ?? new Dictionary<AvatarExpression, string>();
        }

        public bool HasSway { get; }

        /// <summary>The amount of each movement of standing still (avatar detailed design 7.9); every avatar has them.</summary>
        public IdleTuning Idle { get; }

        public SwayTuning Sway { get; }

        /// <summary>The model's swaying parts (<see cref="IAvatarSway.SwayParts"/>), in the model's order.</summary>
        public IReadOnlyList<string> SwayParts { get; }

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
        /// The adjustments of <paramref name="model"/>, with the sway and the amount of standing still kept in
        /// its profile. Reads the model and changes nothing.
        /// </summary>
        public static AvatarAdjustments Of(IAvatarModel model, SwayTuning sway, IdleTuning idle = null)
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
                appearance?.Meshes,
                swayable != null && swayable.HasSway ? swayable.SwayParts : null,
                idle);
        }
    }

    /// <summary>A model whose secondary motion the user can tune (<see cref="SwayTuning"/>). Main thread only.</summary>
    public interface IAvatarSway
    {
        /// <summary>Whether the model has any secondary motion to tune.</summary>
        bool HasSway { get; }

        /// <summary>The names of the parts that sway (<see cref="SwayParts.KeyOf"/>), each once, in the model's order.</summary>
        IReadOnlyList<string> SwayParts { get; }

        /// <summary>Applies <paramref name="tuning"/>; each joint takes <see cref="SwayTuning.For"/> its part.</summary>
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
