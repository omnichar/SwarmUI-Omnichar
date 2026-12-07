using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SwarmUI.Utils;
using System.IO;
using System.IO.Compression;

namespace Omnichar.Swarm;

/// <summary>Reads just enough of a .char manifest to plan a workflow; the node pack does the real, checked open.</summary>
public static class CharManifest
{
    /// <summary>Same cap as omnichar-sdk's limits.MAX_MANIFEST_BYTES, so both refuse the same files.</summary>
    public const int MaxManifestBytes = 256 * 1024;

    /// <summary>Architectures the character carries a trained LoRA for, e.g. "flux2-klein".</summary>
    public static List<string> LoraArchs(string fileName)
    {
        JObject manifest = Read(fileName);
        if (manifest["payloads"] is not JObject payloads)
        {
            return [];
        }
        return [.. payloads.Properties().Select(p => p.Name).Where(n => n.EndsWith("-lora")).Select(n => n[..^"-lora".Length]).Order()];
    }

    public static JObject Read(string fileName)
    {
        string path = Resolve(fileName);
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(path);
            ZipArchiveEntry entry = zip.GetEntry("manifest.json") ?? throw new SwarmUserErrorException($"{fileName} has no manifest.json, so it is not a character file.");
            if (entry.Length > MaxManifestBytes)
            {
                throw new SwarmUserErrorException($"{fileName} has an oversized manifest. Get the character from a source you trust.");
            }
            using Stream stream = entry.Open();
            byte[] buffer = new byte[MaxManifestBytes + 1];
            int total = 0, read;
            while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0)
            {
                total += read;
            }
            // The declared length can lie; this is the check that holds.
            if (total > MaxManifestBytes)
            {
                throw new SwarmUserErrorException($"{fileName} has an oversized manifest. Get the character from a source you trust.");
            }
            return JObject.Parse(Encoding.UTF8.GetString(buffer, 0, total));
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            throw new SwarmUserErrorException($"{fileName} is not a readable character file.");
        }
    }

    /// <summary>A bare file name inside the characters folder; anything that escapes it is refused.</summary>
    public static string Resolve(string fileName)
    {
        string root = Path.GetFullPath(OmnicharExtension.CharactersFolder);
        string path = Path.GetFullPath(Path.Combine(root, fileName));
        if (fileName != Path.GetFileName(fileName) || !fileName.EndsWith(".char") || Path.GetDirectoryName(path) != root || !File.Exists(path))
        {
            throw new SwarmUserErrorException($"Unknown character '{fileName}'.");
        }
        return path;
    }
}
