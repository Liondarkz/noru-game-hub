using Noru.Updates;
using Shouldly;

namespace Noru.UnitTests;

public sealed class ReleaseFeedTests
{
    private static readonly UpdateSource Source = new("https://example.test/latest", "https://example.test/dl/");

    private static string Release(string tag = "v0.9.1", string extra = "", string prefix = "https://example.test/dl/") => $$"""
        {"tag_name":"{{tag}}","html_url":"https://example.test/r"{{extra}},"body":"n","assets":[
          {"name":"NORU-GAME-HUB-0.9.1-instalador.exe","browser_download_url":"{{prefix}}v0.9.1/i.exe"},
          {"name":"SHA256SUMS.txt","browser_download_url":"{{prefix}}v0.9.1/s.txt"}]}
        """;

    [Fact]
    public void Reads_version_and_installer()
    {
        var u = ReleaseFeed.Parse(Release(), Source).ShouldNotBeNull();
        u.VersionText.ShouldBe("0.9.1");
        u.InstallerUrl.ShouldBe("https://example.test/dl/v0.9.1/i.exe");
        u.ChecksumsUrl.ShouldNotBeNull();
    }

    [Fact]
    public void Files_from_another_address_are_never_offered()
    {
        var u = ReleaseFeed.Parse(Release(prefix: "https://evil.test/dl/"), Source).ShouldNotBeNull();
        u.InstallerUrl.ShouldBeNull();
        u.ChecksumsUrl.ShouldBeNull();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"message":"API rate limit exceeded"}""")]
    public void Unexpected_answers_mean_no_update(string json) => ReleaseFeed.Parse(json, Source).ShouldBeNull();

    [Theory]
    [InlineData("nightly", "")]
    [InlineData("v0.9", "")]
    [InlineData("v0.9.1", ",\"prerelease\":true")]
    [InlineData("v0.9.1", ",\"draft\":true")]
    public void Drafts_prereleases_and_other_tags_are_ignored(string tag, string extra) => ReleaseFeed.Parse(Release(tag, extra), Source).ShouldBeNull();

    [Fact]
    public void Versions_are_compared_as_numbers() => ReleaseFeed.ParseVersion("v0.10.0")!.ShouldBeGreaterThan(ReleaseFeed.ParseVersion("0.9.9")!);

    [Fact]
    public void Notes_show_only_the_portuguese_news()
    {
        var notes = ReleaseFeed.ReadableNotes("## Novidades\r\n- **Aviso** de versão, veja o [guia](https://x.test)\r\n\r\n\r\n- `F11`\r\n\r\n## Baixar\r\n- instalador\r\n---\r\n## What's new");
        notes.ShouldBe("Novidades\n•  Aviso de versão, veja o guia\n\n•  F11");
    }

    [Fact]
    public void Checksum_is_found_by_exact_name()
    {
        var a = new string('a', 64);
        var list = $"\uFEFF{a}  x.exe\r\n{new string('b', 64)}  x.exe.zip\r\nzz  y.exe\r\n";
        ReleaseFeed.ChecksumOf(list, "x.exe").ShouldBe(a);
        ReleaseFeed.ChecksumOf(list, "y.exe").ShouldBeNull();
        ReleaseFeed.ChecksumOf(list, "z.exe").ShouldBeNull();
    }
}
