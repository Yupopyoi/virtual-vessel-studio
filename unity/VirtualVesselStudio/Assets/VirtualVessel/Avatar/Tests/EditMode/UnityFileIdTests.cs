using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using VirtualVessel.Avatar.UnityAssets;

namespace VirtualVessel.Avatar.Tests
{
    public sealed class UnityFileIdTests
    {
        // Reference values of the XXH64 specification (seed 0).
        [TestCase("", 0xEF46DB3751D8E999UL)]
        [TestCase("a", 0xD24EC4F1A98C6E5BUL)]
        [TestCase("abc", 0x44BC2CF5AD770999UL)]
        public void Xxh64_MatchesReferenceValues(string text, ulong expected)
        {
            Assert.That(Xxh64.Hash(Encoding.UTF8.GetBytes(text)), Is.EqualTo(expected));
        }

        [Test]
        public void Xxh64_LongInput_UsesTheStripeLoop()
        {
            // 69 bytes: two 32-byte stripes, then the 8-, 4-, and 1-byte tails.
            byte[] data = Encoding.UTF8.GetBytes("The quick brown fox jumps over the lazy dog, twice over the lazy dog.");

            Assert.That(data.Length, Is.EqualTo(69));
            Assert.That(Xxh64.Hash(data), Is.EqualTo(0x2288FAA37D584B80UL));
        }

        // Expected IDs were read from Unity 6000.6 with AssetDatabase.TryGetGUIDAndLocalFileIdentifier on
        // imported FBX files (decision record avatar-vrchat-import.md). Only the bone names are used here.
        [Test]
        public void GameObject_Root_MatchesUnity()
        {
            string key = UnityFileId.GameObjectKey(new string[0]);

            Assert.That(key, Is.EqualTo("Type:GameObject->//RootNode/root"));
            Assert.That(UnityFileId.FromKey(key), Is.EqualTo(919132149155446097L));
        }

        [Test]
        public void Transform_OfANestedBone_MatchesUnity()
        {
            string key = UnityFileId.ComponentKey(new[] { "アーマチュア", "Hips", "Spine", "Chest" }, "Transform");

            Assert.That(key, Is.EqualTo("Type:Transform->//RootNode/root/アーマチュア/Hips/Spine/Chest/Transform"));
            Assert.That(UnityFileId.FromKey(key), Is.EqualTo(6426348697440494197L));
        }

        [Test]
        public void SkinnedMeshRenderer_MatchesUnity()
        {
            string key = UnityFileId.ComponentKey(new[] { "body" }, "SkinnedMeshRenderer");

            Assert.That(UnityFileId.FromKey(key), Is.EqualTo(-1206874426333947015L));
        }

        [Test]
        public void Mesh_IsKeyedByName_MatchesUnity()
        {
            Assert.That(UnityFileId.FromKey(UnityFileId.MeshKey("body")), Is.EqualTo(-8545447256379345787L));
        }

        [Test]
        public void Assign_TakenId_MovesToTheNextCollisionNumber()
        {
            string key = UnityFileId.MeshKey("body");
            var taken = new HashSet<long>();

            long first = UnityFileId.Assign(key, taken);
            long second = UnityFileId.Assign(key, taken);

            Assert.That(first, Is.EqualTo(UnityFileId.FromKey(key, 0)));
            Assert.That(second, Is.EqualTo(UnityFileId.FromKey(key, 1)));
            Assert.That(taken, Has.Count.EqualTo(2));
        }
    }
}
