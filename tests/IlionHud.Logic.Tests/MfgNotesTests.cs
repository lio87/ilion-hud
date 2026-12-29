using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests
{
    /// <summary>
    /// MFG Unlocker's published known issues, kept apart from the wiki data and attributed to the
    /// release page they came from.
    /// </summary>
    public class MfgNotesTests
    {
        [Fact]
        public void TheFileCarriesTheAuthorsKnownIssuesWithASourceAndADate()
        {
            var book = GameNotes.Load();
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
            var book = GameNotes.Load();
            var forOne = GameNotes.KnownIssuesFor("CONTROL", book);
            Assert.Contains(forOne, i => i.Text.Contains("DirectX 9 and 32-bit"));
        }

        [Fact]
        public void AGameIssueOnlyAppliesToThatGame()
        {
            var book = GameNotes.Load();

            var witcher = GameNotes.KnownIssuesFor("The Witcher 3: Wild Hunt", book);
            Assert.Contains(witcher, i => i.Text.Contains("hang the GPU at 3X and 4X"));

            var other = GameNotes.KnownIssuesFor("CONTROL", book);
            Assert.DoesNotContain(other, i => i.Text.Contains("hang the GPU at 3X and 4X"));
        }

        [Fact]
        public void AnUnknownGameStillGetsTheGeneralOnes()
        {
            var book = GameNotes.Load();
            var notes = GameNotes.KnownIssuesFor("A Game Nobody Listed", book);
            Assert.NotEmpty(notes);
            Assert.All(notes, i => Assert.Empty(i.Games));
        }
    }
}
