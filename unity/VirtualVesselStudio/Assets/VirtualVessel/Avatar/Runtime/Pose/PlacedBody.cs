using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// Up to four parts of the body this frame, which the arms are kept out of (avatar detailed design 7.6):
    /// the head and the torso's parts (spine, chest, upper chest), or the bands of the hips. A part the model
    /// lacks is the default.
    /// </summary>
    internal readonly struct PlacedBody
    {
        public const int Count = 4;

        private readonly PlacedPart _first;
        private readonly PlacedPart _second;
        private readonly PlacedPart _third;
        private readonly PlacedPart _fourth;

        public PlacedBody(PlacedPart first, PlacedPart second, PlacedPart third, PlacedPart fourth)
        {
            _first = first;
            _second = second;
            _third = third;
            _fourth = fourth;
        }

        public PlacedPart this[int index]
        {
            get
            {
                switch (index)
                {
                    case 0: return _first;
                    case 1: return _second;
                    case 2: return _third;
                    default: return _fourth;
                }
            }
        }

        /// <summary>The same body with <paramref name="head"/> as its first part, the head.</summary>
        public PlacedBody WithHead(PlacedPart head)
        {
            return new PlacedBody(head, _second, _third, _fourth);
        }

        /// <summary>
        /// The bands of the hips, the thighs, and the skirt, from the top. On the hips where they rest: the hips
        /// turn and shift only a little while standing (7.9).
        /// </summary>
        public static PlacedBody Hips(AvatarBodyShape shape)
        {
            if (!shape.Has(AvatarBone.Hips))
            {
                return default;
            }

            Vector3 at = shape.Rest(AvatarBone.Hips);
            return new PlacedBody(Band(shape, 0, at), Band(shape, 1, at), Band(shape, 2, at), Band(shape, 3, at));
        }

        private static PlacedPart Band(AvatarBodyShape shape, int band, Vector3 hips)
        {
            return shape.Hips(band) is PartShape part ? PlacedPart.Cylinder(hips + part.Center, Quaternion.identity, part.Radii) : default;
        }
    }

    /// <summary>
    /// The head and torso where a pose puts them (<see cref="Parts"/>), the head without the hair that sways
    /// placed as the head (<see cref="Face"/>), and the top of the torso the shoulders hang from
    /// (<see cref="Top"/>): forward along the chain from the hips, which do not move, each bone where its
    /// parent's rotation carries the rest offset between them.
    /// </summary>
    internal readonly struct PlacedUpperBody
    {
        private PlacedUpperBody(PlacedBody parts, PlacedPart face, PoseChain top)
        {
            Parts = parts;
            Face = face;
            Top = top;
        }

        public PlacedBody Parts { get; }

        /// <summary>The head without the hair that sways (<see cref="AvatarBodyShape.Face"/>), placed as the head.</summary>
        public PlacedPart Face { get; }

        public PoseChain Top { get; }

        /// <param name="neck">The neck's rotation in the root's space; unused when the model has no neck.</param>
        /// <param name="head">The head's rotation in the root's space.</param>
        public static PlacedUpperBody Of(AvatarBodyShape shape, BodyTarget pose, Quaternion neck, Quaternion head)
        {
            var chain = new PoseChain(shape.Rest(AvatarBone.Hips));
            chain = chain.Then(shape, AvatarBone.Spine, pose[UpperBodyBone.Spine]);
            PlacedPart spine = Torso(shape, 0, chain);
            chain = chain.Then(shape, AvatarBone.Chest, pose[UpperBodyBone.Chest]);
            PlacedPart chest = Torso(shape, 1, chain);
            chain = chain.Then(shape, AvatarBone.UpperChest, pose[UpperBodyBone.UpperChest]);
            PlacedPart upperChest = Torso(shape, 2, chain);
            PoseChain top = chain;
            chain = chain.Then(shape, AvatarBone.Neck, neck);
            chain = chain.Then(shape, AvatarBone.Head, head);
            PartShape headShape = shape.Head;
            var placedHead = PlacedPart.Ellipsoid(chain.At + (head * headShape.Center), head, headShape.Radii);
            var face = PlacedPart.Ellipsoid(chain.At + (head * shape.Face.Center), head, shape.Face.Radii);
            return new PlacedUpperBody(new PlacedBody(placedHead, spine, chest, upperChest), face, top);
        }

        private static PlacedPart Torso(AvatarBodyShape shape, int index, PoseChain at)
        {
            // Only on the bone it was measured on; a missing bone's chain stops at its parent.
            AvatarBone bone = AvatarBodyShape.TorsoBones[index];
            return shape.Has(bone) && shape.Torso(index) is PartShape part
                ? PlacedPart.Cylinder(at.At + (at.Rotation * part.Center), at.Rotation, part.Radii)
                : default;
        }
    }
}
