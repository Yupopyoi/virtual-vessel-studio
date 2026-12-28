using System;
using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// A motion as bone tracks, made from a file the app converts on import (avatar detailed design 7.12), for a
    /// <see cref="IMotionWriter"/> to keep in a format the app reads. Independent of the source format: the
    /// bones' places in the reference pose (the T pose) and, per frame, each bone's rotation from the reference
    /// pose in the motion root's space and the hips' place, in Unity's axes and meters.
    /// </summary>
    public sealed class MotionTracks
    {
        /// <param name="bones">The bones the motion moves; the hips must be among them.</param>
        /// <param name="restPositions">Each bone's place in the reference pose, in the root's space, as <paramref name="bones"/>.</param>
        /// <param name="rotations">Per frame, each bone's rotation from the reference pose, as <paramref name="bones"/>.</param>
        /// <param name="hips">Per frame, the hips' place in the root's space.</param>
        public MotionTracks(IReadOnlyList<AvatarBone> bones, IReadOnlyList<Vector3> restPositions, IReadOnlyList<Quaternion[]> rotations, IReadOnlyList<Vector3> hips)
        {
            Bones = bones ?? throw new ArgumentNullException(nameof(bones));
            RestPositions = restPositions ?? throw new ArgumentNullException(nameof(restPositions));
            Rotations = rotations ?? throw new ArgumentNullException(nameof(rotations));
            Hips = hips ?? throw new ArgumentNullException(nameof(hips));
            if (restPositions.Count != bones.Count)
            {
                throw new ArgumentException("There must be a place per bone.", nameof(restPositions));
            }

            if (rotations.Count == 0 || rotations.Count != hips.Count)
            {
                throw new ArgumentException("There must be at least one frame, with the hips' place in each.", nameof(rotations));
            }

            foreach (Quaternion[] frame in rotations)
            {
                if (frame == null || frame.Length != bones.Count)
                {
                    throw new ArgumentException("Each frame needs a rotation per bone.", nameof(rotations));
                }
            }

            if (IndexOf(AvatarBone.Hips) < 0)
            {
                throw new ArgumentException("A motion needs the hips.", nameof(bones));
            }
        }

        /// <summary>Frames a second: <see cref="HumanMotion.FramesPerSecond"/>.</summary>
        public float FramesPerSecond => HumanMotion.FramesPerSecond;

        public IReadOnlyList<AvatarBone> Bones { get; }

        public IReadOnlyList<Vector3> RestPositions { get; }

        public IReadOnlyList<Quaternion[]> Rotations { get; }

        public IReadOnlyList<Vector3> Hips { get; }

        public int FrameCount => Rotations.Count;

        /// <summary>The bone's index in <see cref="Bones"/>, or -1.</summary>
        public int IndexOf(AvatarBone bone)
        {
            for (int i = 0; i < Bones.Count; i++)
            {
                if (Bones[i] == bone)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>Keeps <see cref="MotionTracks"/> as the bytes of a motion file a <see cref="IMotionFormat"/> reads.</summary>
    public interface IMotionWriter
    {
        /// <summary>The bytes of the motion file; pure.</summary>
        byte[] Write(MotionTracks tracks);
    }
}
