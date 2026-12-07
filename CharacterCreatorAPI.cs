using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SwarmUI.Accounts;
using SwarmUI.Core;
using SwarmUI.Utils;
using SwarmUI.WebAPI;
using System.Diagnostics;
using System.IO;

namespace Omnichar.Swarm;

/// <summary>The Omnichar Characters tab: builds a .char from uploaded references with omnichar-sdk, the format's own writer, in Swarm's Python.</summary>
public static class CharacterCreatorAPI
{
    public const int MaxPerRole = 3;

    public const int MaxImageBytes = 12 * 1024 * 1024;

    public const int MaxTotalBytes = 64 * 1024 * 1024;

    public const int MaxDescriptionChars = 4000;

    public static readonly int[] Resolutions = [0, 512, 768, 1024];

    static readonly SemaphoreSlim BuildLock = new(1, 1);

    public static void Register()
    {
        API.RegisterAPICall(OmnicharListCharacters, false, OmnicharExtension.PermCreate);
        API.RegisterAPICall(OmnicharCreateCharacter, true, OmnicharExtension.PermCreate);
        API.RegisterAPICall(OmnicharBuilderStatus, false, OmnicharExtension.PermCreate);
        // Installing a package is Swarm's own install permission, not the character one.
        API.RegisterAPICall(OmnicharInstallBuilder, true, Permissions.InstallFeatures);
    }

    public static async Task<JObject> OmnicharBuilderStatus(Session session)
    {
        JObject result = await RunScript(["--check"], TimeSpan.FromSeconds(60));
        return new JObject() { ["installed"] = result["ok"]?.Value<bool>() == true, ["version"] = result["version"], ["error"] = result["error"] };
    }

    public static async Task<JObject> OmnicharInstallBuilder(Session session)
    {
        Logs.Info($"[Omnichar] User {session.User.UserID} is installing omnichar-sdk for the character builder.");
        await BuildLock.WaitAsync();
        try
        {
            JObject result = await RunScript(["--install"], TimeSpan.FromMinutes(10));
            return result["ok"]?.Value<bool>() == true ? new JObject() { ["success"] = true } : new JObject() { ["error"] = result["error"]?.ToString() ?? "Installing omnichar-sdk failed." };
        }
        finally
        {
            BuildLock.Release();
        }
    }

    public static async Task<JObject> OmnicharListCharacters(Session session)
    {
        return new JObject() { ["characters"] = new JArray(CharacterParams.ListCharacters()) };
    }

