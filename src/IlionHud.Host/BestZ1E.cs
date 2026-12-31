namespace IlionHud.Host;

/// <summary>
/// The best-for-Z1E starting point: what the one button writes into a game's OptiScaler.ini, and
/// what every new profile starts from. These are the values in docs/GAME-DB.md, which is the
/// approved design, so this file and that document must change together.
///
/// Every value is a real key in OptiScaler's own ini, and every value is one the file itself
/// documents. Nothing here sets power: the 17 W profile is Armoury Crate's, and the HUD never
/// claims to change it.
/// </summary>
public static class BestZ1E
{
    public sealed record Entry(string Section, string Key, string Value, string Why);

    /// <summary>
    /// Order matters only for the report. Values are strings because OptiScaler writes
    /// "true"/"false"/numbers as text and treats "auto" as a real choice.
    /// </summary>
    public static readonly Entry[] Entries =
    {
        new("Upscalers", "Dx12Upscaler", "ffx",
            "FSR 4 through ILION: the only ML upscaler that runs on this chip"),

        new("FSR", "Fsr4ForceModel", "auto",
            "ILION detects the model itself: on RDNA 3 (gfx11) its own code sets INT8, so forcing FP8 is what would drop to FSR 3"),
        new("FSR", "Fsr4Model", "3",
            "3 is INT8 Lite, the cheapest FSR 4 model that runs here. Written only where the game's ini already documents the key: the base ILION pins is OptiScaler nightly-20261009, and whether it reads Fsr4Model is still open (see GAME-DB)"),
        new("FrameGen", "Enabled", "true",
            "Frame gen is the cheapest way to hold 60 on this chip"),
        new("FrameGen", "FGOutput", "xefg",
            "XeFG: best pacing on RDNA 3, and the base install brings libxess_fg.dll and libxell.dll"),

        new("XeFG", "InterpolationCount", "2",
            "2 = 3X in the ini, agreed with his x3 baseline. With dynamic MFG this is the ceiling, not a fixed multiplier"),
        new("XeFG", "DynamicMFG", "true",
            "Changes the multiplier on the fly instead of dropping quality"),
        new("XeFG", "FramerateTargetDMFG", "60",
            "The target he asked for; never above FramerateLimit"),
        new("XeFG", "DynamicAllow1X", "true",
            "Lets frame gen switch off when the game alone holds the target: this is the battery lever"),
        new("XeFG", "TargetAsCapDMFG", "true",
            "Dynamic MFG aims at the cap itself, so it never asks for frames the 60 cap would throw away"),
        new("XeFG", "RoundingDMFG", "0",
            "0 rounds the multiplier down, which is the battery-safe direction; 2 rounds up and spends power for frames above the cap"),
        new("XeFG", "ForceBorderless", "true",
            "XeFG does not run in exclusive fullscreen"),

        new("Framerate", "FramerateLimit", "60",
            "His cap, and the ceiling Dynamic MFG may not pass"),
        new("Framerate", "AllowedFrameAhead", "1",
            "One frame of CPU lookahead: more is smoother but adds latency, which is the wrong trade at 17 W"),

        new("XeFG", "HighResMV", "false",
            "Half-resolution motion vectors: one less thing to move per generated frame, and the default the ini documents"),

        new("Log", "LogLevel", "2",
            "OptiScaler's default is level 0, which logs once per generated frame and flushes each line to the drive the game lives on"),
        new("Log", "LogAsync", "true",
            "With logging on at all, the writes go to a thread instead of the frame path"),

        new("fakenvapi", "UseFakenvapi", "true",
            "ILION's own ilion_info.h: with XeFG the output is XeLL, and fakenvapi is what lets it stand in for Reflex"),
        new("fakenvapi", "LowLatencyInput", "auto",
            "auto keeps the game's own low latency input instead of overriding it"),
        new("fakenvapi", "LowLatencyOutput", "auto",
            "auto picks what the setup actually uses: XeLL with XeFG (Anti-Lag 2 is not the one in play there), Anti-Lag 2 when the game's own FSR-FG reports through it"),
    };

    /// <summary>
    /// Nothing here touches FSR/Fsr4Preset. It sets the internal render resolution (Balanced is about
    /// 636p at 1080p out) and the button's rule is no change to quality or resolution, so the game's
    /// own preset stands. tests/BestZ1ETests.cs fails if it ever comes back.
    /// </summary>
    /// <summary>
    /// The FSR 4 variant is a folder name ILION reads from its own FSR_Versions folder. The one
    /// button selects it only when that folder is actually there.
    /// </summary>
    public const string LossyVariant = "4.1.2l-lossy";

    /// <summary>The frame gen input depends on the game, so the one button decides it at apply time.</summary>
    public const string DllsgInput = "dlssg";
    public const string UpscalerInput = "upscaler";

    /// <summary>"Section/Key" to value, which is how profiles store settings.</summary>
    public static Dictionary<string, string> Map(string fgInput = DllsgInput, string? variant = null)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Entries) map[entry.Section + "/" + entry.Key] = entry.Value;
        map["FrameGen/FGInput"] = fgInput;
        if (!string.IsNullOrEmpty(variant)) map["FSR/Fsr4SrVariant"] = variant;
        return map;
    }

    /// <summary>Keys that only the MFG Unlocker plugin reads; without it they change nothing.</summary>
    public static readonly string[] UnlockerKeys = { "XeFG/XeFGFlipQueue", "XeFG/XeFGSceneChangeThreshold" };
}
