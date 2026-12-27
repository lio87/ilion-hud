using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// Matching a game to what the wiki lists, and turning the listed problems into one honest line.
/// The book is passed in here, so the tests do not depend on the shipped data file.
/// </summary>
public class GameNotesTests
{
    private static GameNotes.Book Book() => new()
    {
        Categories = new Dictionary<string, string>
        {
            ["crash"] = "the wiki reports a crash or hang with some settings",
            ["dx12"] = "must be launched in DX12",
            ["no-hook"] = "OptiScaler cannot hook this game",
        },
        Games = new List<GameNotes.Entry>
        {
            new() { Title = "The Last of Us Part I", Compatibility = "working", Issues = { "crash" }, Source = "u1", Checked = "2026-12-27" },
            new() { Title = "Cities: Skylines II", Compatibility = "working", Issues = { "crash", "dx12" }, Source = "u2" },
            new() { Title = "Atlas Fallen: Reign Of Sand", Compatibility = "not-working", Issues = { "no-hook" }, Source = "u3" },
        },
    };

    [Fact]
    public void A_name_matches_ignoring_case_and_punctuation()
    {
        var found = GameNotes.Find("the last of us part i", Book());
        Assert.NotNull(found);
        Assert.Equal("u1", found!.Source);
    }

    [Fact]
    public void A_subtitle_the_wiki_does_not_use_still_matches()
    {
        var found = GameNotes.Find("Cities: Skylines II - Deluxe Edition", Book());
        Assert.NotNull(found);
        Assert.Equal("Cities: Skylines II", found!.Title);
    }

    [Fact]
    public void A_game_the_wiki_does_not_list_matches_nothing()
    {
        Assert.Null(GameNotes.Find("Some Unknown Indie Game", Book()));
    }

    [Fact]
    public void The_line_says_what_is_listed_and_no_more()
    {
        var entry = GameNotes.Find("The Last of Us Part I", Book())!;
        var text = GameNotes.Describe(entry, Book());

        Assert.Contains("lists this game as working", text);
        Assert.Contains("reports a crash or hang", text);
        Assert.DoesNotContain("caused", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_game_listed_as_not_working_says_so()
    {
        var entry = GameNotes.Find("Atlas Fallen: Reign Of Sand", Book())!;
        Assert.Contains("not working", GameNotes.Describe(entry, Book()));
    }
}
