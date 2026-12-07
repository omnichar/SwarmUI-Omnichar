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
            "A .char file from Models/characters. Build one in Omnichar Studio, or train a LoRA in the Omnichar Trainer tab.",
            "", Group: Group, FeatureFlag: OmnicharExtension.FeatureId, OrderPriority: 1, GetValues: _ => ListCharacters()));
        UseLora = T2IParamTypes.Register<string>(new("Character LoRA",
            "Auto applies the character's LoRA when it has one trained for this model family, and skips it otherwise.",
            "Auto", Group: Group, FeatureFlag: OmnicharExtension.FeatureId, OrderPriority: 2, GetValues: _ => ["Auto", "Off"]));
        LoraStrength = T2IParamTypes.Register<double>(new("Character LoRA Strength",
            "How strongly the character's LoRA applies. -1 uses the strength saved in the character.",
            "-1", Min: -1, Max: 4, Step: 0.05, Group: Group, FeatureFlag: OmnicharExtension.FeatureId, OrderPriority: 3,
            Examples: ["-1", "0.8", "1"]));
        References = T2IParamTypes.Register<string>(new("Character References",
            "Auto sends the character's reference images on FLUX.2 models. Other models get the description and LoRA only.",
            "Auto", Group: Group, FeatureFlag: OmnicharExtension.FeatureId, OrderPriority: 4, GetValues: _ => ["Auto", "Off"]));
        MaxReferences = T2IParamTypes.Register<int>(new("Character Max References",
            "Cap the reference images sent. Slots are shared between face, body and outfit. 0 means no cap.",
            "0", Min: 0, Max: 16, Group: Group, FeatureFlag: OmnicharExtension.FeatureId, OrderPriority: 5, IsAdvanced: true));
    }

    /// <summary>Top-level files only, because ComfyUI names nested files with the OS path separator.</summary>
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
