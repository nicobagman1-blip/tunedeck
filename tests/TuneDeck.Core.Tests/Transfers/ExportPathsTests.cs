using TuneDeck.Core.Transfers;

namespace TuneDeck.Core.Tests.Transfers;

/// <summary>PC paths for exports are built from sanitised device names only and stay inside the chosen folder (T1).</summary>
public sealed class ExportPathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "tunedeck-export-root");

    [Fact]
    public void FolderFor_NoFolders_IsTheChosenFolder() =>
        Assert.Equal(Root, ExportPaths.FolderFor(Root + Path.DirectorySeparatorChar, []));

    [Fact]
    public void FolderFor_DeviceFolders_AreNestedInsideIt() =>
        Assert.Equal(Path.Combine(Root, "Record", "FM"), ExportPaths.FolderFor(Root, ["Record", "FM"]));

    [Fact]
    public void FolderFor_CharactersWindowsForbids_AreReplaced()
    {
        Assert.Equal(Path.Combine(Root, "a_b_c"), ExportPaths.FolderFor(Root, ["a:b?c"]));
        Assert.Equal(Path.Combine(Root, "C_"), ExportPaths.FolderFor(Root, ["C:"]));
    }

    [Fact]
    public void FolderFor_ReservedWindowsName_GetsAPrefix() =>
        Assert.Equal(Path.Combine(Root, "_CON"), ExportPaths.FolderFor(Root, ["CON"]));

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    [InlineData("\\\\server\\share")]
    [InlineData("")]
    [InlineData("bad\u0001name")]
    public void FolderFor_TraversalOrUnsafeNames_AreRejected(string name) =>
        Assert.Throws<ArgumentException>(() => ExportPaths.FolderFor(Root, ["Record", name]));

    [Fact]
    public void FolderFor_RelativeChosenFolder_IsRejected() =>
        Assert.Throws<ArgumentException>(() => ExportPaths.FolderFor("Exports", []));

    [Fact]
    public void Candidates_NumberTheStem_KeepingTheExtension()
    {
        string[] names = [.. ExportPaths.Candidates("FM001.mp3")];

        Assert.Equal("FM001.mp3", names[0]);
        Assert.Equal("FM001 (2).mp3", names[1]);
        Assert.Equal("FM001 (99).mp3", names[^1]);
        Assert.Equal(ExportPaths.MaxNumber, names.Length);
    }

    [Fact]
    public void Candidates_NameWithoutExtension_AreNumberedToo() =>
        Assert.Equal("VOICE (2)", ExportPaths.Candidates("VOICE").ElementAt(1));

    [Fact]
    public void Candidates_AreSanitised() =>
        Assert.Equal("a_b.mp3", ExportPaths.Candidates("a*b.mp3").First());

    [Theory]
    [InlineData("..")]
    [InlineData("..\\..\\evil.mp3")]
    [InlineData("x/evil.mp3")]
    public void Candidates_TraversalNames_AreRejected(string name) =>
        Assert.Throws<ArgumentException>(() => ExportPaths.Candidates(name).ToList());

    [Fact]
    public void Check_SafeNames_IsNull() => Assert.Null(ExportPaths.Check(Root, ["Record"], "FM001.mp3"));

    [Theory]
    [InlineData("..", "FM001.mp3")]
    [InlineData("Record", "..")]
    [InlineData("Record", "..\\x.mp3")]
    public void Check_UnsafeNames_GiveTheReason(string folder, string name) =>
        Assert.Equal(ExportPaths.UnsafeName, ExportPaths.Check(Root, [folder], name));
}
