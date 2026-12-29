// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-29.

using Newtonsoft.Json;

namespace Borealise.Engine.Serialization.Tests;

public class SettingsSafetyTests
{
    public sealed class Holder
    {
        public object? Payload { get; set; }
    }

    public sealed class Strict
    {
        public int Value { get; set; }
    }

    public enum Mode
    {
        Normal,
        FastForward,
    }

    [Fact]
    public void TypeNameHandling_IsDisabled()
    {
        var settings = BrlsJson.CreateSettings();
        Assert.Equal(TypeNameHandling.None, settings.TypeNameHandling);
        Assert.Equal(MetadataPropertyHandling.Ignore, settings.MetadataPropertyHandling);
    }

    [Fact]
    public void TypeMetadata_InDataIsNotHonored()
    {
        // A classic gadget payload; must never be instantiated.
        const string json = """{"payload":{"$type":"System.IO.FileInfo, System.IO.FileSystem","fileName":"x"}}""";
        var holder = BrlsJson.Deserialize<Holder>(json);
        Assert.IsNotType<FileInfo>(holder.Payload);
    }

    [Fact]
    public void TypeMetadata_OnKnownTypeIsRejectedAsUnknownMember() =>
        Assert.Throws<JsonSerializationException>(() => BrlsJson.Deserialize<Strict>("""{"$type":"X","value":1}"""));

    [Fact]
    public void UnknownMembers_AreErrors() =>
        Assert.Throws<JsonSerializationException>(() => BrlsJson.Deserialize<Strict>("""{"value":1,"other":2}"""));

    [Fact]
    public void Names_AreCamelCase() =>
        Assert.Contains("\"value\"", BrlsJson.Serialize(new Strict { Value = 1 }), StringComparison.Ordinal);

    [Fact]
    public void Enums_AreCamelCaseStrings_AndIntegersRejected()
    {
        Assert.Equal("\"fastForward\"", BrlsJson.Serialize(Mode.FastForward));
        Assert.Equal(Mode.FastForward, BrlsJson.Deserialize<Mode>("\"fastForward\""));
        Assert.ThrowsAny<JsonException>(() => BrlsJson.Deserialize<Mode>("1"));
    }

    [Fact]
    public void Dates_AreNotAutoParsed()
    {
        var holder = BrlsJson.Deserialize<Holder>("""{"payload":"2026-01-01T00:00:00Z"}""");
        Assert.IsType<string>(holder.Payload);
    }

    [Fact]
    public void FilesHaveTheSameLineEndsOnEverySystem_AndTextsStayTexts()
    {
        var text = BrlsJson.ToText(BrlsJson.Parse("""{ "at": "2026-12-29T10:00:00", "list": [1, 2.0] }"""));
        Assert.Equal("{\n  \"at\": \"2026-12-29T10:00:00\",\n  \"list\": [\n    1,\n    2.0\n  ]\n}", text);
        Assert.DoesNotContain('\r', BrlsJson.Serialize(new Strict { Value = 1 }));
        Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => BrlsJson.Parse("{} rest"));
    }
}
