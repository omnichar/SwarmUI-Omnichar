using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SwarmUI.Utils;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Omnichar.Swarm;

/// <summary>A .char file opened read-only, with omnichar-sdk's limits applied so both refuse the same hostile archives.</summary>
public class CharFile : IDisposable
{
    public const int MaxManifestBytes = 256 * 1024;

    public const int MaxMembers = 4096;

    public const long MaxMemberBytes = 2L * 1024 * 1024 * 1024;

    public const long MaxTotalBytes = 4L * 1024 * 1024 * 1024;

    public const int MaxCompressionRatio = 200;

    public const int MaxReferenceBytes = 64 * 1024 * 1024;

    public const int MaxDescriptionBytes = 64 * 1024;

    public record class Reference(string Role, byte[] Bytes);

    public record class LoraPayload(string Arch, string Member, string Sha256, double Strength, string Base);

    public readonly string FileName;

    public readonly JObject Manifest;

    readonly ZipArchive Zip;

    CharFile(string fileName, ZipArchive zip, JObject manifest)
    {
        FileName = fileName;
        Zip = zip;
        Manifest = manifest;
    }

    public void Dispose()
    {
        Zip.Dispose();
    }

    /// <summary>A bare file name inside the characters folder; anything that escapes it is refused.</summary>
    public static string Resolve(string fileName)
    {
        string root = Path.GetFullPath(OmnicharExtension.CharactersFolder);
        string path = Path.GetFullPath(Path.Combine(root, fileName ?? ""));
        if (fileName != Path.GetFileName(fileName) || !fileName.EndsWith(".char") || Path.GetDirectoryName(path) != root || !File.Exists(path))
        {
            throw new SwarmUserErrorException($"Unknown character '{fileName}'.");
        }
        return path;
    }

    public static CharFile Open(string fileName)
    {
        string path = Resolve(fileName);
        ZipArchive zip = null;
        try
        {
            zip = ZipFile.OpenRead(path);
            CheckArchive(zip, fileName);
            byte[] raw = ReadMember(zip, "manifest.json", MaxManifestBytes, fileName);
            CharFile file = new(fileName, zip, JObject.Parse(Encoding.UTF8.GetString(raw)));
            zip = null;
            return file;
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException)
        {
            throw new SwarmUserErrorException($"{fileName} is not a readable character file.");
        }
        finally
        {
            zip?.Dispose();
        }
    }

    /// <summary>The central-directory checks omnichar-sdk runs before reading any member.</summary>
    static void CheckArchive(ZipArchive zip, string label)
    {
        List<ZipArchiveEntry> files = [.. zip.Entries.Where(e => !e.FullName.EndsWith('/'))];
        if (files.Count > MaxMembers)
        {
            throw Hostile(label, "holds too many files");
        }
        long total = 0;
        foreach (ZipArchiveEntry entry in files)
        {
            // Unix mode sits in the top 16 bits; 0xA000 is a symbolic link.
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
            {
                throw Hostile(label, $"contains a symbolic link at '{entry.FullName}'");
            }
            if (entry.Length > MaxMemberBytes)
            {
                throw Hostile(label, $"contains an oversized file '{entry.FullName}'");
            }
            if (entry.CompressedLength > 0 && entry.Length / entry.CompressedLength > MaxCompressionRatio)
            {
                throw Hostile(label, $"contains '{entry.FullName}', which expands too far");
            }
            total += entry.Length;
            if (total > MaxTotalBytes)
            {
                throw Hostile(label, "expands to more than any character reaches");
            }
        }
    }

    static SwarmUserErrorException Hostile(string label, string what)
    {
        return new SwarmUserErrorException($"{label} {what}, so it is not safe to open. Get the character from a source you trust.");
    }

    /// <summary>Reads a member with a hard cap that holds even when the declared length lies.</summary>
    static byte[] ReadMember(ZipArchive zip, string member, int cap, string label)
    {
        ZipArchiveEntry entry = zip.GetEntry(member) ?? throw new SwarmUserErrorException($"{label} is missing '{member}', so it is not a usable character file.");
        if (entry.Length > cap)
        {
            throw Hostile(label, $"has an oversized '{member}'");
        }
        using Stream stream = entry.Open();
        byte[] buffer = new byte[cap + 1];
        int total = 0, read;
        while (total < buffer.Length && (read = stream.Read(buffer, total, buffer.Length - total)) > 0)
        {
            total += read;
        }
        if (total > cap)
        {
            throw Hostile(label, $"has an oversized '{member}'");
        }
        byte[] data = buffer[..total];
        if (data.Length >= 4 && data[0] == 'P' && data[1] == 'K' && data[2] == 3 && data[3] == 4)
        {
            throw Hostile(label, $"nests an archive at '{member}'");
        }
        return data;
    }

