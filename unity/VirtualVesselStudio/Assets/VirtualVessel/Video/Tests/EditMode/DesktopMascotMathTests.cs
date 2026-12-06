using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Video.Mascot;

namespace VirtualVessel.Video.Tests
{
    /// <summary>The desktop mascot's sizes and framing (desktop mascot design).</summary>
    public sealed class DesktopMascotMathTests
    {
        [Test]
        public void WindowSize_KeepsTheAspect_AndStepsStayInRange()
        {
            Assert.That(DesktopMascotMath.WindowSize(DesktopMascotMath.DefaultSizeIndex), Is.EqualTo((405, 540)));
            Assert.That(DesktopMascotMath.WindowSize(99), Is.EqualTo(DesktopMascotMath.WindowSize(DesktopMascotMath.Heights.Length - 1)));
            Assert.That(DesktopMascotMath.Step(0, -1), Is.EqualTo(0));
            Assert.That(DesktopMascotMath.Step(DesktopMascotMath.Heights.Length - 1, 1), Is.EqualTo(DesktopMascotMath.Heights.Length - 1));
            Assert.That(DesktopMascotMath.Step(4, 1), Is.EqualTo(5));
            Assert.That(DesktopMascotMath.WindowSize(0).Height, Is.EqualTo(200), "smaller and larger than at first (user's request)");
            Assert.That(DesktopMascotMath.WindowSize(DesktopMascotMath.Heights.Length - 1).Height, Is.EqualTo(2200), "for large screens (user's request)");
            Assert.That(DesktopMascotMath.NearestIndex(560), Is.EqualTo(DesktopMascotMath.DefaultSizeIndex));
            Assert.That(DesktopMascotMath.NearestIndex(5000), Is.EqualTo(DesktopMascotMath.Heights.Length - 1));
            Assert.That(DesktopMascotMath.CanResize(0), Is.EqualTo((true, false)));
            Assert.That(DesktopMascotMath.CanResize(4), Is.EqualTo((true, true)));
            Assert.That(DesktopMascotMath.CanResize(DesktopMascotMath.Heights.Length - 1), Is.EqualTo((false, true)));
        }

        [Test]
        public void Framing_LooksAtTheAvatarFromTheFront_AndFitsItsHeight()
        {
            // The avatar faces -Z here, as a spawn point turned around would make it.
            var spawn = new Pose(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 180f, 0f));
            (Vector3 position, Quaternion rotation, float size) = DesktopMascotMath.Framing(spawn, 1.5f);

            Assert.That(Vector3.Distance(position, new Vector3(1f, 1.5f * 0.64f, -1f)), Is.LessThan(1e-4f), "in front, at the middle of the view");
            Assert.That(Vector3.Angle(rotation * Vector3.forward, Vector3.forward), Is.LessThan(0.01f), "looking back at the avatar");
            Assert.That(size, Is.EqualTo(1.5f * 0.66f).Within(1e-5f));
            Assert.That(position.y + size, Is.EqualTo(1.5f * 1.3f).Within(1e-4f), "a hand raised straight up stays in (user's report, 2026-12-01)");
            Assert.That(DesktopMascotMath.Framing(spawn, 0f).OrthographicSize, Is.GreaterThan(0f), "an unknown height uses a typical one");
        }

        [Test]
        public void Settings_KeepAPlaceOnTheScreens_AndDropOneMostlyOff()
        {
            var screens = new RectInt(-1920, 0, 3840, 1080);
            var kept = new MascotSettings { X = -1800, Y = 300, Height = 540 };
            Assert.That(MascotSettings.Usable(kept, screens).X, Is.EqualTo(-1800), "on the left monitor");

            var gone = new MascotSettings { X = 3000, Y = 300 };
            Assert.That(MascotSettings.Usable(gone, screens).X, Is.Null, "a monitor that is not there any more");

            var halfMissing = new MascotSettings { X = 100, Y = null };
            Assert.That(MascotSettings.Usable(halfMissing, screens).X, Is.Null);
            Assert.That(MascotSettings.Usable(new MascotSettings { Height = 99999 }, screens).Height, Is.EqualTo(2200), "the nearest step");
            Assert.That(MascotSettings.Usable(null, screens).Topmost, Is.True, "the defaults");
        }

        [Test]
        public void MostlyOn_NeedsHalfTheWindowOnTheScreens()
        {
            var screens = new RectInt(0, 0, 1000, 1000);
            Assert.That(DesktopMascotMath.MostlyOn(new RectInt(900, 0, 200, 100), screens), Is.True, "exactly half");
            Assert.That(DesktopMascotMath.MostlyOn(new RectInt(901, 0, 200, 100), screens), Is.False);
            Assert.That(DesktopMascotMath.MostlyOn(new RectInt(-500, -500, 100, 100), screens), Is.False);
        }

        [Test]
        public void StartPosition_IsNearTheBottomRight_AndOnTheScreen()
        {
            Assert.That(DesktopMascotMath.StartPosition(1920, 1080, 405, 540), Is.EqualTo(new Vector2Int(1920 - 405 - 48, 1080 - 540 - 96)));
            Assert.That(DesktopMascotMath.StartPosition(300, 300, 405, 540), Is.EqualTo(Vector2Int.zero));
        }
    }
}
