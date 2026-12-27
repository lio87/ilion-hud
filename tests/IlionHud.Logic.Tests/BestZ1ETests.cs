using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

/// <summary>
/// The one-button set is the whole point of the build, so its values are pinned here: if someone
/// edits the map, this fails before a build reaches the Ally. docs/GAME-DB.md is the same set.
/// </summary>
public class BestZ1ETests
{
    [Fact]
    public void Upscaler_is_fsr4_lite()
    {
        var map = BestZ1E.Map();
        Assert.Equal("ffx", map["Upscalers/Dx12Upscaler"]);
        Assert.Equal("auto", map["FSR/Fsr4ForceModel"]); // ILION sets INT8 on RDNA 3 itself
    }

    /// <summary>
    /// His rule: the one button must not change quality or resolution. The FSR 4 preset sets the
    /// internal render resolution, so the button must never write it: the game's own choice stands.
    /// </summary>
    [Fact]
    public void The_preset_is_never_written()
    {
        Assert.False(BestZ1E.Map().ContainsKey("FSR/Fsr4Preset"));
    }

    [Fact]
    public void Frame_gen_aims_at_sixty_with_a_3x_ceiling_and_may_switch_off()
    {
        var map = BestZ1E.Map();
        Assert.Equal("true", map["FrameGen/Enabled"]);
        Assert.Equal("xefg", map["FrameGen/FGOutput"]);
        Assert.Equal("2", map["XeFG/InterpolationCount"]); // 2 = 3X ceiling
        Assert.Equal("true", map["XeFG/DynamicMFG"]);
        Assert.Equal("60", map["XeFG/FramerateTargetDMFG"]);
        Assert.Equal("true", map["XeFG/DynamicAllow1X"]);
        Assert.Equal("60", map["Framerate/FramerateLimit"]);
    }

    [Fact]
    public void Latency_is_left_on_auto_so_the_game_keeps_its_own()
    {
        var map = BestZ1E.Map();
        Assert.Equal("auto", map["fakenvapi/LowLatencyInput"]);
        Assert.Equal("auto", map["fakenvapi/LowLatencyOutput"]);
        Assert.Equal("true", map["fakenvapi/UseFakenvapi"]);
    }

    [Fact]
    public void The_variant_is_selected_only_when_it_is_named()
    {
        Assert.False(BestZ1E.Map().ContainsKey("FSR/Fsr4SrVariant"));
        Assert.Equal("4.1.2l-lossy", BestZ1E.Map(variant: "4.1.2l-lossy")["FSR/Fsr4SrVariant"]);
    }

    [Fact]
    public void The_frame_gen_input_follows_the_game()
    {
        Assert.Equal("dlssg", BestZ1E.Map()["FrameGen/FGInput"]);
        Assert.Equal("upscaler", BestZ1E.Map("upscaler")["FrameGen/FGInput"]);
    }

    [Fact]
    public void Nothing_here_sets_power_or_resolution()
    {
        foreach (var key in BestZ1E.Map().Keys)
        {
            Assert.DoesNotContain("watt", key, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("power", key, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("resolution", key, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Every_entry_explains_itself()
    {
        Assert.All(BestZ1E.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Why));
            Assert.False(string.IsNullOrWhiteSpace(entry.Value));
        });
    }

    [Fact]
    public void The_map_has_one_value_per_entry_plus_the_frame_gen_input()
    {
        Assert.Equal(BestZ1E.Entries.Length + 1, BestZ1E.Map().Count);
    }
}

public class ProfileTests
{
    [Fact]
    public void The_default_profile_is_the_z1e_set()
    {
        var profile = ProfileFiles.Default();
        Assert.Equal("default", profile.Id);
        Assert.Equal("auto", profile.Settings["FSR/Fsr4ForceModel"]);
        Assert.Equal(BestZ1E.Map().Count, profile.Settings.Count);
    }

    [Fact]
    public void A_new_profile_name_never_repeats_an_existing_one()
    {
        var store = new ProfileStore { Game = "g" };
        store.Profiles.Add(ProfileFiles.Default());

        Assert.Equal("My config", ProfileFiles.NewName(store, "My config"));

        store.Profiles.Add(new Profile { Id = "p1", Name = "My config" });
        Assert.Equal("My config 2", ProfileFiles.NewName(store, "My config"));

        // A name he typed is his, as long as nothing has it: asking for "My config 2" when only
        // "My config" exists must not come back as "My config 3". This assertion used to say 3,
        // which no implementation here ever did; it had never been run.
        Assert.Equal("My config 2", ProfileFiles.NewName(store, "My config 2"));

        // The collision case is the one that matters: "My config" is taken, so the next free one is 2.
        store.Profiles.Add(new Profile { Id = "p2", Name = "My config 2" });
        Assert.Equal("My config 3", ProfileFiles.NewName(store, "My config"));
    }

    [Fact]
    public void An_empty_name_still_gets_a_usable_one()
    {
        var store = new ProfileStore { Game = "g" };
        Assert.False(string.IsNullOrWhiteSpace(ProfileFiles.NewName(store, "   ")));
    }
}

public class IniCreateTests
{
    [Fact]
    public void A_missing_key_is_created_inside_its_own_section()
    {
        var ini = IniFile.Parse("[Upscalers]\r\nDx12Upscaler=auto\r\n");

        Assert.True(ini.Set("XeFG", "InterpolationCount", "1", createIfMissing: true));
        Assert.Equal("1", ini.Get("XeFG", "InterpolationCount"));

        var text = ini.ToText();
        Assert.Contains("[XeFG]", text);
        Assert.Contains("[Upscalers]\r\nDx12Upscaler=auto\r\n", text);
    }

    [Fact]
    public void Writing_the_same_value_reports_no_change()
    {
        var ini = IniFile.Parse("[FSR]\r\nFsr4Model=3\r\n");
        Assert.False(ini.Set("FSR", "Fsr4Model", "3"));
        Assert.False(ini.Changed);
    }
}
