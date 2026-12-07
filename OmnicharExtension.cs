using SwarmUI.Accounts;
using SwarmUI.Builtin_ComfyUIBackend;
using SwarmUI.Core;
using SwarmUI.Utils;
using System.IO;

namespace Omnichar.Swarm;

/// <summary>Omnichar characters (.char) in the Generate tab, a tab to create them, and LoRA training through Inline Core.</summary>
public class OmnicharExtension : Extension
{
    public const string FeatureId = "omnichar";

    public const string NodePackUrl = "https://github.com/omnichar/ComfyUI-Omnichar";

    public static PermInfo PermTrain = Permissions.Register(new("omnichar_train", "[Omnichar] Train LoRAs",
        "Allows this user to install and run the Omnichar trainer, which uses the GPU for long stretches.",
        PermissionDefault.POWERUSERS, Permissions.GroupControl, PermSafetyLevel.UNTESTED));

    public static PermInfo PermCreate = Permissions.Register(new("omnichar_create_character", "[Omnichar] Create Characters",
        "Allows this user to build .char files from uploaded images, which are saved into the shared Models/characters folder.",
        PermissionDefault.POWERUSERS, Permissions.GroupControl, PermSafetyLevel.UNTESTED));

    /// <summary>This extension's folder, where the character builder script lives.</summary>
    public static string Folder;

    public override void OnPreInit()
    {
        ExtensionAuthor = "Omnichar";
        Description = "Consistent characters from .char files, and LoRA training, inside SwarmUI.";
        License = "MIT";
        ReadmeURL = "https://github.com/omnichar/SwarmUI-Omnichar";
        ScriptFiles.Add("Assets/omnichar.js");
        StyleSheetFiles.Add("Assets/omnichar.css");
        // Must be in before the self-start backend emits comfy-auto-model.yaml.
        ComfyUISelfStartBackend.FoldersToForwardInComfyPath.Add("characters");
    }

    public override void OnInit()
    {
        Folder = FilePath;
        InstallableFeatures.RegisterInstallableFeature(new("Omnichar Characters", FeatureId, NodePackUrl, "Omnichar",
            "This will install ComfyUI-Omnichar (GPLv3), which reads .char character files.\nDo you wish to install?"));
        ComfyUIBackendExtension.NodeToFeatureMap["OmnicharLoadCharacter"] = FeatureId;
        CharacterParams.Register();
        CharacterWorkflow.Register();
        TrainerAPI.Register();
        CharacterCreatorAPI.Register();
    }

    public override void OnShutdown()
    {
        TrainerCore.Stop();
    }

    /// <summary>Swarm's own characters folder, which ComfyUI and the trainer both read and write.</summary>
    public static string CharactersFolder
    {
        get
        {
            string folder = Utilities.CombinePathWithAbsolute(Program.ServerSettings.Paths.ActualModelRoot, "characters");
            Directory.CreateDirectory(folder);
            return folder;
        }
    }
}
