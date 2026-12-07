using SwarmUI.Text2Image;
using System.IO;

namespace Omnichar.Swarm;

/// <summary>The Omnichar parameter group on the Generate tab.</summary>
public static class CharacterParams
{
    public static T2IParamGroup Group;

    public static T2IRegisteredParam<string> Character, UseLora, References;

    public static T2IRegisteredParam<double> LoraStrength;

    public static T2IRegisteredParam<int> MaxReferences;

    public static void Register()
    {
        Group = new("Omnichar Character", Toggles: true, Open: false, OrderPriority: -3,
            Description: "Generate a consistent character from a .char file in Models/characters.");
        Character = T2IParamTypes.Register<string>(new("Omnichar Character",
            "A .char file from Models/characters. Create one in the Omnichar Characters tab, or bring one from Omnichar Studio.",
            "", Group: Group, OrderPriority: 1, GetValues: _ => ListCharacters()));
        UseLora = T2IParamTypes.Register<string>(new("Character LoRA",
            "Auto applies the character's LoRA when it has one trained for this model family, and skips it otherwise.",
            "Auto", Group: Group, OrderPriority: 2, GetValues: _ => ["Auto", "Off"]));
        LoraStrength = T2IParamTypes.Register<double>(new("Character LoRA Strength",
            "How strongly the character's LoRA applies. -1 uses the strength saved in the character.",
            "-1", Min: -1, Max: 4, Step: 0.05, Group: Group, OrderPriority: 3,
            Examples: ["-1", "0.8", "1"]));
        References = T2IParamTypes.Register<string>(new("Character References",
            "Auto adds the character's reference images to Swarm's prompt images on models that take references (FLUX.2, Flux.1 Kontext, Qwen Image Edit). Other models get the description and LoRA only.",
            "Auto", Group: Group, OrderPriority: 4, GetValues: _ => ["Auto", "Off"]));
        MaxReferences = T2IParamTypes.Register<int>(new("Character Max References",
            "Cap the character's reference images. Slots are shared between face, body and outfit. 0 uses the model's own limit.",
            "0", Min: 0, Max: 16, Group: Group, OrderPriority: 5, IsAdvanced: true));
    }

    /// <summary>Top-level files only, so a value can never name a path outside the characters folder.</summary>
    public static List<string> ListCharacters()
    {
        try
        {
            return [.. Directory.EnumerateFiles(OmnicharExtension.CharactersFolder, "*.char", SearchOption.TopDirectoryOnly)
                .Select(f => Path.GetFileName(f)).Order()];
        }
        catch (IOException)
        {
            return [];
        }
        catch (UnauthorizedAccessException)
        {
            return [];
        }
    }
}
