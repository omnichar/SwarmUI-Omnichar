using Newtonsoft.Json.Linq;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Omnichar.Swarm;

/// <summary>omnichar-sdk's refs_fingerprint and payload_valid restated; CharacterPromptCheck pins the hashes to the SDK's.</summary>
public static class CharFingerprint
{
    /// <summary>encode.LORA_PAYLOAD_VERSION in Omnichar Core.</summary>
    public const string LoraPayloadVersion = "1";

    /// <summary>A LoRA trained before the references changed is the wrong face, so Core ignores it and so does this.</summary>
    public static bool LoraIsCurrent(JObject manifest, string arch)
    {
        if (manifest["payloads"]?[$"{arch}-lora"] is not JObject entry || entry["encoder"] is not JObject encoder || encoder["version"]?.ToString() != LoraPayloadVersion || entry["policy"] is not JObject policy)
        {
            return false;
        }
        return entry["source_sha256"]?.ToString() == RefsFingerprint(manifest["refs"] as JArray ?? [], policy);
    }

    public static string RefsFingerprint(JArray refs, JObject policy)
    {
        // An empty or missing origin is an original, as charfile.origin_of reads it.
        List<string> parts = [.. refs.OfType<JObject>().Where(r => (r["origin"]?.ToString() is not { Length: > 0 } origin) || origin == "original").Select(r => r["sha256"]?.ToString() ?? "")];
        StringBuilder json = new();
        PyJson(policy, json);
        parts.Add(json.ToString());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\x1f', parts)))).ToLowerInvariant();
    }

    /// <summary>Python's json.dumps(sort_keys=True, separators=(",", ":")) with its default ensure_ascii.</summary>
    static void PyJson(JToken token, StringBuilder o)
    {
        switch (token.Type)
        {
            case JTokenType.Object:
                o.Append('{');
                bool first = true;
                foreach (JProperty p in ((JObject)token).Properties().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    o.Append(first ? "" : ",");
                    first = false;
                    PyString(p.Name, o);
                    o.Append(':');
                    PyJson(p.Value, o);
                }
                o.Append('}');
                break;
            case JTokenType.Array:
                o.Append('[');
                bool firstItem = true;
                foreach (JToken item in (JArray)token)
                {
                    o.Append(firstItem ? "" : ",");
                    firstItem = false;
                    PyJson(item, o);
                }
                o.Append(']');
                break;
            case JTokenType.Integer:
                o.Append(((JValue)token).Value is System.Numerics.BigInteger big ? big.ToString(CultureInfo.InvariantCulture) : token.Value<long>().ToString(CultureInfo.InvariantCulture));
                break;
            case JTokenType.Float:
                o.Append(PyFloat(token.Value<double>()));
                break;
            case JTokenType.Boolean:
                o.Append(token.Value<bool>() ? "true" : "false");
                break;
            case JTokenType.Null:
                o.Append("null");
                break;
            default:
                PyString(token.ToString(), o);
                break;
        }
    }

    /// <summary>Python's float repr, which switches to exponent form outside [1e-4, 1e16).</summary>
    static string PyFloat(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsInfinity(d)) return d > 0 ? "Infinity" : "-Infinity";
        if (d == 0) return double.IsNegative(d) ? "-0.0" : "0.0";
        string r = d.ToString("R", CultureInfo.InvariantCulture);
        string digits = r.Split('E')[0].Replace("-", "").Replace(".", "").TrimStart('0').TrimEnd('0');
        if (digits.Length == 0) digits = "0";
        int exponent = (int)Math.Floor(Math.Log10(Math.Abs(d)));
        // Log10 can land one off at exact powers of ten; the mantissa digits settle it.
        if (Math.Abs(d) < Math.Pow(10, exponent)) exponent--;
        if (Math.Abs(d) >= Math.Pow(10, exponent + 1)) exponent++;
        string sign = d < 0 ? "-" : "";
        if (exponent < -4 || exponent >= 16)
        {
            string mantissa = digits.Length == 1 ? digits : $"{digits[0]}.{digits[1..]}";
            return $"{sign}{mantissa}e{(exponent < 0 ? "-" : "+")}{Math.Abs(exponent):00}";
        }
        if (exponent < 0)
        {
            return $"{sign}0.{new string('0', -exponent - 1)}{digits}";
        }
        string whole = digits.Length <= exponent + 1 ? digits + new string('0', exponent + 1 - digits.Length) : digits[..(exponent + 1)];
        string frac = digits.Length > exponent + 1 ? digits[(exponent + 1)..] : "0";
        return $"{sign}{whole}.{frac}";
    }

    static void PyString(string s, StringBuilder o)
    {
        o.Append('"');
        foreach (char c in s)
        {
            o.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\b' => "\\b",
                '\f' => "\\f",
                _ when c < 0x20 || c > 0x7E => $"\\u{(int)c:x4}",
                _ => c.ToString()
            });
        }
        o.Append('"');
    }
}
