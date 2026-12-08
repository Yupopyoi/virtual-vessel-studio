using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UMT.ThirdParty;
using UnityEngine;

namespace VirtualVessel.Avatar.Tests
{
    /// <summary>
    /// The TGA reader that replaces the unlicensed one in Unity MMD Tools (MMD model import decision
    /// record). Images are built by hand from the TGA 2.0 specification.
    /// </summary>
    public sealed class MmdTgaTests
    {
        private static readonly Color32 s_red = new Color32(255, 0, 0, 255);
        private static readonly Color32 s_green = new Color32(0, 255, 0, 255);
        private static readonly Color32 s_blue = new Color32(0, 0, 255, 255);
        private static readonly Color32 s_white = new Color32(255, 255, 255, 255);

        [Test]
        public void TrueColor_IsReadBottomUp_AndOpaqueAt24Bits()
        {
            // Stored from the bottom-left corner, as blue, green, red.
            byte[] tga = Tga(2, 24, 2, 2, 0, Bgr(s_red), Bgr(s_green), Bgr(s_blue), Bgr(s_white));

            Color32[] pixels = TGALoader.Decode(tga, out int width, out int height, out int depth);

            Assert.That((width, height, depth), Is.EqualTo((2, 2, 24)));
            Assert.That(pixels, Is.EqualTo(new[] { s_red, s_green, s_blue, s_white }), "The old loader gave 24-bit pixels an alpha of 1.");
        }

        [Test]
        public void TheFirstPixelsCorner_IsFollowed()
        {
            Color32 seeThrough = new Color32(10, 20, 30, 40);
            byte[][] stored = { Bgra(s_red), Bgra(s_green), Bgra(s_blue), Bgra(seeThrough) };

            Assert.That(TGALoader.Decode(Tga(2, 32, 2, 2, 0x20, stored), out _, out _, out _), Is.EqualTo(new[] { s_blue, seeThrough, s_red, s_green }), "From the top.");
            Assert.That(TGALoader.Decode(Tga(2, 32, 2, 2, 0x10, stored), out _, out _, out _), Is.EqualTo(new[] { s_green, s_red, seeThrough, s_blue }), "From the right.");
            Assert.That(TGALoader.Decode(Tga(2, 32, 2, 2, 0x30, stored), out _, out _, out _), Is.EqualTo(new[] { seeThrough, s_blue, s_green, s_red }), "From the top right.");
        }

        [Test]
        public void RunLengthPackets_AreUnpacked_EvenAcrossRows()
        {
            // A run of 3 reds, then 3 raw pixels; the run crosses from the first row into the second.
            byte[] packets = Concat(new byte[] { 0x82 }, Bgr(s_red), new byte[] { 0x02 }, Bgr(s_green), Bgr(s_blue), Bgr(s_white));
            byte[] tga = Concat(Header(10, 24, 2, 3, 0), packets);

            Assert.That(TGALoader.Decode(tga, out _, out _, out _), Is.EqualTo(new[] { s_red, s_red, s_red, s_green, s_blue, s_white }));
        }

        [Test]
        public void Grayscale_AndSixteenBitColor_AreRead()
        {
            Assert.That(TGALoader.Decode(Tga(3, 8, 1, 1, 0, new byte[] { 128 }), out _, out _, out _), Is.EqualTo(new[] { new Color32(128, 128, 128, 255) }));
            Assert.That(TGALoader.Decode(Tga(3, 16, 1, 1, 8, new byte[] { 128, 64 }), out _, out _, out _), Is.EqualTo(new[] { new Color32(128, 128, 128, 64) }), "Gray with alpha.");

            // A1R5G5B5: red full, blue full, the attribute bit clear.
            ushort magenta = (31 << 10) | 31;
            byte[] stored = { (byte)(magenta & 0xFF), (byte)(magenta >> 8) };
            Assert.That(TGALoader.Decode(Tga(2, 16, 1, 1, 0, stored), out _, out _, out _), Is.EqualTo(new[] { new Color32(255, 0, 255, 255) }), "Without alpha bits the pixel is opaque.");
            Assert.That(TGALoader.Decode(Tga(2, 16, 1, 1, 1, stored), out _, out _, out _), Is.EqualTo(new[] { new Color32(255, 0, 255, 0) }), "With an alpha bit, clear is transparent.");
        }

        [Test]
        public void ColorMappedImages_LookUpTheirColors_FromTheMapsFirstEntry()
        {
            // The map starts at entry 5: index 5 is blue, 6 is red.
            byte[] header = Header(1, 8, 3, 1, 0, idLength: 2, mapFirst: 5, mapLength: 2, mapEntryBits: 24);
            byte[] tga = Concat(header, new byte[] { 0xAA, 0xBB }, Bgr(s_blue), Bgr(s_red), new byte[] { 6, 5, 9 });

            Color32[] pixels = TGALoader.Decode(tga, out _, out _, out int depth);

            Assert.That(pixels, Is.EqualTo(new[] { s_red, s_blue, default(Color32) }), "The ID field is skipped; an index outside the map is clear.");
            Assert.That(depth, Is.EqualTo(8));
        }