    static void CheckSha(byte[] data, JToken expected, string member, string label)
    {
        string want = expected?.ToString();
        // omnichar-sdk always writes a checksum, so a missing one is treated as damage rather than skipped.
        if (string.IsNullOrEmpty(want) || !Convert.ToHexString(SHA256.HashData(data)).Equals(want, StringComparison.OrdinalIgnoreCase))
        {
            throw new SwarmUserErrorException($"{label} is damaged: '{member}' does not match its checksum.");
        }
    }

    /// <summary>Licensed characters need an online check this extension does not run; a license block, or a reserved section it cannot read, refuses the file.</summary>
    public bool IsLicensed => Manifest["reserved"] is JToken reserved && reserved.Type != JTokenType.Null && (reserved is not JObject block || block.ContainsKey("license"));

    public string Name
    {
        get
        {
            string name = Manifest["name"]?.ToString()?.Trim();
            return string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(FileName) : name;
        }
    }

    public string Description
    {
        get
        {
            if (Manifest["text"] is not JObject text || text["path"]?.ToString() is not string member || member.Length == 0)
            {
                return "";
            }
            byte[] data = ReadMember(Zip, member, MaxDescriptionBytes, FileName);
            CheckSha(data, text["sha256"], member, FileName);
            return Encoding.UTF8.GetString(data).Trim();
        }
    }

    /// <summary>Every reference in manifest order, which is the order a prompt's numbers refer to.</summary>
    public List<Reference> References()
    {
        List<Reference> refs = [];
        foreach (JToken entry in Manifest["refs"] as JArray ?? [])
        {
            string member = entry["path"]?.ToString();
            if (string.IsNullOrEmpty(member))
            {
                continue;
            }
            byte[] data = ReadMember(Zip, member, MaxReferenceBytes, FileName);
            CheckSha(data, entry["sha256"], member, FileName);
            if (!LooksLikeImage(data))
            {
                throw new SwarmUserErrorException($"{FileName} has a reference that is not a PNG, JPEG or WebP image.");
            }
            string role = entry["role"]?.ToString();
            // An unknown role reads as face, as omnichar-sdk does, rather than failing the whole file.
            refs.Add(new(CharacterPrompt.Roles.Contains(role) ? role : "face", data));
        }
        return refs;
    }

    public static bool LooksLikeImage(byte[] b)
    {
        bool png = b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;
        bool jpeg = b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;
        bool webp = b.Length > 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50;
        return png || jpeg || webp;
    }

    /// <summary>Architectures the character carries a trained LoRA for, e.g. "flux2-klein".</summary>
    public List<string> LoraArchs()
    {
        if (Manifest["payloads"] is not JObject payloads)
        {
            return [];
        }
        return [.. payloads.Properties().Select(p => p.Name).Where(n => n.EndsWith("-lora")).Select(n => n[..^"-lora".Length]).Order()];
    }

    public LoraPayload Lora(string arch)
    {
        if (Manifest["payloads"]?[$"{arch}-lora"] is not JObject entry || entry["files"] is not JArray files || files.Count == 0)
        {
            return null;
        }
        string member = files[0]["path"]?.ToString();
        if (string.IsNullOrEmpty(member))
        {
            return null;
        }
        double strength = entry["strength"]?.Type is JTokenType.Float or JTokenType.Integer ? entry["strength"].Value<double>() : 1.0;
        return new(arch, member, files[0]["sha256"]?.ToString() ?? "", strength, entry["base"]?.ToString() ?? "");
    }

    public bool LoraIsCurrent(string arch) => CharFingerprint.LoraIsCurrent(Manifest, arch);

    /// <summary>Streams a LoRA payload to disk, checking its size and checksum before the file is moved into place.</summary>
    public void ExtractLora(LoraPayload lora, string target)
    {
        ZipArchiveEntry entry = Zip.GetEntry(lora.Member) ?? throw new SwarmUserErrorException($"{FileName} is missing its LoRA file.");
        string temp = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (Stream source = entry.Open())
            using (FileStream output = File.Create(temp))
            using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                byte[] buffer = new byte[4 * 1024 * 1024];
                long total = 0;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > MaxMemberBytes)
                    {
                        throw Hostile(FileName, "has an oversized LoRA");
                    }
                    hash.AppendData(buffer, 0, read);
                    output.Write(buffer, 0, read);
                }
                string actual = Convert.ToHexString(hash.GetHashAndReset());
                if (!string.IsNullOrEmpty(lora.Sha256) && !actual.Equals(lora.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new SwarmUserErrorException($"{FileName} is damaged: its LoRA does not match its checksum.");
                }
            }
            File.Move(temp, target, true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }
}
