using System;

namespace VirtualVessel.Avatar.UnityAssets
{
    /// <summary>
    /// XXH64 (seed 0 by default), written from the published algorithm description. Unity uses it for the
    /// file IDs of model sub-objects (VRChat avatar import detailed design 6.4). Pure.
    /// </summary>
    public static class Xxh64
    {
        private const ulong Prime1 = 11400714785074694791UL;
        private const ulong Prime2 = 14029467366897019727UL;
        private const ulong Prime3 = 1609587929392839161UL;
        private const ulong Prime4 = 9650029242287828579UL;
        private const ulong Prime5 = 2870177450012600261UL;

        /// <summary>The 64-bit hash of <paramref name="data"/>.</summary>
        public static ulong Hash(byte[] data, ulong seed = 0)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            unchecked
            {
                int length = data.Length;
                int i = 0;
                ulong hash;
                if (length >= 32)
                {
                    ulong v1 = seed + Prime1 + Prime2;
                    ulong v2 = seed + Prime2;
                    ulong v3 = seed;
                    ulong v4 = seed - Prime1;
                    while (i + 32 <= length)
                    {
                        v1 = Round(v1, ReadUInt64(data, i));
                        v2 = Round(v2, ReadUInt64(data, i + 8));
                        v3 = Round(v3, ReadUInt64(data, i + 16));
                        v4 = Round(v4, ReadUInt64(data, i + 24));
                        i += 32;
                    }

                    hash = RotateLeft(v1, 1) + RotateLeft(v2, 7) + RotateLeft(v3, 12) + RotateLeft(v4, 18);
                    hash = Merge(hash, v1);
                    hash = Merge(hash, v2);
                    hash = Merge(hash, v3);
                    hash = Merge(hash, v4);
                }
                else
                {
                    hash = seed + Prime5;
                }

                hash += (ulong)length;
                while (i + 8 <= length)
                {
                    hash ^= Round(0, ReadUInt64(data, i));
                    hash = RotateLeft(hash, 27) * Prime1 + Prime4;
                    i += 8;
                }

                if (i + 4 <= length)
                {
                    hash ^= ReadUInt32(data, i) * Prime1;
                    hash = RotateLeft(hash, 23) * Prime2 + Prime3;
                    i += 4;
                }

                while (i < length)
                {
                    hash ^= data[i] * Prime5;
                    hash = RotateLeft(hash, 11) * Prime1;
                    i++;
                }

                hash ^= hash >> 33;
                hash *= Prime2;
                hash ^= hash >> 29;
                hash *= Prime3;
                hash ^= hash >> 32;
                return hash;
            }
        }

        private static ulong Round(ulong accumulator, ulong input)
        {
            unchecked
            {
                accumulator += input * Prime2;
                return RotateLeft(accumulator, 31) * Prime1;
            }
        }

        private static ulong Merge(ulong accumulator, ulong value)
        {
            unchecked
            {
                accumulator ^= Round(0, value);
                return accumulator * Prime1 + Prime4;
            }
        }

        private static ulong RotateLeft(ulong value, int bits)
        {
            return (value << bits) | (value >> (64 - bits));
        }

        // Little-endian regardless of the platform, as the algorithm defines.
        private static ulong ReadUInt64(byte[] data, int offset)
        {
            return ReadUInt32(data, offset) | ((ulong)ReadUInt32(data, offset + 4) << 32);
        }

        private static ulong ReadUInt32(byte[] data, int offset)
        {
            return data[offset]
                | ((ulong)data[offset + 1] << 8)
                | ((ulong)data[offset + 2] << 16)
                | ((ulong)data[offset + 3] << 24);
        }
    }
}
