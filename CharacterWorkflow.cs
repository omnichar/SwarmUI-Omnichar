using Newtonsoft.Json.Linq;
using SwarmUI.Builtin_ComfyUIBackend;
using SwarmUI.Utils;

namespace Omnichar.Swarm;

/// <summary>Adds the ComfyUI-Omnichar nodes to Swarm's generated workflow when a character is set.</summary>
public static class CharacterWorkflow
{
    public static void Register()
    {
        // After Swarm's own LoRAs (-10), so the character adapter stacks on top of them.
        WorkflowGenerator.AddModelGenStep(ApplyLora, -9.5);
        // After both prompts exist (-8, -7) and before ControlNet (-6) reads them.
        WorkflowGenerator.AddStep(AttachCharacter, -6.9);
    }

    public static bool TryCharacter(WorkflowGenerator g, out string name)
    {
        if (!g.UserInput.TryGet(CharacterParams.Character, out name) || string.IsNullOrWhiteSpace(name))
        {
            return false;
        }
        if (!g.Features.Contains(OmnicharExtension.FeatureId))
        {
            throw new SwarmUserErrorException("An Omnichar character is set, but ComfyUI-Omnichar is not installed on this backend. Install it from the Omnichar Character group.");
        }
        return true;
    }

    public static string LoadNode(WorkflowGenerator g, string name)
    {
        return g.CreateNode("OmnicharLoadCharacter", new JObject()
        {
            ["char"] = name,
            ["char_path"] = "",
            ["output"] = g.IsVideoModel() ? "video" : "image"
        });
    }

    public static void ApplyLora(WorkflowGenerator g)
    {
        if (g.LoadingModelType != "Base" || !TryCharacter(g, out string name) || g.UserInput.Get(CharacterParams.UseLora, "Auto") == "Off")
        {
            return;
        }
        // Auto means "the adapter trained for this model"; one for another family would fail the node's coverage check.
        string arch = CharManifest.LoraArchs(name).FirstOrDefault(a => LoraArchsFor(g).Contains(a));
        if (arch is null)
        {
            return;
        }
        JObject inputs = new()
        {
            ["model"] = g.LoadingModel,
            ["char"] = new JArray(LoadNode(g, name), 0),
            ["strength"] = g.UserInput.Get(CharacterParams.LoraStrength, -1),
            ["arch"] = arch,
            ["min_key_coverage"] = 0.9
        };
        if (g.LoadingClip is not null)
        {
            inputs["clip"] = g.LoadingClip;
        }
        string lora = g.CreateNode("OmnicharApplyCharacterLoRA", inputs);
        g.LoadingModel = [lora, 0];
        if (g.LoadingClip is not null)
        {
            g.LoadingClip = [lora, 1];
        }
    }

    /// <summary>Payload names a LoRA for this model may carry; Core's trainer calls FLUX.2 klein "flux2".</summary>
    public static string[] LoraArchsFor(WorkflowGenerator g)
    {
        if (g.IsFlux2Klein4B() || g.IsFlux2Klein9B()) { return ["flux2-klein", "flux2"]; }
        if (g.IsFlux2Dev()) { return ["flux2"]; }
        if (g.IsKrea2()) { return ["krea2"]; }
        if (g.IsZImage()) { return ["z-image"]; }
        if (g.IsMiniMaxH3() || g.IsMiniMaxH3Image()) { return ["minimax-h3"]; }
        return [];
    }

    public static void AttachCharacter(WorkflowGenerator g)
    {
        if (!TryCharacter(g, out string name))
        {
            return;
        }
        bool refs = g.UserInput.Get(CharacterParams.References, "Auto") == "Auto" && g.IsAnyFlux2();
        (string encoder, string key) = FindPromptInput(g, g.FinalPrompt)
            ?? throw new SwarmUserErrorException("Omnichar could not find this model's prompt encoder, so the character was not applied. Use the Comfy Workflow tab for this model.");
        JObject encoderInputs = (JObject)g.Workflow[encoder]["inputs"];
        string decode = g.CreateNode("OmnicharDecodeCharacter", new JObject()
        {
            ["char"] = new JArray(LoadNode(g, name), 0),
            // ordinal names references by position, which only helps when the references are sent.
            ["style"] = refs ? "ordinal" : "description-only",
            ["prompt"] = encoderInputs[key].ToString(),
            ["arch"] = "originals",
            ["max_references"] = g.UserInput.Get(CharacterParams.MaxReferences, 0),
            ["size_from"] = "first",
            ["fit"] = "pad",
            ["voice"] = "never",
            ["audio_position"] = 1,
            // Never a key here: Swarm logs whole workflows at debug level; the node pack's stored secret is used.
            ["license_key"] = ""
        });
        encoderInputs[key] = new JArray(decode, 4);
        if (!refs)
        {
            return;
        }
        // The node's own guidance: feed references to positive and negative alike.
        g.FinalPrompt = AttachReferences(g, g.FinalPrompt, decode);
        g.FinalNegativePrompt = AttachReferences(g, g.FinalNegativePrompt, decode);
    }

    public static JArray AttachReferences(WorkflowGenerator g, JArray conditioning, string decode)
    {
        string node = g.CreateNode("OmnicharCharacterReferenceLatent", new JObject()
        {
            ["conditioning"] = conditioning,
            ["refs"] = new JArray(decode, 2),
            ["vae"] = g.CurrentVae.Path
        });
        return [node, 0];
    }

    /// <summary>Walks back from the final conditioning to the encoder holding the literal prompt text.</summary>
    public static (string, string)? FindPromptInput(WorkflowGenerator g, JArray start)
    {
        Queue<(string, int)> pending = new([(start[0].ToString(), 0)]);
        HashSet<string> seen = [];
        while (pending.TryDequeue(out (string id, int depth) at))
        {
            if (!seen.Add(at.id) || g.Workflow[at.id]?["inputs"] is not JObject inputs)
            {
                continue;
            }
            foreach (string key in new[] { "prompt", "text" })
            {
                if (inputs[key]?.Type == JTokenType.String)
                {
                    return (at.id, key);
                }
            }
            if (at.depth >= 6)
            {
                continue;
            }
            foreach (JProperty input in inputs.Properties())
            {
                if (input.Value is JArray link && link.Count == 2 && (input.Name.Contains("cond") || input.Name == "positive"))
                {
                    pending.Enqueue((link[0].ToString(), at.depth + 1));
                }
            }
        }
        return null;
    }
}