        [Test]
        public void AThirtyTwoBitImage_WithEveryAlphaAtZero_IsOpaque()
        {
            Color32 clearRed = new Color32(255, 0, 0, 0);
            Assert.That(TGALoader.Decode(Tga(2, 32, 2, 1, 8, Bgra(clearRed), Bgra(clearRed)), out _, out _, out _), Is.EqualTo(new[] { s_red, s_red }));

            Color32 half = new Color32(0, 0, 255, 128);
            Assert.That(TGALoader.Decode(Tga(2, 32, 2, 1, 8, Bgra(clearRed), Bgra(half)), out _, out _, out _), Is.EqualTo(new[] { clearRed, half }), "Real alpha stays.");
        }

        [Test]
        public void BrokenOrUnreadableFiles_GiveNull_WithoutThrowing()
        {
            byte[] good = Tga(2, 24, 2, 2, 0, Bgr(s_red), Bgr(s_green), Bgr(s_blue), Bgr(s_white));
            var broken = new Dictionary<string, byte[]>
            {
                ["empty"] = new byte[0],
                ["header only, cut"] = good.Take(10).ToArray(),
                ["pixels cut"] = good.Take(good.Length - 1).ToArray(),
                ["no width"] = Tga(2, 24, 0, 2, 0),
                ["wider than a texture"] = Header(2, 24, TGALoader.MaxSide + 1, 1, 0),
                ["unknown type"] = Tga(4, 24, 1, 1, 0, Bgr(s_red)),
                ["unknown depth"] = Tga(2, 12, 1, 1, 0, new byte[] { 0, 0 }),
                ["color-mapped without a map"] = Tga(1, 8, 1, 1, 0, new byte[] { 0 }),
                ["run past the end"] = Concat(Header(10, 24, 2, 2, 0), new byte[] { 0x83 }),
                ["raw packet cut"] = Concat(Header(10, 24, 2, 2, 0), new byte[] { 0x03 }, Bgr(s_red)),
                ["map cut"] = Concat(Header(1, 8, 1, 1, 0, mapLength: 4, mapEntryBits: 24), Bgr(s_red)),
            };

            foreach (KeyValuePair<string, byte[]> file in broken)
            {
                Color32[] pixels = TGALoader.Decode(file.Value, out int width, out int height, out _);
                Assert.That(pixels, Is.Null, file.Key);
                Assert.That((width, height), Is.EqualTo((0, 0)), file.Key);
            }

            Assert.That(TGALoader.Decode(null, out _, out _, out _), Is.Null);
        }

        [Test]
        public void TheStreamOverloads_ReadFromTheStart()
        {
            byte[] tga = Tga(2, 24, 2, 1, 0, Bgr(s_red), Bgr(s_blue));
            using (var stream = new System.IO.MemoryStream(tga, false))
            {
                stream.Position = stream.Length;
                Assert.That(TGALoader.LoadTGA(stream, out int width, out _, out _), Is.EqualTo(new[] { s_red, s_blue }));
                Assert.That(width, Is.EqualTo(2));

                Texture2D texture = TGALoader.LoadTGA(stream);
                try
                {
                    Assert.That(texture.GetPixels32(), Is.EqualTo(new[] { s_red, s_blue }));
                }
                finally
                {
                    Object.DestroyImmediate(texture);
                }
            }

            using (var broken = new System.IO.MemoryStream(new byte[4], false))
            {
                Assert.That(TGALoader.LoadTGA(broken), Is.Null, "A texture is not made for a file that cannot be read.");
            }
        }

        private static byte[] Tga(byte imageType, byte depth, int width, int height, byte descriptor, params byte[][] pixels)
        {
            return Concat(Header(imageType, depth, width, height, descriptor), Concat(pixels));
        }

        private static byte[] Header(
            byte imageType, byte depth, int width, int height, byte descriptor, byte idLength = 0, int mapFirst = 0, int mapLength = 0, byte mapEntryBits = 0)
        {
            return new byte[]
            {
                idLength, (byte)(mapLength > 0 ? 1 : 0), imageType,
                (byte)mapFirst, (byte)(mapFirst >> 8), (byte)mapLength, (byte)(mapLength >> 8), mapEntryBits,
                0, 0, 0, 0,
                (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8),
                depth, descriptor,
            };
        }

        private static byte[] Bgr(Color32 c)
        {
            return new[] { c.b, c.g, c.r };
        }

        private static byte[] Bgra(Color32 c)
        {
            return new[] { c.b, c.g, c.r, c.a };
        }

        private static byte[] Concat(params byte[][] parts)
        {
            return parts.SelectMany(p => p).ToArray();
        }
    }
}
