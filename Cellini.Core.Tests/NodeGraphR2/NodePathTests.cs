using Cellini.Core.NodeGraphR2;

namespace Cellini.Core.Tests.NodeGraphR2;

// Samples from design/NodeGraph.md, "Facet context", "Navigation" and "Paths and schemes"
public class NodePathTests
{
    [Fact]
    public void Parse_SplitsIntoSteps()
    {
        Assert.Equal([new(""), new("folder"), new("album")], Steps("node:///folder/album"));
        Assert.Equal([new(""), new("folder"), new("album", "music"), new("track1")], Steps("node:///folder/album:music:/track1"));
        Assert.Equal([new("", "music"), new("MyLibrary")], Steps("node:///:music:/MyLibrary"));
        Assert.Equal([new(""), new("C:"), new("dir"), new("10:00:00.log")], Steps("node:///C:/dir/10:00:00.log"));
    }

    [Theory]
    [InlineData("folder/album", "folder:node:/album:node:", null)]
    [InlineData("folder/album:music:", "folder:node:/album:music:", "music")]
    [InlineData("folder/album:music:/track1", "folder:node:/album:music:/track1:music:", "music")]
    [InlineData("folder/album:music:/track1:node:", "folder:node:/album:music:/track1:node:", null)]
    [InlineData("folder/album:music:/track1:lyrics:", "folder:node:/album:music:/track1:lyrics:", "lyrics")]
    [InlineData("folder/album:music:/track1:lyrics:/line1", "folder:node:/album:music:/track1:lyrics:/line1:lyrics:", "lyrics")]
    [InlineData("folder/album:music:/track1/wave1", "folder:node:/album:music:/track1:music:/wave1:music:", "music")]
    [InlineData("folder/album:music:/track1/wave1:node:", "folder:node:/album:music:/track1:music:/wave1:node:", null)]
    [InlineData("a.zip:archive:/sub/x.txt", "a.zip:archive:/sub:archive:/x.txt:archive:", "archive")]
    [InlineData("a.zip:archive:/sub/x.txt:text:", "a.zip:archive:/sub:archive:/x.txt:text:", "text")]
    [InlineData("folder/album:music:/track1::", "folder:node:/album:music:/track1:node:", null)]
    [InlineData("folder/album:music:/track1::/wave1", "folder:node:/album:music:/track1:node:/wave1:node:", null)]
    [InlineData("folder/album:music:/track1:.:", "folder:node:/album:music:/track1:node:", null)]
    public void Parse_ResolvesFacetContext(string written, string fullyResolved, string? facet)
    {
        var path = NodePath.Parse("node:///" + written);

        Assert.Equal("node:///" + fullyResolved, path.ToFullyResolvedString());
        Assert.Equal(facet, path.Facet);
        Assert.Equal(facet is null, path.IsCnodePath);
    }

    [Fact]
    public void Parse_ResolvesDefaultContextOfSugarScheme()
    {
        var path = NodePath.Parse("music:///folder/album:node:/track1.mp3:.:");

        Assert.Equal("music", path.DefaultContext);
        Assert.Equal("music", path.Facet);
        Assert.Equal("music:///folder:music:/album:node:/track1.mp3:music:", path.ToFullyResolvedString());
    }

    [Theory]
    [InlineData("node:///")]
    [InlineData("node:///folder/album")]
    [InlineData("node:///folder/album:music:/track1")]
    [InlineData("node:///folder/album:music:/track1::")]
    [InlineData("node:///folder/album:music:/track1::/wave1")]
    [InlineData("node:///:music:")]
    [InlineData("node:///:music:/MyLibrary/album/track1")]
    [InlineData("node:///C:/dir/10:00:00.log")]
    [InlineData("node:///usr/share/man/File::Spec.3pm.gz")]
    [InlineData("node:///home/me/notes:")]
    [InlineData("node:///home/me/a:b%3A")]
    [InlineData("node:///C%3A:fs:")]
    [InlineData("node:///a:music:/x%3A::")]
    [InlineData("node:///folder/item:music:lyrics:")]
    [InlineData("node:///C:/dir/50%25 off/what%3F/%23notes")]
    [InlineData("node://server/share/dir")]
    public void Parse_RoundTrips(string text)
    {
        Assert.Equal(text, NodePath.Parse(text).ToString());
    }

