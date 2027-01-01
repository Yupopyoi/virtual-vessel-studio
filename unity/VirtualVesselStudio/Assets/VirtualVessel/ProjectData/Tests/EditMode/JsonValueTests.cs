using System;
using System.Linq;
using NUnit.Framework;
using VirtualVessel.ProjectData.Config;

namespace VirtualVessel.ProjectData.Tests
{
    public sealed class JsonValueTests
    {
        [Test]
        public void Fields_ComeWithTheirKindAndPlace()
        {
            JsonValue root = JsonValue.Parse("{\"text\":\"2026-12-30T00:00:00Z\",\"whole\":3,\"part\":0.5,\"on\":true,\"none\":null,\"list\":[{\"a\":1},2]}", 8);

            Assert.That(root.Kind, Is.EqualTo(JsonKind.Object));
            Assert.That(root["text"].AsText(), Is.EqualTo("2026-12-30T00:00:00Z"), "A text that looks like a date stays as it is.");
            Assert.That(root["whole"].AsNumber(), Is.EqualTo(3));
            Assert.That(root["part"].AsNumber(), Is.EqualTo(0.5));
            Assert.That(root["on"].AsBool(), Is.True);
            Assert.That(root["none"].Kind, Is.EqualTo(JsonKind.Null));
            Assert.That(root["missing"], Is.Null);
            Assert.That(root["text"]["inside"], Is.Null, "Not an object.");
            Assert.That(root["list"].Items.Select(item => item.Kind), Is.EqualTo(new[] { JsonKind.Object, JsonKind.Number }));
            Assert.That(root["list"].Items.First()["a"].Path, Is.EqualTo("list[0].a"));
            Assert.That(root["text"].Items, Is.Empty);
        }

        [Test]
        public void AnotherKind_IsNotConverted()
        {
            JsonValue root = JsonValue.Parse("{\"text\":\"3\",\"number\":3}", 8);
            Assert.Throws<InvalidOperationException>(() => root["text"].AsNumber());
            Assert.Throws<InvalidOperationException>(() => root["number"].AsText());
            Assert.Throws<InvalidOperationException>(() => root["number"].AsBool());
        }

        [TestCase("[]")]
        [TestCase("{\"a\":1} {}")]
        [TestCase("{\"a\":")]
        [TestCase("{\"a\":[[[1]]]}")]
        public void WhatIsNotOneObjectInTheDepth_IsRefused(string json)
        {
            Assert.Throws<FormatException>(() => JsonValue.Parse(json, 3));
        }

        [Test]
        public void ParseList_ReadsAList()
        {
            JsonValue list = JsonValue.ParseList("[{\"name\":\"a\"},2]", 4);

            Assert.That(list.Kind, Is.EqualTo(JsonKind.List));
            Assert.That(list.Items.First()["name"].AsText(), Is.EqualTo("a"));
            Assert.That(list.Items.Last().AsNumber(), Is.EqualTo(2));
        }

        [TestCase("{}")]
        [TestCase("[] []")]
        [TestCase("")]
        [TestCase("[[[[[]]]]]")]
        public void ParseList_RefusesAnythingElse(string json)
        {
            Assert.Throws<FormatException>(() => JsonValue.ParseList(json, 4));
        }
    }
}
