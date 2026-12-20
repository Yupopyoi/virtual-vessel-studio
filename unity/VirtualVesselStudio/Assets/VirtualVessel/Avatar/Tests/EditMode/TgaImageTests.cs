using System.Linq;
using NUnit.Framework;
using VirtualVessel.Avatar.Vrchat;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>TGA textures, which Unity cannot read at run time (VRChat avatar import detailed design 6.10).</summary>
    public sealed class TgaImageTests
    {
        [Test]
        public void TrueColor_IsReadAsRgba_BottomRowFirst()
        {
            // 2 x 2, 24 bits, rows from the bottom: blue, green / red, white (stored blue, green, red).
            byte[] file = Tga(2, 2, 2, 24, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255);

            (int Width, int Height, byte[] Rgba)? image = TgaImage.Decode(file);

            Assert.That(image.HasValue, Is.True);
            Assert.That((image.Value.Width, image.Value.Height), Is.EqualTo((2, 2)));
            Assert.That(image.Value.Rgba, Is.EqualTo(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 }));
        }

        [Test]
        public void RunLengthEncoded_FromTheTop_IsTurnedBottomRowFirst()
        {
            // 2 x 2, 32 bits, rows from the top (descriptor 0x28): a run of two red, then two raw pixels.
            byte[] file = Tga(10, 2, 2, 32, 0x28,
                0x81, 0, 0, 255, 128,
                0x01, 255, 0, 0, 255, 0, 255, 0, 64);

            (int Width, int Height, byte[] Rgba)? image = TgaImage.Decode(file);

            Assert.That(image.Value.Rgba, Is.EqualTo(new byte[] { 0, 0, 255, 255, 0, 255, 0, 64, 255, 0, 0, 128, 255, 0, 0, 128 }), "the bottom row (blue, green) first");
        }

        [Test]
        public void Grayscale_IsRepeatedInEveryChannel()
        {
            Assert.That(TgaImage.Decode(Tga(3, 1, 1, 8, 0, 77)).Value.Rgba, Is.EqualTo(new byte[] { 77, 77, 77, 255 }));
        }

        [Test]
        public void TruncatedColorMappedOrTooLargeImages_AreRefused()
        {
            byte[] whole = Tga(2, 2, 1, 24, 0, 1, 2, 3, 4, 5, 6);
            Assert.That(TgaImage.Decode(whole.Take(whole.Length - 1).ToArray()), Is.Null, "one byte short");

            byte[] mapped = Tga(1, 1, 1, 8, 0, 0);
            mapped[1] = 1;
            Assert.That(TgaImage.Decode(mapped), Is.Null, "color-mapped");

            Assert.That(TgaImage.Decode(Tga(2, TgaImage.MaxSide + 1, 1, 24, 0)), Is.Null, "too wide, refused before reading");
            Assert.That(TgaImage.Decode(Tga(10, 4, 1, 24, 0, 0x83)), Is.Null, "a run past the end");
            Assert.That(TgaImage.Decode(new byte[5]), Is.Null);
        }

        private static byte[] Tga(int type, int width, int height, int bits, int descriptor, params int[] data)
        {
            var header = new byte[18];
            header[2] = (byte)type;
            header[12] = (byte)(width & 0xFF);
            header[13] = (byte)(width >> 8);
            header[14] = (byte)(height & 0xFF);
            header[15] = (byte)(height >> 8);
            header[16] = (byte)bits;
            header[17] = (byte)descriptor;
            return header.Concat(data.Select(d => (byte)d)).ToArray();
        }
    }
}