    [Theory]
    [InlineData("node:///folder/album:node:", "node:///folder/album")]
    [InlineData("node:///folder/album:music:/track1:music:", "node:///folder/album:music:/track1")]
    [InlineData("node:///folder/album:music:/track1:node:", "node:///folder/album:music:/track1::")]
    [InlineData("node:///folder/album:music:/track1:.:", "node:///folder/album:music:/track1::")]
    [InlineData("node:///::/folder", "node:///folder")]
    [InlineData("node:///folder/", "node:///folder")]
    [InlineData("node:///folder/./sub/../album", "node:///folder/album")]
    [InlineData("node:///..", "node:///")]
    [InlineData("node:///home/me/notes%3A", "node:///home/me/notes:")]
    [InlineData("NODE:///folder", "node:///folder")]
    [InlineData("music:///folder/album:node:/track1.mp3:.:", "music:///folder/album::/track1.mp3:music:")]
    public void Parse_Canonicalizes(string text, string expected)
    {
        Assert.Equal(expected, NodePath.Parse(text).ToString());
    }

    [Fact]
    public void Parse_DecodesNames()
    {
        Assert.Equal("notes:", NodePath.Parse("node:///home/me/notes:").Name);
        Assert.Equal("C:", NodePath.Parse("node:///C:/dir").Steps[1].Name);
        Assert.Equal("a:b:", NodePath.Parse("node:///a:b%3A").Name);
        Assert.Equal(("C:", "fs"), (NodePath.Parse("node:///C%3A:fs:").Name, NodePath.Parse("node:///C%3A:fs:").Facet));
        Assert.Equal("item:music", NodePath.Parse("node:///folder/item:music:lyrics:").Steps[^1].Name);
        Assert.Equal("lyrics", NodePath.Parse("node:///folder/item:music:lyrics:").Facet);
    }

