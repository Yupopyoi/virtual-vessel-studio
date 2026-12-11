using System.IO;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using VirtualVessel.UI.Localization;
using VirtualVessel.VoiceLab;
using VirtualVessel.VoiceLab.Design;

namespace VirtualVessel.UI.Tests
{
    /// <summary>The string tables have a text for every word of STEP 1's shelf (services/voice-lab/voicelab/shelf.json).</summary>
    public sealed class VoiceLabShelfTextTests
    {
        private static string RepositoryShelf => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "services", "voice-lab", "voicelab", "shelf.json"));

        private static VoiceLabShelf Load()
        {
            VoiceLabShelf shelf = ShelfFile.Parse(File.ReadAllText(RepositoryShelf, Encoding.UTF8), out string problem);
            Assert.That(problem, Is.Null);
            return shelf;
        }

        [Test]
        public void EveryGroupWordAndExample_HasItsTextsInEveryTable()
        {
            // Built from the shelf's ids rather than declared, so the key test of the string tables does not see them.
            VoiceLabShelf shelf = Load();
            string folder = Path.Combine(Application.dataPath, "VirtualVessel", "UI", "Strings");
            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                StringTable table = StringTable.Parse(File.ReadAllText(file, Encoding.UTF8));
                foreach (VoiceLabShelfGroup group in shelf.Groups)
                {
                    Assert.That(table.Strings.Keys, Does.Contain(group.NameKey), file);
                }

                foreach (VoiceLabShelfWord word in shelf.Words)
                {
                    Assert.That(table.Strings.Keys, Does.Contain(word.LabelKey), file);
                    Assert.That(table.Strings.Keys, Does.Contain(word.PhraseKey), file);
                }

                foreach (VoiceLabExample example in shelf.Examples)
                {
                    Assert.That(table.Strings.Keys, Does.Contain(example.NameKey), file);
                }
            }
        }
    }
}
