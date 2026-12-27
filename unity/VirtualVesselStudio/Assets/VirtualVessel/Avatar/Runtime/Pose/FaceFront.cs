using System.Collections.Generic;
using UnityEngine;

namespace VirtualVessel.Avatar
{
    /// <summary>
    /// How far forward the avatar's head reaches across its face, as the camera sees it in the reference pose
    /// (avatar detailed design 7.10): over a grid across the face's part (<see cref="AvatarBodyShape.Face"/>),
    /// the front-most of the head's points that do not sway, from the head bone along the root's axes. A hand
    /// put by the face lies on it. The face's part is an ellipsoid inside the box of most of those points,
    /// and the face is flatter than that: on the registered avatars its front lay 5-15 mm inside the skin
    /// across the middle of the face and 15-30 mm at its sides, so hands put on it sank into the face
    /// (the user's report and the probe of 2026-12-27).
    /// </summary>
    public sealed class FaceFront
    {
        /// <summary>How many cells the grid has across, and as many up.</summary>
        public const int Cells = 16;

        // How far past the face's part the grid reaches on each side, as a share of the part's half size: the
        // part leaves out the outermost points, and a hand at the cheek's side is past it.
        private const float BeyondShare = 0.1f;

        // How many times an empty cell takes the mean of the filled cells around it: a mesh's points lie
        // farther apart than a cell in places, and a hole would let a hand into the face there.
        private const int Fills = 2;

        // How many of the eight cells around an empty one must be filled for it to be filled, so the grid
        // does not grow out past the head's outline.
        private const int FillNeighbors = 3;

        private readonly float[] _front;

        private FaceFront(Vector2 origin, Vector2 cell, float[] front)
        {
            Origin = origin;
            Cell = cell;
            _front = front;
        }

        /// <summary>The grid's corner at the left and the bottom, from the head bone, across and up.</summary>
        public Vector2 Origin { get; }

        /// <summary>A cell's size across and up, in meters.</summary>
        public Vector2 Cell { get; }

        /// <summary>
        /// The front of <paramref name="points"/> (the head's points that do not sway, the root's space in the
        /// reference pose) over a grid across <paramref name="face"/> (on the bone at <paramref name="bone"/>);
        /// null without points or a face with no size. Pure.
        /// </summary>
        public static FaceFront Measure(IReadOnlyList<Vector3> points, Vector3 bone, PartShape face)
        {
            if (points == null || points.Count == 0 || face.Radii.x <= 0f || face.Radii.y <= 0f)
            {
                return null;
            }

            var half = new Vector2(face.Radii.x, face.Radii.y) * (1f + BeyondShare);
            Vector2 origin = new Vector2(face.Center.x, face.Center.y) - half;
            Vector2 cell = half * (2f / Cells);
            var front = new float[Cells * Cells];
            for (int i = 0; i < front.Length; i++)
            {
                front[i] = float.NaN;
            }

            foreach (Vector3 point in points)
            {
                Vector3 at = point - bone;
                int x = Mathf.FloorToInt((at.x - origin.x) / cell.x);
                int y = Mathf.FloorToInt((at.y - origin.y) / cell.y);
                if (x >= 0 && x < Cells && y >= 0 && y < Cells && !(front[(y * Cells) + x] >= at.z))
                {
                    front[(y * Cells) + x] = at.z;
                }
            }

            for (int pass = 0; pass < Fills; pass++)
            {
                front = Filled(front);
            }

            return new FaceFront(origin, cell, front);
        }

        /// <summary>
        /// How far forward the head reaches at <paramref name="x"/> across and <paramref name="y"/> up from the
        /// head bone (the reference pose's axes), between the cells around there; null where none of them
        /// has points. Pure.
        /// </summary>
        public float? At(float x, float y)
        {
            float gx = ((x - Origin.x) / Cell.x) - 0.5f;
            float gy = ((y - Origin.y) / Cell.y) - 0.5f;
            int x0 = Mathf.FloorToInt(gx);
            int y0 = Mathf.FloorToInt(gy);
            float fx = gx - x0;
            float fy = gy - y0;
            float sum = 0f;
            float weights = 0f;
            for (int dy = 0; dy <= 1; dy++)
            {
                for (int dx = 0; dx <= 1; dx++)
                {
                    float front = Front(x0 + dx, y0 + dy);
                    if (float.IsNaN(front))
                    {
                        continue;
                    }

                    float weight = (dx == 0 ? 1f - fx : fx) * (dy == 0 ? 1f - fy : fy);
                    sum += front * weight;
                    weights += weight;
                }
            }

            return weights > 1e-4f ? sum / weights : (float?)null;
        }

        private float Front(int x, int y)
        {
            return x >= 0 && x < Cells && y >= 0 && y < Cells ? _front[(y * Cells) + x] : float.NaN;
        }

        private static float[] Filled(float[] front)
        {
            var filled = (float[])front.Clone();
            for (int y = 0; y < Cells; y++)
            {
                for (int x = 0; x < Cells; x++)
                {
                    if (!float.IsNaN(front[(y * Cells) + x]))
                    {
                        continue;
                    }

                    float sum = 0f;
                    int count = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx;
                            int ny = y + dy;
                            if (nx >= 0 && nx < Cells && ny >= 0 && ny < Cells && !float.IsNaN(front[(ny * Cells) + nx]))
                            {
                                sum += front[(ny * Cells) + nx];
                                count++;
                            }
                        }
                    }

                    if (count >= FillNeighbors)
                    {
                        filled[(y * Cells) + x] = sum / count;
                    }
                }
            }

            return filled;
        }
    }
}