    [Theory]
    [InlineData("node:///folder/item:music::lyrics:")]
    [InlineData("node:///C::fs:")]
    [InlineData("node:///folder/item:Music:")]
    [InlineData("node:///folder/:music:")]
    [InlineData("node:///folder//album")]
    [InlineData("node:///folder?x")]
    [InlineData("node:///folder#x")]
    [InlineData("node:///a%2")]
    [InlineData("/folder")]
    [InlineData("9p:///folder")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(NodePath.TryParse(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Fact]
    public void Equals_ComparesCanonicalStepsOrdinally()
    {
        Assert.Equal(NodePath.Parse("node:///folder/album"), NodePath.Parse("node:///folder/album:node:"));
        Assert.NotEqual(NodePath.Parse("node:///folder/Album"), NodePath.Parse("node:///folder/album"));
        Assert.NotEqual(NodePath.Parse("node:///folder/album"), NodePath.Parse("node:///folder/album:music:"));
    }

    [Theory]
    [InlineData("a/b:music:", "a")]
    [InlineData("folder/album:music:/track1", "folder/album:music:")]
    [InlineData("folder/album:music:/track1:lyrics:/line1", "folder/album:music:/track1:lyrics:")]
    [InlineData("folder", "")]
    public void Up_RemovesLastStep(string start, string expected)
    {
        Assert.Equal(NodePath.Parse("node:///" + expected), NodePath.Parse("node:///" + start).Up());
    }

    [Fact]
    public void Up_IsNullForRoot()
    {
        Assert.Null(NodePath.Root.Up());
        Assert.Null(NodePath.Parse("node:///:music:").Up());
    }

    [Theory]
    [InlineData("a/b:music:", "", "a/b")]
    [InlineData("a/b:music:", ".", "a/b")]
    [InlineData("a/b", "lyrics", "a/b:lyrics:")]
    [InlineData("folder/album:music:/track1", "", "folder/album:music:/track1::")]
    [InlineData("folder/album:music:/track1::", "music", "folder/album:music:/track1")]
    public void SwitchContext_ReplacesFacetOfLastStep(string start, string facetSwitch, string expected)
    {
        Assert.Equal(NodePath.Parse("node:///" + expected), NodePath.Parse("node:///" + start).SwitchContext(facetSwitch));
    }

    [Fact]
    public void ToCnodePath_GivesSubjectOfFnode()
    {
        Assert.Equal(NodePath.Parse("node:///folder/item"), NodePath.Parse("node:///folder/item:music:").ToCnodePath());
        Assert.Equal(NodePath.Parse("node:///folder/album:music:/track1::"), NodePath.Parse("node:///folder/album:music:/track1").ToCnodePath());
    }

    [Fact]
    public void Append_KeepsOrSwitchesContext()
    {
        var album = NodePath.Root.Append("folder").Append("album", "music");

        Assert.Equal("node:///folder/album:music:/track1", album.Append("track1").ToString());
        Assert.Equal("node:///folder/album:music:/track1::", album.Append("track1", "").ToString());
        Assert.Equal("node:///folder/album:music:/track1:lyrics:", album.Append("track1", "lyrics").ToString());
        Assert.Equal("node:///home/notes:", NodePath.Root.Append("home").Append("notes:").ToString());
        Assert.Equal("node:///home/a:b%3A", NodePath.Root.Append("home").Append("a:b:").ToString());
        Assert.Equal("node:///C%3A:fs:", NodePath.Root.Append("C:", "fs").ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    public void Append_RejectsInvalidNames(string name)
    {
        Assert.Throws<ArgumentException>(() => NodePath.Root.Append(name));
    }

    [Theory]
    [InlineData("Music")]
    [InlineData("a:b")]
    [InlineData("a b")]
    public void Append_RejectsInvalidFacetIds(string facetSwitch)
    {
        Assert.Throws<ArgumentException>(() => NodePath.Root.Append("a", facetSwitch));
    }

    [Theory]
    [InlineData("folder/album", "folder/album", "folder/album2", "folder/album2")]
    [InlineData("folder/album/01.mp3", "folder/album", "folder/album2", "folder/album2/01.mp3")]
    [InlineData("folder/album:music:", "folder/album", "folder/album2", "folder/album2:music:")]
    [InlineData("folder/album:music:/track1::", "folder/album", "folder/album2", "folder/album2:music:/track1::")]
    [InlineData("folder/album/01.mp3", "folder/album", "elsewhere/album", "elsewhere/album/01.mp3")]
    public void ReplacePrefix_MovesPathsBelowCnode(string path, string oldPrefix, string newPrefix, string expected)
    {
        Assert.Equal(NodePath.Parse("node:///" + expected), NodePath.Parse("node:///" + path).ReplacePrefix(NodePath.Parse("node:///" + oldPrefix), NodePath.Parse("node:///" + newPrefix)));
    }

    [Theory]
    [InlineData("folder/album2", "folder/album")]
    [InlineData("folder/albu", "folder/album")]
    [InlineData("other/album", "folder/album")]
    public void StartsWith_RejectsOtherPaths(string path, string prefix)
    {
        Assert.False(NodePath.Parse("node:///" + path).StartsWith(NodePath.Parse("node:///" + prefix)));
        Assert.Null(NodePath.Parse("node:///" + path).ReplacePrefix(NodePath.Parse("node:///" + prefix), NodePath.Root));
    }

    private static NodePathStep[] Steps(string text) => NodePath.Parse(text).Steps.ToArray();
}
