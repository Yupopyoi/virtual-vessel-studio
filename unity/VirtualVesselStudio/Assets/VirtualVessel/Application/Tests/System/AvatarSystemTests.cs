using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VirtualVessel.Avatar;
using VirtualVessel.UI.Screens;

namespace VirtualVessel.Application.SystemTests
{
    /// <summary>Chapter AV, with the sample avatar and a copy of it that counts as another model.</summary>
    [Explicit(WhyExplicit)]
    [Category("Explicit")]
    public sealed class AvatarSystemTests : SystemTest
    {
        private static string Sample => Path.Combine(SystemApp.Repository, "tests", "samples", "otoha-chan.vrm");

        [UnityTest]
        [Timeout(300_000)]
        [Covers("AV-05")]
        [Covers("AV-06")]
        [Covers("AV-07")]
        public IEnumerator Avatars_AreSwitched_RefusedAndUnregistered()
        {
            IAvatarService avatars = App.Services.Avatars;
            string other = Path.Combine(App.Files, "other.vrm");
            File.WriteAllBytes(other, Glb.WithPadding(File.ReadAllBytes(Sample)));
            yield return Import(Sample, AvatarProblem.None);
            yield return Import(other, AvatarProblem.None);
            Assert.That(avatars.Avatars.Value.Count, Is.EqualTo(2));

            SetupScreen setup = App.OpenSetup(SetupScreen.AvatarPage);
            setup.AvatarTabs.value = SetupScreen.AvatarInUseTab;
            AvatarCard card = setup.Q<AvatarCard>();
            for (int i = 0; i < 5; i++)
            {
                string next = avatars.Avatars.Value.First(entry => entry.Id != avatars.CurrentAvatarId.Value).Id;
                card.Choice.value = next;
                yield return SystemApp.Until(() => avatars.CurrentAvatarId.Value == next && avatars.State.Value == AvatarState.Ready, 60, "the other avatar is ready");
                yield return null;
                Assert.That(ModelsInScene(), Is.EqualTo(1), "An earlier avatar stays.");
            }

            string current = avatars.CurrentAvatarId.Value;
            string wrong = Path.Combine(App.Files, "wrong.vrm");
            File.WriteAllText(wrong, "This is not a model.");
            yield return Import(wrong, AvatarProblem.NotVrm);
            yield return Import(Sample, AvatarProblem.AlreadyImported);
            Assert.That(avatars.CurrentAvatarId.Value, Is.EqualTo(current));
            Assert.That(avatars.State.Value, Is.EqualTo(AvatarState.Ready));

            string unused = avatars.Avatars.Value.First(entry => entry.Id != current).Id;
            setup.AvatarTabs.value = SetupScreen.AvatarRegistrationTab;
            yield return null;
            SystemApp.Press(setup.Q<AvatarRegistrationCard>().RemoveButtons[unused]);
            yield return App.Confirm();
            yield return SystemApp.Until(() => avatars.Avatars.Value.Count == 1, 20, "the avatar is unregistered");
            Assert.That(avatars.Avatars.Value[0].Id, Is.EqualTo(current));
            Assert.That(File.Exists(other) && File.Exists(Sample), Is.True);
        }

        // The file screen is Windows' own, so the file goes straight to the service.
        private IEnumerator Import(string path, AvatarProblem expected)
        {
            Task<AvatarImportResult> import = App.Services.Avatars.ImportAsync(path, _ => Task.FromResult(true), CancellationToken.None);
            yield return SystemApp.Finish(import, 60, "the model is registered");
            Assert.That(import.Result.Problem, Is.EqualTo(expected));
            yield return SystemApp.Until(() => App.Services.Avatars.State.Value != AvatarState.Loading, 60, "the avatar is loaded");
        }

        private static int ModelsInScene()
        {
            return UnityEngine.Object.FindObjectsByType<Animator>().Count(animator => animator.isHuman);
        }

        private static class Glb
        {
            private const int HeaderBytes = 12;
            private const int ChunkHeaderBytes = 8;
            private const int Padding = 4;

            /// <summary>The same model with four more spaces after its JSON, which the format allows: another file to the application. Pure.</summary>
            public static byte[] WithPadding(byte[] glb)
            {
                int json = BitConverter.ToInt32(glb, HeaderBytes);
                int end = HeaderBytes + ChunkHeaderBytes + json;
                var padded = new byte[glb.Length + Padding];
                Array.Copy(glb, padded, end);
                for (int i = 0; i < Padding; i++)
                {
                    padded[end + i] = (byte)' ';
                }

                Array.Copy(glb, end, padded, end + Padding, glb.Length - end);
                BitConverter.GetBytes(padded.Length).CopyTo(padded, 8);
                BitConverter.GetBytes(json + Padding).CopyTo(padded, HeaderBytes);
                return padded;
            }
        }
    }
}
