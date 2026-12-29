using System.Text.Json;
using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// MFG Unlocker's published known issues. These read the file that ships, found from the test's own
/// output folder, so a bad edit to it fails here rather than on his screen.
/// </summary>
public class MfgNotesTests
{
    private static GameNotes.Book Shipped()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "IlionHud.Host", "data", "game-notes.json")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, "src", "IlionHud.Host", "data", "game-notes.json");
        var book = JsonSerializer.Deserialize<GameNotes.Book>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Assert.NotNull(book);
        return book!;
    }

    [Fact]
    public void TheShippedFileCarriesTheAuthorsKnownIssuesWithASourceAndADate()
    {
        var book = Shipped();
        Assert.NotEmpty(book.MfgKnownIssues);

        foreach (var issue in book.MfgKnownIssues)
        {
            Assert.False(string.IsNullOrWhiteSpace(issue.Text));
            Assert.Contains("MFG-Unlocker", issue.Source);
            Assert.False(string.IsNullOrWhiteSpace(issue.Checked));
        }
    }

    [Fact]
    public void AGeneralIssueAppliesToEveryGame()
    {
        var notes = GameNotes.KnownIssuesFor("CONTROL", Shipped());
        Assert.Contains(notes, i => i.Text.Contains("DirectX 9 and 32-bit"));
    }

    [Fact]
    public void AGameIssueOnlyAppliesToThatGame()
    {
        var book = Shipped();

        var witcher = GameNotes.KnownIssuesFor("The Witcher 3: Wild Hunt", book);
        Assert.Contains(witcher, i => i.Text.Contains("hang the GPU at 3X and 4X"));

        var other = GameNotes.KnownIssuesFor("CONTROL", book);
        Assert.DoesNotContain(other, i => i.Text.Contains("hang the GPU at 3X and 4X"));
    }

    [Fact]
    public void AnUnknownGameStillGetsTheGeneralOnes()
    {
        var notes = GameNotes.KnownIssuesFor("A Game Nobody Listed", Shipped());
        Assert.NotEmpty(notes);
        Assert.All(notes, i => Assert.Empty(i.Games));
    }
}
