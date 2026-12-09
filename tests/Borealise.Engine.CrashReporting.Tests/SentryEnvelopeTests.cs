// SPDX-FileCopyrightText: 2026 Norbert Podbiegły (Norelock) <https://github.com/notnorelock>
// SPDX-License-Identifier: MIT
// Part of Borealise.Engine. Last modified 2026-12-05.

using System.Text;
using System.Text.Json.Nodes;

namespace Borealise.Engine.CrashReporting.Tests;

public sealed class SentryEnvelopeTests
{
    private const string Mapping = """
        { "Entries": [
          { "Kind": "Type", "Original": "Game.Player", "Obfuscated": "a" },
          { "Kind": "Type", "Original": "Game.Player/<Jump>d__3", "Obfuscated": "a/b" },
          { "Kind": "Type", "Original": "Game.BadMove", "Obfuscated": "c" },
          { "Kind": "Method", "Original": "Game.Player::Jump", "Obfuscated": "a::d" },
          { "Kind": "Field", "Original": "Game.Player::_speed", "Obfuscated": "a::e" }
        ] }
        """;

    private static ObfuscationMap Map() => ObfuscationMap.Load(new MemoryStream(Encoding.UTF8.GetBytes(Mapping)));

    [Fact]
    public void TheMap_TurnsBackTypes_NestedEitherWay_AndMembersOfTheirRenamedType()
    {
        var map = Map();
        Assert.Equal(("Game.Player", "Game.Player+<Jump>d__3", "Game.Player/<Jump>d__3"), (map.Type("a"), map.Type("a+b"), map.Type("a/b")));
        Assert.Equal(("Jump", (string?)null, (string?)null), (map.Member("a", "d"), map.Member("c", "d"), map.Type("Other")));
    }

    [Fact]
    public void AnEvent_GetsItsNamesBack_AndOtherItemsStayAsTheyCame()
    {
        const string Event = """{"release":"Game@1","exception":{"values":[{"type":"c","stacktrace":{"frames":[{"module":"a","function":"d"},{"module":"a+b","function":"MoveNext"},{"module":"System.Threading.Tasks.Task","function":"Wait"}]}}]}}""";
        var attachment = new byte[] { 1, 10, 2, 0 };
        var envelope = Encoding.UTF8.GetBytes($"{{\"event_id\":\"1\"}}\n{{\"type\":\"event\"}}\n{Event}\n{{\"type\":\"attachment\",\"length\":4}}\n")
            .Concat(attachment).Concat("\n"u8.ToArray()).ToArray();

        Assert.Equal("Game@1", SentryEnvelope.Release(envelope));
        var lines = SentryEnvelope.Deobfuscate(envelope, Map());

        var text = Encoding.UTF8.GetString(lines).Split('\n');
        Assert.Equal("{\"event_id\":\"1\"}", text[0]);
        var exception = JsonNode.Parse(text[2])!["exception"]!["values"]![0]!;
        var frames = exception["stacktrace"]!["frames"]!.AsArray().Select(f => $"{f!["module"]}::{f["function"]}");
        Assert.Equal("Game.BadMove", (string?)exception["type"]);
        Assert.Equal(["Game.Player::Jump", "Game.Player+<Jump>d__3::MoveNext", "System.Threading.Tasks.Task::Wait"], frames);
        Assert.Equal(text[2].Length, (int)JsonNode.Parse(text[1])!["length"]!);
        Assert.Equal(attachment, lines[^5..^1]);
    }

    [Fact]
    public void ABrokenEnvelope_IsAFormatError()
    {
        Assert.Throws<FormatException>(() => SentryEnvelope.Deobfuscate("{}\n{\"type\":\"event\",\"length\":99}\n{}"u8, Map()));
        Assert.Throws<FormatException>(() => SentryEnvelope.Release("{}\nnot json\n"u8));
    }
}
