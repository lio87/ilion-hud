using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// The exe-name book is what lets the HUD name a game that is not in a launcher library.
/// These pin the cleaning rules, which is where a wrong guess would show up as a wrong game name.
/// </summary>
public class ExeNameTests
{
    [Fact]
    public void A_name_with_no_spaces_is_split()
    {
        Assert.Equal("Cyberpunk 2077", ExeNames.TitleFrom(@"C:\Games\Cyberpunk 2077\bin\x64\Cyberpunk2077.exe"));
    }

    [Fact]
    public void Unreal_build_suffixes_are_dropped()
    {
        Assert.Equal("Foo", ExeNames.TitleFrom(@"C:\Games\Foo\Binaries\Win64\Foo-Win64-Shipping.exe"));
    }

    [Fact]
    public void A_generic_exe_falls_back_to_its_folder()
    {
        Assert.Equal("Some Game", ExeNames.TitleFrom(@"C:\Games\Some Game\Game.exe"));
        Assert.Equal("Other Game", ExeNames.TitleFrom(@"D:\Other Game\launcher.exe"));
    }

    [Fact]
    public void Underscores_and_dots_are_spaces()
    {
        Assert.Equal("Hollow Knight Silksong", ExeNames.TitleFrom(@"C:\x\hollow_knight.silksong.exe"));
    }

    [Fact]
    public void A_bare_generic_name_gets_nothing_rather_than_a_wrong_name()
    {
        Assert.Equal("", ExeNames.TitleFrom(@"C:\game.exe"));
    }
}
