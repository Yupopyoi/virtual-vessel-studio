using System;
using NUnit.Framework;
using VirtualVessel.UI.Controls;

namespace VirtualVessel.UI.Tests
{
    public sealed class TextBalanceTests
    {
        private const float CharWidth = 10f;
        private const float Line = 16f;

        // Text of a number of characters, each 10 px wide, wrapped at any character as Japanese is.
        private static Func<float, float> Wrapped(int characters)
        {
            return width =>
            {
                int perLine = Math.Max(1, (int)(width / CharWidth));
                return (float)Math.Ceiling(characters / (double)perLine) * Line;
            };
        }

        [Test]
        public void OneCharacterAloneOnTheLastLine_IsSpreadOverBothLines()
        {
            // 21 characters in 200 px: 20 and 1. Balanced: 11 and 10.
            float width = TextBalance.Width(Wrapped(21), 200f, Line);
            Assert.That(width, Is.InRange(110f, 111f));
            Assert.That(Wrapped(21)(width), Is.EqualTo(2 * Line), "Still two lines.");
        }

        [Test]
        public void ThreeLines_StayThree()
        {
            float width = TextBalance.Width(Wrapped(41), 200f, Line);
            Assert.That(Wrapped(41)(width), Is.EqualTo(3 * Line));
            Assert.That(width, Is.LessThan(150f));
        }

        [Test]
        public void OneLine_KeepsItsWidth()
        {
            Assert.That(TextBalance.Width(Wrapped(5), 200f, Line), Is.EqualTo(200f));
            Assert.That(TextBalance.Width(Wrapped(30), 200f, 0f), Is.EqualTo(200f), "No line height known.");
            Assert.Throws<ArgumentNullException>(() => TextBalance.Width(null, 200f, Line));
        }
    }
}
