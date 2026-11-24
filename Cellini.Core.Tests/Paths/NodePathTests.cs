using Cellini.Core.Paths;

namespace Cellini.Core.Tests.Paths;

public class NodePathTests
{
    [Theory]
    [InlineData("vfs:///")]
    [InlineData("vfs:///C:/dir/a.txt")]
    [InlineData("vfs:///home/me/10:00:00.log")]
    [InlineData("vfs:///C:/dir/a.zip/:archive/sub/inner.zip/:archive/x.txt")]
    [InlineData("vfs:///dir/%3Aleading/100%25/a%3Fb%23c")]
    [InlineData("vfs://server/share/dir")]
    public void Parse_RoundTrips(string text)
    {
        Assert.Equal(text, NodePath.Parse(text).ToString());
    }

    [Fact]
    public void Parse_DistinguishesFacetStepsFromNames()
    {
        var path = NodePath.Parse("vfs:///a.zip/:archive/%3Aname");

        Assert.Equal([new NodePathSegment("a.zip"), new NodePathSegment("archive", IsFacetStep: true), new NodePathSegment(":name")], path.Segments.ToArray());
    }

    [Fact]
    public void ToString_EncodesOnlyLeadingColonInNames()
    {
        var path = NodePath.CreateRoot("vfs").Append(":a:b").AppendFacet("music");

        Assert.Equal("vfs:///%3Aa:b/:music", path.ToString());
    }

    [Fact]
    public void ToString_EncodesSlashAndPercent()
    {
        var path = NodePath.CreateRoot("vfs").Append("a/b%c");

        Assert.Equal("vfs:///a%2Fb%25c", path.ToString());
        Assert.Equal(path, NodePath.Parse(path.ToString()));
    }

    [Fact]
    public void Parse_DecodesUtf8()
    {
        Assert.Equal("Müsik", NodePath.Parse("vfs:///M%C3%BCsik").Segments[0].Name);
    }

    [Fact]
    public void Parse_IgnoresTrailingSlash()
    {
        Assert.Equal(NodePath.Parse("vfs:///C:"), NodePath.Parse("vfs:///C:/"));
    }

    [Theory]
    [InlineData("C:\\dir")]
    [InlineData("/home/me")]
    [InlineData("vfs:///a//b")]
    [InlineData("vfs:///a?b")]
    [InlineData("vfs:///a/%zz")]
    [InlineData("1vfs:///a")]
    public void TryParse_RejectsInvalidPaths(string text)
    {
        Assert.False(NodePath.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Parent_And_Truncate()
    {
        var path = NodePath.Parse("vfs:///C:/dir/sub");

        Assert.Equal(NodePath.Parse("vfs:///C:/dir"), path.Parent);
        Assert.Equal(NodePath.Parse("vfs:///C:"), path.Truncate(1));
        Assert.Null(NodePath.Parse("vfs:///").Parent);
        Assert.True(path.Truncate(1).IsAncestorOrSelfOf(path));
        Assert.False(path.IsAncestorOrSelfOf(path.Truncate(1)));
    }

    [Fact]
    public void Rebase_ReplacesAncestorOnly()
    {
        var path = NodePath.Parse("vfs:///C:/dir/sub/a.txt");

        Assert.Equal(NodePath.Parse("vfs:///C:/renamed/sub/a.txt"), path.Rebase(NodePath.Parse("vfs:///C:/dir"), NodePath.Parse("vfs:///C:/renamed")));
        Assert.Equal(NodePath.Parse("vfs:///C:/b.txt"), path.Rebase(path, NodePath.Parse("vfs:///C:/b.txt")));
        Assert.Same(path, path.Rebase(NodePath.Parse("vfs:///C:/other"), NodePath.Parse("vfs:///C:/renamed")));
    }

    [Fact]
    public void Equality_IgnoresSchemeCase()
    {
        Assert.Equal(NodePath.Parse("VFS:///a"), NodePath.Parse("vfs:///a"));
        Assert.NotEqual(NodePath.Parse("vfs:///A"), NodePath.Parse("vfs:///a"));
    }
}