    public static async Task<JObject> OmnicharCreateCharacter(Session session, string name, string images, string description = "", int resolution = 512, bool overwrite = false)
    {
        string stem = Utilities.StrictFilenameClean(name ?? "").Replace('/', '_').Trim();
        if (stem.Length == 0 || name.Trim().Length > 80)
        {
            return new JObject() { ["error"] = "Give the character a name, up to 80 characters." };
        }
        if ((description ?? "").Length > MaxDescriptionChars)
        {
            return new JObject() { ["error"] = $"Keep the description under {MaxDescriptionChars} characters." };
        }
        if (!Resolutions.Contains(resolution))
        {
            return new JObject() { ["error"] = "Unknown reference resolution." };
        }
        if ((images ?? "").Length > MaxTotalBytes / 3 * 4 + 64 * 1024)
        {
            return new JObject() { ["error"] = "The references add up to more than 64 MB." };
        }
        List<(string Role, byte[] Bytes)> refs;
        try
        {
            refs = DecodeImages(images);
        }
        catch (SwarmUserErrorException ex)
        {
            return new JObject() { ["error"] = ex.Message };
        }
        string fileName = $"{stem}.char";
        string target = Path.Combine(OmnicharExtension.CharactersFolder, fileName);
        await BuildLock.WaitAsync();
        string work = Path.Combine(Path.GetTempPath(), $"omnichar-{Guid.NewGuid():N}");
        try
        {
            if (File.Exists(target) && !overwrite)
            {
                return new JObject() { ["error"] = $"{fileName} already exists. Tick Overwrite, or pick another name." };
            }
            Directory.CreateDirectory(work);
            JArray entries = [];
            for (int i = 0; i < refs.Count; i++)
            {
                // Swarm names every file it writes; nothing from the upload reaches a path.
                string path = Path.Combine(work, $"ref{i}.img");
                await File.WriteAllBytesAsync(path, refs[i].Bytes);
                entries.Add(new JObject() { ["path"] = path, ["role"] = refs[i].Role });
            }
            string output = Path.Combine(work, "out.char");
            JObject spec = new() { ["name"] = name.Trim(), ["description"] = description ?? "", ["resolution"] = resolution, ["images"] = entries, ["output"] = output };
            string specPath = Path.Combine(work, "spec.json");
            await File.WriteAllTextAsync(specPath, spec.ToString());
            JObject result = await RunScript([specPath], TimeSpan.FromMinutes(3));
            if (result["ok"]?.Value<bool>() != true)
            {
                return new JObject() { ["error"] = result["error"]?.ToString() ?? "The character could not be built." };
            }
            File.Move(output, target, overwrite);
            Logs.Info($"[Omnichar] User {session.User.UserID} created character {fileName} from {refs.Count} references.");
            return new JObject() { ["file"] = fileName, ["references"] = refs.Count };
        }
        finally
        {
            BuildLock.Release();
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Parses [{role, data}] and checks each image's role, size and signature before anything is written.</summary>
    static List<(string, byte[])> DecodeImages(string images)
    {
        JArray parsed;
        try
        {
            parsed = JArray.Parse(images ?? "[]");
        }
        catch (JsonException)
        {
            throw new SwarmUserErrorException("References must be a JSON array.");
        }
        List<(string, byte[])> refs = [];
        long total = 0;
        foreach (JToken item in parsed)
        {
            string role = item["role"]?.ToString();
            if (!CharacterPrompt.Roles.Contains(role))
            {
                throw new SwarmUserErrorException("Each reference must be a face, body or outfit image.");
            }
            if (refs.Count(r => r.Item1 == role) >= MaxPerRole)
            {
                throw new SwarmUserErrorException($"Up to {MaxPerRole} references per role.");
            }
            string data = item["data"]?.ToString() ?? "";
            int comma = data.IndexOf(',');
            string base64 = comma >= 0 ? data[(comma + 1)..] : data;
            if (base64.Length > MaxImageBytes / 3 * 4 + 4)
            {
                throw new SwarmUserErrorException("Each reference must be 12 MB or smaller.");
            }
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(base64);
            }
            catch (FormatException)
            {
                throw new SwarmUserErrorException("A reference is not valid image data.");
            }
            if (!CharFile.LooksLikeImage(bytes))
            {
                throw new SwarmUserErrorException("References must be PNG, JPEG or WebP images.");
            }
            total += bytes.Length;
            if (total > MaxTotalBytes)
            {
                throw new SwarmUserErrorException("The references add up to more than 64 MB.");
            }
            refs.Add((role, bytes));
        }
        if (refs.Count == 0)
        {
            throw new SwarmUserErrorException("Add at least one reference image. A face reference gives the best identity.");
        }
        return refs;
    }

    /// <summary>Runs the builder script with the Python Swarm picks for generic scripts, so check, install and build all see the same packages.</summary>
    static async Task<JObject> RunScript(string[] args, TimeSpan limit)
    {
        string script = Path.GetFullPath(Path.Combine(OmnicharExtension.Folder, "Scripts", "create_character.py"));
        Process process = PythonLaunchHelper.LaunchGeneric(script, false, args);
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(Program.GlobalProgramCancel);
        timeout.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch (InvalidOperationException) { }
            return new JObject() { ["ok"] = false, ["error"] = "The character builder took too long." };
        }
        string line = (await stdout).Split('\n', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        try
        {
            return JObject.Parse(line);
        }
        catch (JsonException)
        {
            Logs.Error($"[Omnichar] Character builder failed: {(await stderr).Trim()}");
            return new JObject() { ["ok"] = false, ["error"] = "The character builder crashed; the server log has the details." };
        }
    }
}
