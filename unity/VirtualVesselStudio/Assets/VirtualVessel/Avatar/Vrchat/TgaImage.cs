using System;

namespace VirtualVessel.Avatar.Vrchat
{
    /// <summary>
    /// Reads Truevision TGA images, which older Unity packages such as Unity-chan's use for their textures and which
    /// Unity cannot read at run time (VRChat avatar import detailed design 6.10). True color and grayscale, plain or
    /// run-length encoded, 8, 24, or 32 bits a pixel; color-mapped images are refused. The file is untrusted: sizes
    /// are limited and every read is checked against its length. Pure.
    /// </summary>
    public static class TgaImage
    {
        /// <summary>The widest and tallest image read, pixels.</summary>
        public const int MaxSide = 4096;

        private const int HeaderLength = 18;

        /// <summary>
        /// The image as RGBA bytes, rows from the bottom up as Unity's textures keep them; null when the bytes are not
        /// a TGA image this reads, or one too large.
        /// </summary>
        public static (int Width, int Height, byte[] Rgba)? Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderLength)
            {
                return null;
            }

            int idLength = bytes[0];
            int colorMapType = bytes[1];
            int imageType = bytes[2];
            int width = bytes[12] | (bytes[13] << 8);
            int height = bytes[14] | (bytes[15] << 8);
            int bits = bytes[16];
            int descriptor = bytes[17];
            bool runLength = imageType == 10 || imageType == 11;
            bool gray = imageType == 3 || imageType == 11;
            bool color = imageType == 2 || imageType == 10;
            if (colorMapType != 0 || !(gray || color) || width <= 0 || height <= 0 || width > MaxSide || height > MaxSide)
            {
                return null;
            }

            if ((gray && bits != 8) || (color && bits != 24 && bits != 32))
            {
                return null;
            }

            int pixelBytes = bits / 8;
            int at = HeaderLength + idLength;
            int count = width * height;
            var pixels = new byte[count * 4];
            int written = 0;
            while (written < count)
            {
                int run = 1;
                bool repeat = false;
                if (runLength)
                {
                    if (at >= bytes.Length)
                    {
                        return null;
                    }

                    int packet = bytes[at++];
                    repeat = (packet & 0x80) != 0;
                    run = (packet & 0x7F) + 1;
                }
                else
                {
                    run = count;
                }

                run = Math.Min(run, count - written);
                for (int i = 0; i < run; i++)
                {
                    int source = repeat ? at : at + (i * pixelBytes);
                    if (source + pixelBytes > bytes.Length)
                    {
                        return null;
                    }

                    Put(bytes, source, pixelBytes, gray, pixels, written + i);
                }

                at += repeat ? pixelBytes : run * pixelBytes;
                written += run;
            }

            // Rows start at the bottom unless the descriptor says the top; columns at the left unless it says right.
            bool fromTop = (descriptor & 0x20) != 0;
            bool fromRight = (descriptor & 0x10) != 0;
            return (width, height, fromTop || fromRight ? Reorder(pixels, width, height, fromTop, fromRight) : pixels);
        }

        private static void Put(byte[] bytes, int source, int pixelBytes, bool gray, byte[] pixels, int index)
        {
            int target = index * 4;
            if (gray)
            {
                pixels[target] = pixels[target + 1] = pixels[target + 2] = bytes[source];
                pixels[target + 3] = 255;
                return;
            }

            // TGA keeps blue, green, red, then alpha.
            pixels[target] = bytes[source + 2];
            pixels[target + 1] = bytes[source + 1];
            pixels[target + 2] = bytes[source];
            pixels[target + 3] = pixelBytes == 4 ? bytes[source + 3] : (byte)255;
        }

        private static byte[] Reorder(byte[] pixels, int width, int height, bool fromTop, bool fromRight)
        {
            var result = new byte[pixels.Length];
            for (int y = 0; y < height; y++)
            {
                int row = fromTop ? height - 1 - y : y;
                for (int x = 0; x < width; x++)
                {
                    int column = fromRight ? width - 1 - x : x;
                    Buffer.BlockCopy(pixels, ((y * width) + x) * 4, result, ((row * width) + column) * 4, 4);
                }
            }

            return result;
        }
    }
}
