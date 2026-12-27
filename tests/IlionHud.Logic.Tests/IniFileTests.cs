using IlionHud.Host;
using Xunit;

namespace IlionHud.Logic.Tests;

public class IniFileTests
{
    private const string Sample =
        "; header note\r\n" +
        "[Upscalers]\r\n" +
        "; pick one\r\n" +
        "Dx12Upscaler=auto\r\n" +
        "\r\n" +
        "[FrameGen]\r\n" +
        "Enabled=auto\r\n" +
        "FGOutput=fsrfg ; only when the dll is there\r\n";

    [Fact]
    public void Untouched_file_round_trips_byte_for_byte()
    {
        var ini = IniFile.Parse(Sample);
        Assert.Equal(Sample, ini.ToText());
        Assert.False(ini.Changed);
    }

    [Fact]
    public void Set_changes_only_the_value_and_keeps_every_other_line()
    {
        var ini = IniFile.Parse(Sample);
        Assert.True(ini.Set("Upscalers", "Dx12Upscaler", "ffx"));

        var text = ini.ToText();
        Assert.Contains("Dx12Upscaler=ffx\r\n", text);
        Assert.Contains("; header note\r\n", text);
        Assert.Contains("; pick one\r\n", text);
        Assert.Contains("FGOutput=fsrfg ; only when the dll is there\r\n", text);
        Assert.Equal(Sample.Length - "auto".Length + "ffx".Length, text.Length);
    }

    [Fact]
    public void Writing_the_same_value_reports_no_change()
    {
        var ini = IniFile.Parse(Sample);
        Assert.False(ini.Set("FrameGen", "Enabled", "auto"));
        Assert.False(ini.Changed);
    }

    [Fact]
    public void Auto_is_a_value_not_a_missing_key()
    {
        var ini = IniFile.Parse(Sample);
        Assert.Equal("auto", ini.Get("Upscalers", "Dx12Upscaler"));
        Assert.True(ini.Has("Upscalers", "Dx12Upscaler"));
    }

    [Fact]
    public void Keys_are_matched_within_their_section_only()
    {
        var ini = IniFile.Parse(Sample);
        Assert.Null(ini.Get("FrameGen", "Dx12Upscaler"));
        Assert.Equal("fsrfg", ini.Get("FrameGen", "FGOutput"));
    }

    [Fact]
    public void Inline_note_survives_a_value_change()
    {
        var ini = IniFile.Parse(Sample);
        Assert.True(ini.Set("FrameGen", "FGOutput", "dlssg"));
        Assert.Contains("FGOutput=dlssg ; only when the dll is there\r\n", ini.ToText());
    }

    [Fact]
    public void Missing_key_is_not_created_unless_asked()
    {
        var ini = IniFile.Parse(Sample);
        Assert.False(ini.Set("FrameGen", "HUDFix", "true"));
        Assert.True(ini.Set("FrameGen", "HUDFix", "true", createIfMissing: true));
        Assert.Contains("HUDFix=true\r\n", ini.ToText());
        Assert.Equal("true", ini.Get("FrameGen", "HUDFix"));
    }

    [Fact]
    public void Missing_section_is_appended_after_the_last_line()
    {
        var ini = IniFile.Parse(Sample);
        Assert.True(ini.Set("Sharpness", "Sharpness", "50", createIfMissing: true));
        var text = ini.ToText();
        Assert.Contains("[Sharpness]", text);
        Assert.Contains("Sharpness=50", text);
        Assert.True(text.IndexOf("[Sharpness]", StringComparison.Ordinal) > text.IndexOf("[FrameGen]", StringComparison.Ordinal));
    }

    [Fact]
    public void Bom_and_missing_final_newline_are_preserved()
    {
        var ini = IniFile.Parse("\uFEFF[Menu]\r\nShowFps=true");

        // The BOM is tracked separately so Save() can put it back without doubling it.
        Assert.True(ini.HadBom);
        Assert.Equal("[Menu]\r\nShowFps=true", ini.ToText());
    }

    [Fact]
    public void Sections_and_keys_are_listed()
    {
        var ini = IniFile.Parse(Sample);
        Assert.Contains("Upscalers", ini.Sections);
        Assert.Contains("FrameGen", ini.Sections);
        Assert.Equal(new[] { "Enabled", "FGOutput" }, ini.KeysIn("FrameGen"));
    }
}
