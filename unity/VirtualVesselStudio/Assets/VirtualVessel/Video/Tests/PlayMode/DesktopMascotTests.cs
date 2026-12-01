using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VirtualVessel.Core.Lifecycle;
using VirtualVessel.Core.State;
using VirtualVessel.UI.Mascot;
using VirtualVessel.Video.Mascot;
using Object = UnityEngine.Object;

namespace VirtualVessel.Video.Tests
{
    /// <summary>
    /// The desktop mascot with its native window (desktop mascot design): it draws only the avatar's layer on
    /// a clear background, opens and closes its window, and resizes from its menu's steps. Needs the plugin
    /// built by tools/native/build-mascot.ps1 and a desktop session.
    /// </summary>
    public sealed class DesktopMascotTests
    {
        private readonly List<Object> _objects = new List<Object>();
        private DesktopMascotService _mascot;

        [TearDown]
        public void TearDown()
        {
            _mascot?.Dispose();
            foreach (Object o in _objects)
            {
                Object.Destroy(o);
            }

            _objects.Clear();
        }

        [UnityTest]
        public IEnumerator Mascot_DrawsOnlyTheAvatarsLayer_OnAClearBackground()
        {
            if (!MascotNative.IsAvailable())
            {
                Assert.Ignore("The mascot plugin is not built (tools/native/build-mascot.ps1).");
            }

            int layer = LayerMask.NameToLayer(VideoService.AvatarLayerName);
            Assert.That(layer, Is.GreaterThanOrEqualTo(0), "the project has the Avatar layer");

            // A tall box as the avatar at the spawn point, and another beside it on the default layer.
            Cube(new Vector3(0f, 0.8f, 0f), layer);
            Cube(new Vector3(0.45f, 0.8f, 0f), 0);
            var loop = new ManualFrameLoop();
            _mascot = new DesktopMascotService(new FakeOutput(layer), () => new MascotSubject(new Pose(Vector3.zero, Quaternion.identity), 1.6f), loop, null, null, null);

            Assert.That(_mascot.Enter(new MascotLabels("Back", "On top", "Larger", "Smaller", "Mascot")), Is.True);
            Assert.That(_mascot.Active.Value, Is.True);
            for (int i = 0; i < 4; i++)
            {
                loop.Tick();
                yield return null;
            }

            Texture2D image = Read(_mascot.Target);
            _objects.Add(image);
            Assert.That(image.GetPixelBilinear(0.5f, 0.45f).a, Is.EqualTo(1f).Within(0.01f), "the avatar's layer is drawn opaque");
            Assert.That(image.GetPixelBilinear(0.05f, 0.95f).a, Is.EqualTo(0f).Within(0.01f), "the background is clear");

            // The other box would be at 0.45 m right of center, in the image's 0.79 m half width (1.6 × 0.66 × 0.75).
            Assert.That(image.GetPixelBilinear(0.5f - 0.45f / 1.584f, 0.45f).a, Is.EqualTo(0f).Within(0.01f), "other layers are not drawn");
            Assert.That(image.GetPixelBilinear(0.5f + 0.45f / 1.584f, 0.45f).a, Is.EqualTo(0f).Within(0.01f));

            (int width, int height) = DesktopMascotMath.WindowSize(DesktopMascotMath.DefaultSizeIndex);
            Assert.That(_mascot.Bounds?.width, Is.EqualTo(width));
            Assert.That(_mascot.Bounds?.height, Is.EqualTo(height));

            RectInt shown = _mascot.Bounds.Value;
            _mascot.Leave();
            Assert.That(_mascot.Active.Value, Is.False);
            Assert.That((_mascot.Settings.X, _mascot.Settings.Y), Is.EqualTo(((int?)shown.x, (int?)shown.y)), "the place is kept for next time");
            Assert.That(_mascot.Target, Is.Null);
            Assert.That(_mascot.Bounds, Is.Null);
        }

        [Test]
        public void Enter_WithoutTheAvatarLayer_DoesNotOpen()
        {
            if (!MascotNative.IsAvailable())
            {
                Assert.Ignore("The mascot plugin is not built (tools/native/build-mascot.ps1).");
            }

            _mascot = new DesktopMascotService(new FakeOutput(-1), () => null, new ManualFrameLoop(), null, null, null);

            Assert.That(_mascot.Enter(new MascotLabels("Back", "On top", "Larger", "Smaller", "Mascot")), Is.False, "before the video starts");
            Assert.That(_mascot.Active.Value, Is.False);
        }

        private void Cube(Vector3 position, int layer)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.position = position;
            cube.transform.localScale = new Vector3(0.3f, 1.6f, 0.3f);
            cube.layer = layer;
            _objects.Add(cube);
        }

        private static Texture2D Read(RenderTexture target)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = previous;
            return image;
        }

        private sealed class ManualFrameLoop : IFrameLoop
        {
            private readonly List<Action> _ticks = new List<Action>();

            public IDisposable Register(Action tick)
            {
                _ticks.Add(tick);
                return new Removal(() => _ticks.Remove(tick));
            }

            public void Tick()
            {
                foreach (Action tick in _ticks.ToArray())
                {
                    tick();
                }
            }

            private sealed class Removal : IDisposable
            {
                private readonly Action _remove;

                public Removal(Action remove)
                {
                    _remove = remove;
                }

                public void Dispose()
                {
                    _remove();
                }
            }
        }

        private sealed class FakeOutput : IStreamOutput
        {
            public FakeOutput(int avatarLayer)
            {
                AvatarLayer = avatarLayer;
            }

            public IReadOnlyObservable<Texture> Video { get; } = new ObservableValue<Texture>(null);

            public VideoSize Size => new VideoSize(1280, 720);

            public IStreamScreenLayer Screens => null;

            public int AvatarLayer { get; }

            public StreamCameraPose? Camera => null;
        }
    }
}
