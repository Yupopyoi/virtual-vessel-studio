using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.VoiceLab.Design;

namespace VirtualVessel.VoiceLab.Tests
{
    /// <summary>STEP 1's shelf as the scripts define it (services/voice-lab/voicelab/shelf.json).</summary>
    public sealed class ShelfFileTests
    {
        private static string RepositoryShelf => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "services", "voice-lab", "voicelab", "shelf.json"));

        private static VoiceLabShelf Load()
        {
            VoiceLabShelf shelf = ShelfFile.Parse(File.ReadAllText(RepositoryShelf, Encoding.UTF8), out string problem);
            Assert.That(problem, Is.Null);
            return shelf;
        }

        [Test]
        public void TheScriptsShelf_GroupsItsWords_AndStartsWithTheMainGroups()
        {
            VoiceLabShelf shelf = Load();
            Assert.That(shelf.Groups.Where(g => g.Main).Select(g => g.Id), Is.EqualTo(new[] { "voice", "person", "pitch", "energy" }));
            Assert.That(shelf.GroupOf("airy").Id, Is.EqualTo("quality"));
            Assert.That(shelf.GroupOf("airy").PickOne, Is.False, "Resonance and breath share a group.");
            Assert.That(shelf.Start(), Is.EquivalentTo(new[] { "female", "p20", "light", "attentive", "friendly" }));
            Assert.That(shelf.Word("soft").IsDefault, Is.True);
            Assert.That(shelf.Examples.Select(e => e.Id), Has.Member("low-calm-male"));
            Assert.That(shelf.Word("friendly").IsDefault, Is.True, "The character's start word is in the base, so its sample is the base.");
            Assert.That(shelf.GroupOf("shy").Id, Is.EqualTo("character"));
            Assert.That(shelf.DefaultLine, Does.StartWith("今日はとてもいい天気ですね。"), "The Japanese line, which generate.py reads too.");
        }

        [TestCase("{\"schemaVersion\":2}")]
        [TestCase("not json")]
        [TestCase("{\"schemaVersion\":1,\"groups\":[{\"id\":\"g\"}],\"slots\":[],\"words\":[{\"id\":\"w\",\"slot\":\"missing\"}]}")]
        [TestCase("{\"schemaVersion\":1,\"groups\":[],\"slots\":[],\"words\":[],\"lines\":{\"en\":\"Hello.\"}}")]
        public void AShelfThisVersionCannotRead_IsRefusedWithAReason(string json)
        {
            Assert.That(ShelfFile.Parse(json, out string problem), Is.Null);
            Assert.That(problem, Is.Not.Empty);
        }
    }
}
