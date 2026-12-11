using NUnit.Framework;
using UnityEngine;
using VirtualVessel.UI.StageEditing;

namespace VirtualVessel.UI.Tests
{
    /// <summary>How the stage view panel turns pointer moves into the view's moves (Stage detailed design 7.4).</summary>
    public sealed class StageViewPanelTests
    {
        [Test]
        public void TheStage_TurnsWithThePointer()
        {
            // Left and right as in Unity's Scene View; up and down the other way, the user's choice (2026-11-22).
            Assert.That(StageViewPanel.OrbitFor(new Vector2(10f, 0f)).x, Is.LessThan(0f), "Dragging right moves the viewpoint left.");
            Assert.That(StageViewPanel.OrbitFor(new Vector2(0f, 10f)).y, Is.GreaterThan(0f), "Dragging down raises the viewpoint.");
            Assert.That(StageViewPanel.OrbitFor(new Vector2(10f, 10f), invertX: true, invertY: false), Is.EqualTo(new Vector2(4f, 3f)), "Each direction can be reversed.");
            Assert.That(StageViewPanel.OrbitFor(new Vector2(10f, 10f), invertX: false, invertY: true), Is.EqualTo(new Vector2(-4f, -3f)));
        }
    }
}
