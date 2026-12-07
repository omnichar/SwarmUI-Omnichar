using SwarmUI.Accounts;
using SwarmUI.Core;
using SwarmUI.Utils;
using System.IO;

namespace Omnichar.Swarm;

/// <summary>Omnichar characters (.char) on the Generate tab through Swarm's native features, and a tab to create them.</summary>
public class OmnicharExtension : Extension
{
    public static PermInfo PermCreate = Permissions.Register(new("omnichar_create_character", "[Omnichar] Create Characters",
        "Allows this user to build .char files from uploaded images, which are saved into the shared Models/characters folder.",
        PermissionDefault.POWERUSERS, Permissions.GroupControl, PermSafetyLevel.UNTESTED));

    /// <summary>This extension's folder, where the character builder scripts live.</summary>
    public static string Folder;

    public override void OnPreInit()
    {
        ExtensionAuthor = "Omnichar";
        Description = "Consistent characters from .char files on the Generate tab, using Swarm's own prompt images and LoRAs.";
        License = "MIT";
        ReadmeURL = "https://github.com/omnichar/SwarmUI-Omnichar";
        ScriptFiles.Add("Assets/omnichar.js");
        StyleSheetFiles.Add("Assets/omnichar.css");
    }

    public override void OnInit()
    {
        Folder = FilePath;
        CharacterParams.Register();
        CharacterRouting.Register();
        CharacterCreatorAPI.Register();
    }

    /// <summary>Swarm's characters folder, under its model root.</summary>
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
