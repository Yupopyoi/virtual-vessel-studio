using NUnit.Framework;
using UnityEngine;
using VirtualVessel.Avatar.SpringBones;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class SpringBoneChainsTests
    {
        [Test]
        public void Jumped_IsAPlacement_NotAMove()
        {
            // A model turned to face the camera after loading threw Usada Pekora's coat over her hips.
            Quaternion still = Quaternion.identity;

            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, new Vector3(0.05f, 0f, 0f), Quaternion.Euler(0f, 5f, 0f)), Is.False, "walking and turning");
            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, new Vector3(1f, 0f, 0f), still), Is.True, "moved a metre in a frame");
            Assert.That(SpringBoneChains.Jumped(Vector3.zero, still, Vector3.zero, Quaternion.Euler(0f, 180f, 0f)), Is.True, "turned around in a frame");
        }
    }
}
