using System.Text;

namespace IlionHud.Host;

/// <summary>
/// Editor for OptiScaler.ini that keeps every byte it did not touch: comments, ordering,
/// blank lines, section headers and inline notes all survive a write.
/// Values in this file are frequently "auto" (let OptiScaler decide), so the caller must
/// treat "auto" as a real value and not as "unset".
/// </summary>
public sealed class IniFile
{
    private enum Kind { Blank, Comment, Section, Entry }

    private sealed class Line
    {
        public Kind Kind;
        public string Raw = "";
        public string Section = "";
        public string Key = "";
        public string Prefix = "";   // up to and including '='
        public string Value = "";
        public string Suffix = "";   // trailing spaces and any inline "; note"
        public bool Dirty;
    }

    private readonly List<Line> _lines = new();

    public bool HadBom { get; private set; }
    public bool EndsWithNewline { get; private set; } = true;

    public static IniFile Parse(string text)
    {
        var ini = new IniFile();
        if (text.Length > 0 && text[0] == '\uFEFF')
        {
            ini.HadBom = true;
            text = text.Substring(1);
        }

        ini.EndsWithNewline = text.EndsWith("\n", StringComparison.Ordinal);
        var parts = text.Replace("\r\n", "\n").Split('\n');
        var count = ini.EndsWithNewline ? parts.Length - 1 : parts.Length;
        var section = "";

        for (var i = 0; i < count; i++)
        {
            var raw = parts[i];
            var line = new Line { Raw = raw };
            var trimmed = raw.Trim();

            if (trimmed.Length == 0)
            {
                line.Kind = Kind.Blank;
            }
            else if (trimmed[0] == ';' || trimmed[0] == '#')
            {
                line.Kind = Kind.Comment;
                line.Section = section;
            }
            else if (trimmed[0] == '[' && trimmed.IndexOf(']') > 1)
            {
                section = trimmed.Substring(1, trimmed.IndexOf(']') - 1).Trim();
                line.Kind = Kind.Section;
                line.Section = section;
            }
            else
            {
                var eq = raw.IndexOf('=');
                if (eq <= 0)
                {
                    line.Kind = Kind.Comment;
                    line.Section = section;
                }
                else
                {
                    line.Kind = Kind.Entry;
                    line.Section = section;
                    line.Key = raw.Substring(0, eq).Trim();
                    line.Prefix = raw.Substring(0, eq + 1);
                    var rest = raw.Substring(eq + 1);
                    var note = InlineNote(rest);
                    if (note > 0)
                    {
                        line.Value = rest.Substring(0, note).TrimEnd();
                        line.Suffix = rest.Substring(note);
                    }
                    else
                    {
                        line.Value = rest.Trim();
                    }
                }
            }

            ini._lines.Add(line);
        }

        return ini;
    }

    public static IniFile? Load(string path)
    {
        if (!File.Exists(path)) return null;
        return Parse(File.ReadAllText(path, Encoding.UTF8));
    }

    /// <summary>Index of the ';' that starts an inline note, or -1. A ';' only starts a note when
    /// it follows whitespace, so values that contain ';' stay intact.</summary>
    private static int InlineNote(string rest)
    {
        for (var i = 1; i < rest.Length; i++)
            if (rest[i] == ';' && (rest[i - 1] == ' ' || rest[i - 1] == '\t'))
                return i - 1;
        return -1;
    }

    public IReadOnlyList<string> Sections =>
        _lines.Where(l => l.Kind == Kind.Section).Select(l => l.Section).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public IReadOnlyList<string> KeysIn(string section) =>
        _lines.Where(l => l.Kind == Kind.Entry && Same(l.Section, section)).Select(l => l.Key).ToList();

    public bool Has(string section, string key) => Find(section, key) is not null;

    public string? Get(string section, string key) => Find(section, key)?.Value;

    /// <summary>Writes a value. Returns true only when the file actually changed.</summary>
    public bool Set(string section, string key, string value, bool createIfMissing = false)
    {
        var line = Find(section, key);
        if (line is not null)
        {
            if (Same(line.Value, value)) return false;
            line.Value = value;
            line.Dirty = true;
            return true;
        }

        if (!createIfMissing) return false;

        var entry = new Line
        {
            Kind = Kind.Entry,
            Section = section,
            Key = key,
            Prefix = key + "=",
            Value = value,
            Dirty = true,
        };

        var last = _lines.FindLastIndex(l => Same(l.Section, section) && l.Kind != Kind.Blank);
        if (last >= 0)
        {
            _lines.Insert(last + 1, entry);
            return true;
        }

        // Section not present at all: append header, entry.
        if (_lines.Count > 0 && _lines[^1].Kind != Kind.Blank) _lines.Add(new Line { Kind = Kind.Blank });
        _lines.Add(new Line { Kind = Kind.Section, Section = section, Raw = "[" + section + "]" });
        _lines.Add(entry);
        return true;
    }

    public bool Changed => _lines.Any(l => l.Dirty);

    public string ToText()
    {
        var sb = new StringBuilder();
        foreach (var line in _lines)
        {
            sb.Append(line.Dirty ? line.Prefix + line.Value + line.Suffix : line.Raw);
            sb.Append("\r\n");
        }

        if (!EndsWithNewline && sb.Length >= 2) sb.Length -= 2;
        return sb.ToString();
    }

    public void Save(string path)
    {
        var text = ToText();
        var bom = HadBom;
        File.WriteAllText(path, text, new UTF8Encoding(bom));
    }

    private Line? Find(string section, string key) =>
        _lines.FirstOrDefault(l => l.Kind == Kind.Entry && Same(l.Section, section) && Same(l.Key, key));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
