using System;
using Unity.Collections;
using Unity.Mathematics;

namespace VirtualVessel.Avatar.SpringBones
{
    /// <summary>
    /// Two chains' joint tails held side by side, as an MMD model's joints tie a coat's hem panels to each other
    /// (MMD model import detailed design chapter 7). SpringBones move each chain alone, so tied panels drifted
    /// apart and a thigh slipped between them; a tie keeps the tails from parting much farther than at rest.
    /// </summary>
    /// <param name="A">The first tail's index in the springs' joints, in order, each chain without its end.</param>
    /// <param name="B">The second tail's index.</param>
    /// <param name="Length">The tails' distance at rest, in the model root's scale.</param>
    internal readonly struct SpringTie
    {
        public SpringTie(int a, int b, float length)
        {
            A = a;
            B = b;
            Length = length;
        }

        public int A { get; }

        public int B { get; }

        public float Length { get; }
    }

    internal static class SpringTies
    {
        /// <summary>How much farther than at rest tied tails may part: cloth gives a little.</summary>
        public const float Slack = 0.1f;

        /// <summary>Passes over the ties: one tie pulled can stretch its neighbour, a second pass settles most.</summary>
        public const int Passes = 2;

        /// <summary>
        /// Pulls each pair of tied tails in <paramref name="tails"/> to at most <see cref="Slack"/> farther apart
        /// than at rest, both halfway; closer tails are left alone, since colliders push panels together. Changes
        /// <paramref name="tails"/> in place: they are the spring jobs' own buffer, read every frame, so a copy
        /// would cost an allocation a frame (CLAUDE.md 15.1). Depends only on its arguments otherwise.
        /// </summary>
        /// <param name="scale">The model root's scale, which the rest lengths are in.</param>
        public static void Pull(NativeArray<float3> tails, ReadOnlySpan<SpringTie> ties, float scale)
        {
            for (int pass = 0; pass < Passes; pass++)
            {
                foreach (SpringTie tie in ties)
                {
                    if (tie.A >= tails.Length || tie.B >= tails.Length)
                    {
                        continue;
                    }

                    float3 a = tails[tie.A];
                    float3 b = tails[tie.B];
                    float3 apart = b - a;
                    float distance = math.length(apart);
                    float most = tie.Length * scale * (1f + Slack);
                    if (distance <= most || distance <= 0f)
                    {
                        continue;
                    }

                    float3 move = apart * ((distance - most) / distance * 0.5f);
                    tails[tie.A] = a + move;
                    tails[tie.B] = b - move;
                }
            }
        }
    }
}
