using System.Globalization;
using Windows.Data.Json;

namespace IlionHud.Widget.Services
{
    /// <summary>
    /// Reads the host's JSON without trusting its types.
    ///
    /// Windows.Data.Json does not fall back when a value is present but is not the type asked for: a
    /// null where a string is expected throws, and that took the whole screen down over one field.
    /// The host sends "version": null for a game without ILION installed, the widget read it as a
    /// string, and every tab came up empty. These read what is there and use the default otherwise.
    /// </summary>
    internal static class JsonRead
    {
        public static string Str(this JsonObject obj, string name, string fallback = "")
        {
            var value = Find(obj, name);
            if (value == null || value.ValueType != JsonValueType.String) return fallback;
            try { return value.GetString(); }
            catch { return fallback; }
        }

        public static bool Bool(this JsonObject obj, string name, bool fallback = false)
        {
            var value = Find(obj, name);
            if (value == null) return fallback;
            try
            {
                switch (value.ValueType)
                {
                    case JsonValueType.Boolean: return value.GetBoolean();
                    case JsonValueType.Number: return value.GetNumber() != 0;
                    case JsonValueType.String:
                        bool parsed;
                        return bool.TryParse(value.GetString(), out parsed) ? parsed : fallback;
                    default: return fallback;
                }
            }
            catch { return fallback; }
        }

        public static double Num(this JsonObject obj, string name, double fallback = 0)
        {
            var value = Find(obj, name);
            if (value == null) return fallback;
            try
            {
                switch (value.ValueType)
                {
                    case JsonValueType.Number: return value.GetNumber();
                    case JsonValueType.String:
                        double parsed;
                        return double.TryParse(value.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out parsed) ? parsed : fallback;
                    case JsonValueType.Boolean: return value.GetBoolean() ? 1 : 0;
                    default: return fallback;
                }
            }
            catch { return fallback; }
        }

        public static JsonObject Obj(this JsonObject obj, string name, JsonObject fallback = null)
        {
            var value = Find(obj, name);
            if (value == null || value.ValueType != JsonValueType.Object) return fallback;
            try { return value.GetObject(); }
            catch { return fallback; }
        }

        public static JsonArray Arr(this JsonObject obj, string name, JsonArray fallback = null)
        {
            var value = Find(obj, name);
            if (value == null || value.ValueType != JsonValueType.Array) return fallback;
            try { return value.GetArray(); }
            catch { return fallback; }
        }

        private static IJsonValue Find(JsonObject obj, string name)
        {
            if (obj == null || string.IsNullOrEmpty(name)) return null;
            try
            {
                IJsonValue value;
                return obj.TryGetValue(name, out value) ? value : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
