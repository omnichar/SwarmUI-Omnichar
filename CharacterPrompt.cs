using System.Text.RegularExpressions;

namespace Omnichar.Swarm;

/// <summary>omnichar-sdk's prompt.py and references.py restated; CharacterPromptCheck pins the output to the SDK's.</summary>
public static class CharacterPrompt
{
    /// <summary>charfile.ROLES, in the order references are numbered.</summary>
    public static readonly string[] Roles = ["face", "body", "cloth"];

    /// <summary>references.ROLE_RATIO: faces carry identity, so they get twice the slots when references are trimmed.</summary>
    static readonly Dictionary<string, int> RoleRatio = new() { ["face"] = 2, ["body"] = 1, ["cloth"] = 1 };

    /// <summary>prompt.prompt_prefix in its "ordinal" form, or "description-only" when no references are sent.</summary>
    public static string Prefix(string name, string description, IReadOnlyList<string> roles, int firstPosition)
    {
        string detail = string.Join(' ', Regex.Split(description ?? "", @"\s+").Where(w => w.Length > 0));
        if (roles.Count == 0)
        {
            return detail.Length > 0 ? $"{detail} " : "";
        }
        List<int> positions = [.. Enumerable.Range(firstPosition, roles.Count)];
        string which = positions.Count == 1
            ? $"Image {positions[0]} shows"
            : $"Images {string.Join(", ", positions.Take(positions.Count - 1))} and {positions[^1]} show";
        string line = $"{which} {name}, the same character in every image.";
        if (detail.Length == 0)
        {
            return $"{line} ";
        }
        if (!".!?".Contains(detail[^1]))
        {
            detail += ".";
        }
        return $"{line} {detail} ";
    }

    /// <summary>references.allocate_roles: how many of each role fit under a cap, reassigning slots nobody fills.</summary>
    public static Dictionary<string, int> AllocateRoles(Dictionary<string, int> counts, int cap)
    {
        Dictionary<string, int> wanted = Roles.ToDictionary(r => r, r => Math.Max(0, counts.GetValueOrDefault(r)));
        if (wanted.Values.Sum() <= cap)
        {
            return wanted;
        }
        int totalWeight = RoleRatio.Values.Sum();
        Dictionary<string, double> exact = Roles.ToDictionary(r => r, r => (double)cap * RoleRatio[r] / totalWeight);
        Dictionary<string, int> share = Roles.ToDictionary(r => r, r => Math.Min(wanted[r], (int)exact[r]));
        int spare = cap - share.Values.Sum();
        List<string> order = [.. Roles.OrderBy(r => -(exact[r] - (int)exact[r])).ThenBy(r => -RoleRatio[r]).ThenBy(r => r, StringComparer.Ordinal)];
        while (spare > 0)
        {
            bool moved = false;
            foreach (string role in order)
            {
                if (spare > 0 && share[role] < wanted[role])
                {
                    share[role]++;
                    spare--;
                    moved = true;
                }
            }
            if (!moved)
            {
                break;
            }
        }
        return share;
    }

    /// <summary>references.fit_roles: trims by role rather than by arrival, so a character keeps its wardrobe under a cap.</summary>
    public static List<T> FitRoles<T>(IReadOnlyList<T> refs, Func<T, string> roleOf, int limit)
    {
        if (limit >= refs.Count || limit <= 0)
        {
            return [.. refs.Take(Math.Max(0, limit))];
        }
        Dictionary<string, int> counts = Roles.ToDictionary(r => r, r => refs.Count(x => roleOf(x) == r));
        Dictionary<string, int> share = AllocateRoles(counts, limit);
        Dictionary<string, int> taken = Roles.ToDictionary(r => r, _ => 0);
        List<T> keep = [];
        foreach (T item in refs)
        {
            string role = roleOf(item);
            if (taken[role] < share.GetValueOrDefault(role))
            {
                taken[role]++;
                keep.Add(item);
            }
        }
        return keep;
    }
}
