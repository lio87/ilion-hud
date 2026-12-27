namespace IlionHud.Host;

/// <summary>
/// Setup.Core reports its checks in Spanish, because that is ILION's own text and not ours to
/// change. The HUD is in English, so the areas and the messages it actually emits are mapped
/// here. Anything unrecognised is passed through untouched: a wrong guess would be worse than
/// a Spanish sentence next to an English one.
/// </summary>
public static class VerifyText
{
    private static readonly Dictionary<string, string> Areas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Motor"] = "Engine",
        ["Base"] = "Base",
        ["Mods"] = "Mods",
        ["Notas"] = "Notes",
        ["Conflictos"] = "Conflicts",
        ["Configuración"] = "Settings",
        ["Configuracion"] = "Settings",
    };

    private static readonly Dictionary<string, string> Exact = new(StringComparer.Ordinal)
    {
        ["Idéntico a la base congelada."] = "Matches the frozen base.",
        ["Falta."] = "Missing.",
        ["Distinto de la base congelada (¿actualizado a mano?)."] = "Different from the frozen base (edited by hand?).",
        ["No está instalado en este juego."] = "Not installed in this game.",
        ["No es la edición ILION."] = "Not the ILION edition.",
        ["Completo."] = "Complete.",
        ["Varios archivos de carga"] = "Several loader files",
        ["Hay más de una DLL de OptiScaler: puede cargarse dos veces o ninguna."] =
            "More than one OptiScaler DLL: it may load twice, or not at all.",
        ["No hay configuración: ILION usará sus valores por defecto."] =
            "No settings file: ILION will use its defaults.",
    };

    /// <summary>Fragments that carry the version or the conflicting name, so they vary per game.</summary>
    private static readonly (string From, string To)[] Fragments =
    {
        (", la aprobada para esta base.", ", the approved engine for this base."),
        (": no es la aprobada (", ": not the approved one ("),
        ("sin versión", "no version"),
        ("No funciona junto a ", "Does not work together with "),
        ("Varias opciones de ", "Several options for "),
        ("Versión aprobada distinta: ", "Different approved version: "),
        ("Conviven sin problema: ILION usa la que elijas en su menú.", "They coexist: ILION uses the one you pick in its menu."),
        ("Necesita ILION Setup ", "Needs ILION Setup "),
        (" o posterior.", " or later."),
    };

    public static string Area(string area)
    {
        if (string.IsNullOrWhiteSpace(area)) return area ?? "";
        return Areas.TryGetValue(area, out var mapped) ? mapped : area;
    }

    public static string Message(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return message ?? "";
        if (Exact.TryGetValue(message, out var exact)) return exact;

        var text = message;
        foreach (var (from, to) in Fragments)
            text = text.Replace(from, to, StringComparison.Ordinal);

        return text;
    }
}
