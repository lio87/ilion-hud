using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

public class ConflictTests
{
    [Fact]
    public void A_running_overlay_is_named_with_the_reason_it_matters()
    {
        var found = Conflicts.From(new[] { "ArmouryCrate.UserSessionHelper", "explorer" }, Array.Empty<string>(), ilionInstalled: true);

        var hit = Assert.Single(found);
        Assert.Contains("ArmouryCrate", hit.What);
        Assert.Contains("FPS limit", hit.Why);
    }

    [Fact]
    public void The_engine_own_dxgi_is_not_reported_as_a_foreign_proxy()
    {
        var files = new[] { "dxgi.dll", "Game.exe", "OptiScaler.ini" };

        Assert.Empty(Conflicts.From(Array.Empty<string>(), files, ilionInstalled: true));

        // Without ILION in the folder, a dxgi.dll is somebody else's and worth saying.
        var without = Conflicts.From(Array.Empty<string>(), files, ilionInstalled: false);
        Assert.Single(without);
        Assert.Equal("dxgi.dll", without[0].What);
    }

    [Fact]
    public void Another_proxy_dll_is_reported_next_to_ilions_own()
    {
        var found = Conflicts.From(Array.Empty<string>(), new[] { "dxgi.dll", "d3d12.dll" }, ilionInstalled: true);

        var hit = Assert.Single(found);
        Assert.Equal("d3d12.dll", hit.What);
    }

    [Fact]
    public void A_clean_machine_says_nothing()
    {
        Assert.Empty(Conflicts.From(new[] { "explorer", "steam" }, new[] { "Game.exe", "dxgi.dll" }, ilionInstalled: true));
    }
}
