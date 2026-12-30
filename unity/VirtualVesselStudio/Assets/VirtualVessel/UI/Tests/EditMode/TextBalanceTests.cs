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

        [Test]
        public void InTheFlow_ACharacterAlone_IsAvoided_ButAFullerLastLineKeepsItsWidth()
        {
            // 21 characters in 200 px: 20 and 1. Narrowed so that the last line holds about half a line.
            float width = TextBalance.Pretty(Wrapped(21), 21 * CharWidth, 200f, Line);
            Assert.That(width, Is.LessThan(200f));
            Assert.That(Wrapped(21)(width), Is.EqualTo(2 * Line), "Still two lines.");
            Assert.That(width, Is.GreaterThan(130f), "Wider than balanced: text in a card keeps most of its width.");

            // 30 characters: 20 and 10; the last line is half full already.
            Assert.That(TextBalance.Pretty(Wrapped(30), 30 * CharWidth, 200f, Line), Is.EqualTo(200f));
            Assert.That(TextBalance.Pretty(Wrapped(5), 5 * CharWidth, 200f, Line), Is.EqualTo(200f), "One line.");
        }

        [Test]
        public void JapaneseHelp_BreaksAfterEachSentence_ButNotEnglishOrShortText()
        {
            string help = "画面の文字とボタンの大きさです。「自動」では、ウィンドウの大きさに合わせて拡大します（拡大率のほうが大きい場合は、そちらに合わせます）。数値を選ぶと、拡大率に加えて拡大します。";
            Assert.That(TextBalance.BreakSentences(help), Is.EqualTo(
                "画面の文字とボタンの大きさです。\n「自動」では、ウィンドウの大きさに合わせて拡大します（拡大率のほうが大きい場合は、そちらに合わせます）。\n数値を選ぶと、拡大率に加えて拡大します。"));
            Assert.That(TextBalance.BreakSentences("短い説明です。二文目です。"), Is.EqualTo("短い説明です。二文目です。"), "Short text.");
            Assert.That(TextBalance.BreakSentences("「この操作は取り消せません。」と表示されます。そのあと、もう一度確認してから進んでください。"), Does.Contain("。」と"), "A closing bracket stays with its sentence.");
            string english = "The size of the text and buttons on screen. Automatic makes them larger with the window.";
            Assert.That(TextBalance.BreakSentences(english), Is.EqualTo(english));
            Assert.That(TextBalance.BreakSentences(null), Is.Null);
        }
    }
}
