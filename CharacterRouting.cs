using SwarmUI.Core;
using SwarmUI.Media;
using SwarmUI.Text2Image;
using SwarmUI.Utils;
using System.IO;
using System.Text.RegularExpressions;

namespace Omnichar.Swarm;

/// <summary>Applies a character through Swarm's own features: prompt text, PromptImages and the LoRA list. No custom ComfyUI nodes.</summary>
public static class CharacterRouting
{
    /// <summary>How a model family takes references, and which character LoRAs fit it; LoraBase must appear in the LoRA's recorded base when one is recorded.</summary>
    public record class Family(string Label, int MaxImages, string[] LoraArchs, bool EditsInitImage, string LoraBase = null);

    /// <summary>Under Models/Lora, where a character's LoRA is unpacked so Swarm's LoRA loader can use it.</summary>
    public const string LoraSubfolder = "Omnichar/characters";

    const string AppliedKey = "omnichar_character";

    /// <summary>"flux2-klein" is what Omnichar writes; "flux2" is the trainer's own arch name, which a hand-filed LoRA can carry.</summary>
    static readonly string[] FluxTwoLoras = ["flux2-klein", "flux2"];

    static readonly object ExtractLock = new();

    /// <summary>A special parameter handler rather than PreGenerateEvent, so the Comfy Workflow tab's generated workflow shows the character too.</summary>
    public static void Register()
    {
        T2IParamInput.SpecialParameterHandlers.Add(Apply);
    }

    /// <summary>Families where Swarm's workflow turns PromptImages into references; anywhere else they would mean ReVision or unCLIP.</summary>
    public static Family FamilyOf(T2IModel model)
    {
        string clazz = model?.ModelClass?.ID ?? "";
        string compat = model?.ModelClass?.CompatClass?.ID ?? "";
        return compat switch
        {
            // Omnichar files every FLUX.2 LoRA under one key and records the base it trained on, and a 4B LoRA on 9B degrades silently.
            "flux-2-klein-4b" => new("FLUX.2 klein 4B", 4, FluxTwoLoras, false, "4b"),
            "flux-2-klein-9b" => new("FLUX.2 klein 9B", 4, FluxTwoLoras, false, "9b"),
            "flux-2" => new("FLUX.2 dev", 4, FluxTwoLoras, false, "dev"),
            // Qwen Image Edit Plus encodes up to three images with the prompt; plain Edit only reads the first.
            _ when clazz.StartsWith("qwen-image-edit-plus") => new("Qwen Image Edit Plus", 3, [], true),
            _ when clazz.StartsWith("qwen-image-edit") => new("Qwen Image Edit", 1, [], true),
            _ when clazz.EndsWith("/kontext") => new("Flux.1 Kontext", 2, [], true),
            "flux-1" => new("Flux.1", 0, ["flux1"], false),
            "krea-2" => new("Krea 2", 0, ["krea2"], false),
            "z-image" => new("Z-Image", 0, ["z-image"], false),
            "moss-image" => new("MOSS Image", 0, ["moss-image"], false),
            "qwen-image-2.1" => new("Qwen Image 2.1", 0, ["qwen-image-2.1"], false),
            "minimax-h3" or "minimax-h3-image" => new("MiniMax H3", 0, ["minimax-h3"], false),
            _ => new(compat, 0, [], false)
        };
    }

