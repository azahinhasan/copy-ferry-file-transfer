using CopyFerry.Core.Protocol;
using System.Text.Json;

namespace CopyFerry.Tests;

public class FixtureTests
{
    static string Dir(string sub) => Path.Combine(AppContext.BaseDirectory, "fixtures", sub);

    public static TheoryData<string> WsFixtures() => new(Directory.GetFiles(Dir("ws"), "*.json").Select(Path.GetFileName)!);

    [Theory, MemberData(nameof(WsFixtures))]
    public void Ws_fixture_parses_and_type_matches_file_name(string file)
    {
        var e = Envelope.Parse(File.ReadAllBytes(Path.Combine(Dir("ws"), file)));
        Assert.Equal(Path.GetFileNameWithoutExtension(file), e.Type);
        Assert.Equal(JsonValueKind.Object, e.Data.ValueKind);
    }

    [Fact]
    public void Hello_fixture_reads_as_HelloData()
    {
        var hello = Envelope.Parse(File.ReadAllBytes(Path.Combine(Dir("ws"), "hello.json"))).DataAs<HelloData>();
        Assert.Equal(Envelope.ProtocolVersion, hello.Protocol);
        Assert.Equal("Pixel 9", hello.Name);
    }

    [Fact]
    public void Envelope_round_trips()
    {
        var e = Envelope.Create(MessageTypes.Ping);
        var back = Envelope.Parse(e.ToUtf8());
        Assert.Equal(e.Type, back.Type);
        Assert.Equal(e.Id, back.Id);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"type\":\"ping\"}")]
    public void Envelope_without_type_or_id_is_rejected(string json) =>
        Assert.ThrowsAny<JsonException>(() => Envelope.Parse(System.Text.Encoding.UTF8.GetBytes(json)));
}
