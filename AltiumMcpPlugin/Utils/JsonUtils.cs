using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;

namespace AltiumMcpPlugin.Utils
{
    public static class JsonUtils
    {
        public static string Serialize(object obj)
            => JsonConvert.SerializeObject(obj, Formatting.None);

        public static T GetString<T>(JObject p, string key, T defaultValue = default)
        {
            if (p == null) return defaultValue;
            var token = p[key];
            if (token == null || token.Type == JTokenType.Null) return defaultValue;
            try { return token.ToObject<T>(); } catch { return defaultValue; }
        }

        public static string Str(JObject p, string key, string def = null)
            => p?[key]?.Type == JTokenType.Null ? def : (p?[key]?.ToString() ?? def);

        public static int Int(JObject p, string key, int def = 0)
        {
            var t = p?[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            return t.Value<int>();
        }

        public static double Dbl(JObject p, string key, double def = 0.0)
        {
            var t = p?[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            return t.Value<double>();
        }

        public static bool Bool(JObject p, string key, bool def = false)
        {
            var t = p?[key];
            if (t == null || t.Type == JTokenType.Null) return def;
            if (t.Type == JTokenType.Boolean) return t.Value<bool>();
            var s = t.ToString().ToLower();
            return s == "true" || s == "1";
        }

        public static JArray Array(JObject p, string key)
            => p?[key] as JArray ?? new JArray();
    }
}