    public static void Apply(T2IParamInput input)
    {
        if (!input.TryGet(CharacterParams.Character, out string fileName) || string.IsNullOrWhiteSpace(fileName) || input.ExtraMeta.ContainsKey(AppliedKey))
        {
            return;
        }
        using CharFile character = CharFile.Open(fileName);
        if (character.IsLicensed)
        {
            // Native routing would skip the license check, so these files are refused rather than generated unchecked.
            throw new SwarmUserErrorException($"{fileName} is a licensed character. This extension does not support licensed characters yet; use it in Omnichar Studio or with the ComfyUI-Omnichar nodes.");
        }
        Family family = FamilyOf(input.Get(T2IParamTypes.Model));
        List<Image> images = [.. input.Get(T2IParamTypes.PromptImages, [])];
        // A masked edit uses Swarm's cropped mask region as its reference, which PromptImages would replace, so the character goes in as text only.
        bool maskedEdit = family.EditsInitImage && images.Count == 0 && input.TryGet(T2IParamTypes.MaskImage, out Image mask) && mask is not null;
        // On an edit model the init image is the picture being edited; once PromptImages exist Swarm stops using it as a reference, so it goes first explicitly.
        if (family.EditsInitImage && !maskedEdit && images.Count == 0 && input.TryGet(T2IParamTypes.InitImage, out Image init) && init is not null)
        {
            images.Add(init);
        }
        int userImages = images.Count;
        List<CharFile.Reference> refs = [];
        if (input.Get(CharacterParams.References, "Auto") == "Auto" && family.MaxImages > 0 && !maskedEdit)
        {
            int room = family.MaxImages - userImages;
            int cap = input.Get(CharacterParams.MaxReferences, 0);
            if (cap > 0)
            {
                room = Math.Min(room, cap);
            }
            List<CharFile.Reference> all = character.References();
            refs = room > 0 ? CharacterPrompt.FitRoles(all, r => r.Role, room) : [];
            if (all.Count > 0 && refs.Count < all.Count)
            {
                Logs.Debug($"[Omnichar] {family.Label} takes {family.MaxImages} images; sending {refs.Count} of {fileName}'s {all.Count} references after {userImages} of yours.");
            }
        }
        if (refs.Count > 0)
        {
            images.AddRange(refs.Select(r => new Image(r.Bytes, MediaTypeOf(r.Bytes))));
            input.Set(T2IParamTypes.PromptImages, images);
        }
        // Angle brackets are Swarm prompt syntax; a character file must not be able to inject a <lora:> or <segment:> tag.
        string name = Unbracket(character.Name);
        string description = Unbracket(character.Description);
        string prefix = CharacterPrompt.Prefix(name, description, [.. refs.Select(r => r.Role)], userImages + 1);
        input.Set(T2IParamTypes.Prompt, prefix + StripPrefix(input.Get(T2IParamTypes.Prompt, ""), name, description));
        string lora = input.Get(CharacterParams.UseLora, "Auto") == "Auto" ? AddLora(input, character, family) : null;
        input.ExtraMeta[AppliedKey] = fileName;
        input.ExtraMeta["omnichar_references"] = refs.Count;
        if (lora is not null)
        {
            input.ExtraMeta["omnichar_lora"] = lora;
        }
    }

    /// <summary>Reused parameters carry the prompt this extension already prefixed, so an earlier prefix for the same character is removed before the new one goes on.</summary>
    static string StripPrefix(string prompt, string name, string description)
    {
        string bare = CharacterPrompt.Prefix(name, description, [], 1);
        string ordinal = CharacterPrompt.Prefix(name, description, ["face"], 1);
        string tail = Regex.Escape(ordinal[$"Image 1 shows ".Length..]);
        Regex earlier = new($"^(?:Images? \\d+(?:, \\d+)*(?: and \\d+)? shows? {tail}" + (bare.Length > 0 ? $"|{Regex.Escape(bare)}" : "") + ")");
        string stripped = prompt;
        for (Match m = earlier.Match(stripped); m.Success && m.Length > 0; m = earlier.Match(stripped))
        {
            stripped = stripped[m.Length..];
        }
        return stripped;
    }

    static string Unbracket(string text)
    {
        return text.Replace('<', '(').Replace('>', ')');
    }

    static MediaType MediaTypeOf(byte[] b)
    {
        return b[0] == 0x89 ? MediaType.ImagePng : b[0] == 0xFF ? MediaType.ImageJpg : MediaType.ImageWebp;
    }

