using System.IO;
using System.Text.Json;
using Myria.Wpf.Services;
using Xunit;

namespace Myria.Wpf.Tests;

/// <summary>The credits page (0.3.0.0 scope item 5): the skill icons are CC-BY 3.0, so the client has to show
/// who made them. CREDITS.md is embedded for the page and shipped next to the exe.</summary>
public class CreditsDocumentTests
{
    private static string ShippedCredits()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "CREDITS.md");
        Assert.True(File.Exists(path), "CREDITS.md isn't copied next to the exe");
        return File.ReadAllText(path);
    }

    [Fact]
    public void TheCredits_NameTheSkillIconArtist_AndLinkTheCcByLicense()
    {
        var blocks = CreditsDocument.Parse(ShippedCredits());

        Assert.Equal(CreditsDocument.BlockKind.Title, blocks[0].Kind);
        var runs = blocks.SelectMany(b => b.Runs).ToList();
        Assert.Contains(runs, r => r.Bold && r.Text.Contains("J. W. Bjerk"));
        Assert.Contains(runs, r => r.Url == "https://creativecommons.org/licenses/by/3.0/");
        foreach (var heading in new[] { "Skill icons", "Item icons", "Monster portraits", "Fonts", "Libraries" })
            Assert.Contains(blocks, b => b.Kind == CreditsDocument.BlockKind.Heading && b.PlainText == heading);
        Assert.DoesNotContain(blocks, b => b.PlainText.Contains("**") || b.PlainText.Contains("]("));
    }

    [Fact]
    public void ThePage_ReadsTheEmbeddedCopy()
    {
        _ = System.Windows.Application.ResourceAssembly;   // registers the pack:// scheme
        Assert.Equal(ShippedCredits().Replace("\r\n", "\n"), CreditsDocument.LoadEmbedded().Replace("\r\n", "\n"));
    }

    [Fact]
    public void Inline_SplitsBoldLinksAndCode()
    {
        var runs = CreditsDocument.ParseInline("by **Ann**, [site](https://a.example/x) see `x.txt`.");
        Assert.Equal(new[] { "by ", "Ann", ", ", "site", " see ", "x.txt", "." }, runs.Select(r => r.Text));
        Assert.True(runs[1].Bold);
        Assert.Equal("https://a.example/x", runs[3].Url);
        Assert.True(runs[5].Code);
    }

    [Fact]
    public void BulletsAndParagraphs_AreSeparateBlocks()
    {
        var blocks = CreditsDocument.Parse("# T\n\nline one\nline two\n\n- a\n- b\n## H");
        Assert.Equal(new[] { CreditsDocument.BlockKind.Title, CreditsDocument.BlockKind.Paragraph, CreditsDocument.BlockKind.Bullet,
                             CreditsDocument.BlockKind.Bullet, CreditsDocument.BlockKind.Heading }, blocks.Select(b => b.Kind));
        Assert.Equal("line one line two", blocks[1].PlainText);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void TheCreditsButton_IsTranslated(string lang)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Data", "locales-wpf", lang + ".json");
        var keys = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
        Assert.False(string.IsNullOrWhiteSpace(keys["pg.start.btn.credits"]));
    }
}
