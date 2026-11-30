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
            Assert.That(DesktopMascotMath.Step(2, 1), Is.EqualTo(3));
        }

        [Test]
        public void Framing_LooksAtTheAvatarFromTheFront_AndFitsItsHeight()
        {
            // The avatar faces -Z here, as a spawn point turned around would make it.
            var spawn = new Pose(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 180f, 0f));
            (Vector3 position, Quaternion rotation, float size) = DesktopMascotMath.Framing(spawn, 1.5f);

            Assert.That(Vector3.Distance(position, new Vector3(1f, 0.75f, -1f)), Is.LessThan(1e-4f), "in front, at half the height");
            Assert.That(Vector3.Angle(rotation * Vector3.forward, Vector3.forward), Is.LessThan(0.01f), "looking back at the avatar");
            Assert.That(size, Is.EqualTo(1.5f * 1.15f / 2f).Within(1e-5f));
            Assert.That(DesktopMascotMath.Framing(spawn, 0f).OrthographicSize, Is.GreaterThan(0f), "an unknown height uses a typical one");
        }

        [Test]
        public void StartPosition_IsNearTheBottomRight_AndOnTheScreen()
        {
            Assert.That(DesktopMascotMath.StartPosition(1920, 1080, 405, 540), Is.EqualTo(new Vector2Int(1920 - 405 - 48, 1080 - 540 - 96)));
            Assert.That(DesktopMascotMath.StartPosition(300, 300, 405, 540), Is.EqualTo(Vector2Int.zero));
        }
    }
}
