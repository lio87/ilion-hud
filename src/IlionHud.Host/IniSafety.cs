namespace IlionHud.Host;

/// <summary>
/// Guards for ini values that can take the chip down rather than just look wrong.
///
/// One case, from NoExcuse-FG's v1.8.0-preview.1 notes (a developer's report, not vendor-confirmed):
/// <c>FSR/Fsr4GpuSupport = 1</c> makes OptiScaler probe for the RDNA 4 native FP8 path, and on RDNA 3 and
/// RDNA 2 that ends in a GPU crash on Windows. This widget never writes 1, but a game folder can already
/// carry it from another tool, so every write path corrects it to 4 (INT8 Lite) and says so.
/// </summary>
internal static class IniSafety
{
    public const string Section = "FSR";
    public const string Key = "Fsr4GpuSupport";
    public const string SafeValue = "4";

    /// <summary>Corrects an unsafe value already in the file. Returns true only when it changed something.</summary>
    public static bool FixUnsafe(IniFile ini)
    {
        var current = ini.Get(Section, Key);
        if (string.IsNullOrWhiteSpace(current)) return false;
        if (current.Trim() != "1") return false;

        var changed = ini.Set(Section, Key, SafeValue);
        if (changed) Log.Warn($"{Section}/{Key} was 1 (RDNA 4 FP8 probe on an RDNA 3 chip): set to {SafeValue}.");
        return changed;
    }
}
