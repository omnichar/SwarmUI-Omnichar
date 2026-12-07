// Pins CharacterPrompt and CharFingerprint to omnichar-sdk: prompt_golden.json is the SDK's own fixture; the others are generated from its functions.
using System.Text.Json;
using Omnichar.Swarm;

string dir = Path.Combine(AppContext.BaseDirectory, "fixtures");
int failures = 0, checks = 0;
void Expect(bool ok, string what)
{
    checks++;
    if (!ok)
    {
        failures++;
        Console.WriteLine($"FAIL {what}");
    }
}

foreach (JsonElement c in JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "prompt_golden.json"))).RootElement.EnumerateArray())
{
    string style = c.GetProperty("style").GetString();
    bool roleLines = c.GetProperty("role_lines").GetBoolean();
    // Swarm only ever writes the ordinal form without role lines, or the description alone.
    if (!(style == "ordinal" && !roleLines) && style != "description-only")
    {
        continue;
    }
    List<string> roles = [.. c.GetProperty("roles").EnumerateArray().Select(r => r.GetString())];
    string got = CharacterPrompt.Prefix("Ada", c.GetProperty("desc").GetString(), style == "description-only" ? [] : roles, c.GetProperty("first").GetInt32());
    Expect(got == c.GetProperty("out").GetString(), $"prompt {style} n={roles.Count} first={c.GetProperty("first").GetInt32()}: {got}");
}

JsonElement roleCases = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "roles_golden.json"))).RootElement;
foreach (JsonElement c in roleCases.GetProperty("allocate").EnumerateArray())
{
    Dictionary<string, int> counts = c.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());
    Dictionary<string, int> got = CharacterPrompt.AllocateRoles(counts, c.GetProperty("cap").GetInt32());
    bool same = c.GetProperty("out").EnumerateObject().All(p => got.GetValueOrDefault(p.Name) == p.Value.GetInt32());
    Expect(same, $"allocate {c}");
}
foreach (JsonElement c in roleCases.GetProperty("fit").EnumerateArray())
{
    List<string> roles = [.. c.GetProperty("roles").EnumerateArray().Select(r => r.GetString())];
    List<string> got = CharacterPrompt.FitRoles(roles, r => r, c.GetProperty("limit").GetInt32());
    List<string> want = [.. c.GetProperty("out").EnumerateArray().Select(r => r.GetString())];
    Expect(got.SequenceEqual(want), $"fit {c}");
}

foreach (Newtonsoft.Json.Linq.JToken c in Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(Path.Combine(dir, "fingerprint_golden.json"))))
{
    string got = CharFingerprint.RefsFingerprint((Newtonsoft.Json.Linq.JArray)c["refs"], (Newtonsoft.Json.Linq.JObject)c["policy"]);
    Expect(got == c["out"].ToString(), $"fingerprint {c["policy"].ToString(Newtonsoft.Json.Formatting.None)} refs={c["refs"].Count()}: {got}");
}
Console.WriteLine($"{checks - failures}/{checks} checks match omnichar-sdk");
return failures == 0 ? 0 : 1;
