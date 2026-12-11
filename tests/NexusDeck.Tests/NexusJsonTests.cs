using System.Text.Json;

public class NexusJsonTests
{
    static JsonElement J(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public void TextReadsStringsAndNumbersOnly()
    {
        var e = J("""{"a":"x","n":12,"b":true,"o":{},"z":null}""");
        Assert.Equal("x", NexusJson.S(e, "a"));
        Assert.Equal("12", NexusJson.S(e, "n"));
        Assert.Equal("", NexusJson.S(e, "b"));
        Assert.Equal("", NexusJson.S(e, "o"));
        Assert.Equal("", NexusJson.S(e, "z"));
        Assert.Equal("", NexusJson.S(e, "missing"));
        Assert.Equal("", NexusJson.S(J("[1]"), "a"));
    }

    [Fact]
    public void NumberIsNonNegativeAndLenient()
    {
        var e = J("""{"a":"42","b":-5,"c":"x","d":3.5}""");
        Assert.Equal(42, NexusJson.Number(e, "a"));
        Assert.Equal(0, NexusJson.Number(e, "b"));
        Assert.Equal(0, NexusJson.Number(e, "c"));
        Assert.Equal(0, NexusJson.Number(e, "d"));
    }

    [Fact]
    public void InputIsTrimmedAndCut()
    {
        Assert.Equal("abc", NexusJson.Input(J("""{"a":"  abcdef "}"""), "a", 3));
    }

    [Fact]
    public void ChildAndArrayOfToleratesWrongKinds()
    {
        Assert.Equal(JsonValueKind.Undefined, NexusJson.Child(J("[]"), "a").ValueKind);
        Assert.Empty(NexusJson.ArrayOf(J("{}")));
        Assert.Equal(2, NexusJson.ArrayOf(J("[1,2]")).Count());
    }

    [Theory]
    [InlineData("skyrimspecialedition", true)]
    [InlineData("fallout4", true)]
    [InlineData("x_y-z", true)]
    [InlineData("", false)]
    [InlineData("Skyrim", false)]
    [InlineData("-bad", false)]
    [InlineData("a/b", false)]
    public void GameDomain(string domain, bool valid) => Assert.Equal(valid, NexusJson.ValidGame(domain));
}