    /// <summary>Unpacks the LoRA for this family once, registers it with Swarm's LoRA list, and adds it to this generation.</summary>
    static string AddLora(T2IParamInput input, CharFile character, Family family)
    {
        List<string> carried = character.LoraArchs();
        CharFile.LoraPayload payload = null;
        foreach (string candidate in family.LoraArchs.Where(carried.Contains))
        {
            CharFile.LoraPayload lora = character.Lora(candidate);
            if (lora is null)
            {
                continue;
            }
            if (!character.LoraIsCurrent(candidate))
            {
                Logs.Warning($"[Omnichar] {character.FileName}'s {candidate} LoRA was trained for other references or by an older Omnichar, so it is not applied.");
                continue;
            }
            if (family.LoraBase is not null && lora.Base.Length > 0 && !lora.Base.ToLowerInvariant().Contains(family.LoraBase))
            {
                Logs.Warning($"[Omnichar] {character.FileName}'s {candidate} LoRA was trained on {string.Concat(lora.Base.Where(c => !char.IsControl(c)).Take(120))}, not {family.Label}, so it is not applied.");
                continue;
            }
            payload = lora;
            break;
        }
        if (payload is null)
        {
            return null;
        }
        string arch = payload.Arch;
        // The checksum names the unpacked file, so anything but 64 hex digits could steer the path.
        if (!Regex.IsMatch(payload.Sha256, "^[0-9a-fA-F]{64}$"))
        {
            Logs.Warning($"[Omnichar] {character.FileName}'s {arch} LoRA has no valid checksum, so it is not applied.");
            return null;
        }
        T2IModelHandler handler = Program.T2IModelSets["LoRA"];
        string root = handler.FolderPaths.FirstOrDefault() ?? throw new SwarmUserErrorException("Swarm has no LoRA folder configured.");
        string stem = Utilities.StrictFilenameClean(Path.GetFileNameWithoutExtension(character.FileName)).Replace('/', '_');
        string name = $"{LoraSubfolder}/{stem}-{arch}-{payload.Sha256[..12].ToLowerInvariant()}";
        string path = Path.GetFullPath(Path.Combine(root, $"{name}.safetensors"));
        if (!path.StartsWith(Path.GetFullPath(Path.Combine(root, LoraSubfolder)) + Path.DirectorySeparatorChar))
        {
            throw new SwarmUserErrorException($"{character.FileName} names a LoRA outside the LoRA folder.");
        }
        lock (ExtractLock)
        {
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                character.ExtractLora(payload, path);
            }
            if (!handler.Models.ContainsKey($"{name}.safetensors"))
            {
                handler.AddAllFromFolder(root, LoraSubfolder, handler.Models);
            }
        }
        double strength = input.Get(CharacterParams.LoraStrength, -1);
        if (strength < 0)
        {
            strength = payload.Strength;
        }
        List<string> loras = [.. input.Get(T2IParamTypes.Loras, [])];
        if (loras.Contains(name))
        {
            // Already there from reused parameters; the saved weight is the one the user last ran with.
            return name;
        }
        List<string> weights = [.. input.Get(T2IParamTypes.LoraWeights, [])];
        while (weights.Count < loras.Count)
        {
            weights.Add("1");
        }
        loras.Add(name);
        weights.Add($"{strength}");
        input.Set(T2IParamTypes.Loras, loras);
        input.Set(T2IParamTypes.LoraWeights, weights);
        if (input.TryGet(T2IParamTypes.LoraTencWeights, out List<string> tenc))
        {
            input.Set(T2IParamTypes.LoraTencWeights, [.. tenc, $"{strength}"]);
        }
        if (input.TryGet(T2IParamTypes.LoraSectionConfinement, out List<string> confinements))
        {
            // -1 is the global scope, which is what a missing confinement list means.
            input.Set(T2IParamTypes.LoraSectionConfinement, [.. confinements, "-1"]);
        }
        return name;
    }
}
