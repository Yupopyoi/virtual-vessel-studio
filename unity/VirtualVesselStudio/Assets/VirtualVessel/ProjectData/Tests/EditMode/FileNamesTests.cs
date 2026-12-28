using NUnit.Framework;
using VirtualVessel.ProjectData.DataRoot;

namespace VirtualVessel.ProjectData.Tests
{
    public sealed class FileNamesTests
    {
        [TestCase("base.wav", true)]
        [TestCase("ja", true)]
        [TestCase("voice-1", true)]
        [TestCase(".", false)]
        [TestCase("..", false)]
        [TestCase("../x.wav", false)]
        [TestCase("a/b", false)]
        [TestCase("a\\b", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsPlainName_RefusesAnythingThatCouldLeaveItsFolder(string name, bool plain)
        {
            Assert.That(FileNames.IsPlainName(name), Is.EqualTo(plain));
        }
    }
}
