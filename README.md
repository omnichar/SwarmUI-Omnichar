<div align="center">

# SwarmUI Omnichar

**The same character in every image, from a `.char` file, using SwarmUI's own features.**

Pick a character on the Generate tab and Swarm sends its reference images as prompt images, puts
its description in your prompt, and applies its LoRA. It runs on your GPU for free, needs no custom
ComfyUI nodes or account, and uploads nothing.

[![License: MIT][license-shield]][license-url]
[![SwarmUI extension][swarm-shield]][swarm-url]

<img width="1600" alt="A character selected on SwarmUI's Generate tab" src="docs/generate-tab.png" />

</div>

[license-shield]: https://img.shields.io/badge/License-MIT-blue?style=flat
[license-url]: LICENSE
[swarm-shield]: https://img.shields.io/badge/SwarmUI-extension-blue?style=flat
[swarm-url]: https://github.com/mcmonkeyprojects/SwarmUI

A `.char` is a zip holding a character's reference images (face, body, outfit), a description,
and optionally a trained LoRA. Create one in this extension's **Omnichar Characters** tab, or
bring one from [Omnichar Studio](https://github.com/omnichar/OmniChar).

## Installation

```bash
cd SwarmUI/src/Extensions
git clone https://github.com/omnichar/SwarmUI-Omnichar
```

Then rebuild Swarm by running its update script, or launching with `launch-dev`. There is nothing
else to install to use characters.

## Use a Character

1. Put `.char` files in `SwarmUI/Models/characters/`, or create one (below).
2. On the Generate tab, turn on the **Omnichar Character** group and pick the character.
3. Write your prompt as usual, for example `reading a book in a cozy cafe by the window`.

<img width="394" alt="The Omnichar Character parameter group" src="docs/character-params.png" />

| Parameter | What it does |
| --- | --- |
| Omnichar Character | The `.char` file to use. |
| Character References | **Auto** adds the character's references to Swarm's prompt images on models that take references. **Off** sends the description only. |
| Character LoRA | **Auto** applies the character's LoRA when it has one for this model family. **Off** never applies it. |
| Character LoRA Strength | -1 uses the strength saved in the character. |
| Character Max References | Caps the character's reference images. 0 uses the model's own limit. |

## How It Works

Before Swarm builds the workflow, the extension reads the `.char` and fills in ordinary Swarm
parameters:

- **Prompt images**: the character's references go after any images you dropped into the prompt
  yourself, so your images keep their numbers. Swarm's workflow turns them into references
  the same way it does for images you add by hand.
- **Prompt**: a line naming those positions goes in front of your prompt, for example
  `Images 2 and 3 show Mira, the same character in every image.`, followed by the description. The
  numbering starts after your own images. The text matches `omnichar-sdk` byte for byte; see
  [tests](tests/CharacterPromptCheck).
- **LoRA**: if the character carries a LoRA for this model family, the extension unpacks it once
  into `Models/Lora/Omnichar/characters/`, verifies its checksum, and adds it to Swarm's LoRA list
  next to any LoRAs you picked. As in Omnichar Studio, a LoRA trained before the character's
  references changed is skipped, and so is a FLUX.2 LoRA trained on a different size.

The Comfy Workflow tab's generated workflow shows the same thing, built from stock nodes.

### Supported models

| Model family | References | Max images (yours + character's) | Character LoRA |
| --- | --- | --- | --- |
| FLUX.2 dev, klein 4B, klein 9B | Reference latents | 4 | When the file has one trained on that size |
| Qwen Image Edit Plus (2509) | Image-edit text encoder + reference latents | 3 | No |
| Qwen Image Edit | Image-edit text encoder | 1 | No |
| Flux.1 Kontext dev | Reference latents | 2 | No |
| Flux.1 dev | Description only | 0 | When the file has one for that model |
| Krea 2, Z-Image, MOSS Image, Qwen Image 2.1, MiniMax H3 | Description only | 0 | When the file has one for that model |
| Anything else | Description only | 0 | No |

Qwen Image 2.1 is under the [Qwen Research License](https://huggingface.co/Qwen/Qwen-Image-2.1)
(non-commercial). Built with Qwen.

On Kontext and Qwen Edit, an init image you are editing stays image 1 and the character fills the
remaining slots. With a mask, Swarm references the masked region instead, so the character goes in
as text only. If Swarm does not recognise a Kontext or Qwen Edit file, set its architecture with
**Edit Metadata** on the model.

### Test results

Run on SwarmUI 0.9.8.4 with no custom nodes installed. The generated workflow for each family:

| Model | What the character added to the workflow |
| --- | --- |
| FLUX.2 klein 4B | 2 prompt images → 2 `ReferenceLatent` |
| Qwen Image Edit Plus (2509) | 2 prompt images → `TextEncodeQwenImageEditPlus` + `ReferenceLatent` |
| Flux.1 Kontext dev | 2 prompt images → 2 `ReferenceLatent` |

Same prompt (`reading a book in a cozy cafe by the window, candid photo`) and seeds, without a
character (top row) and with the fictional `mira.char` (bottom row). The reference images are on
the left.

**FLUX.2 klein 4B**, 4 steps:

<img width="1200" alt="FLUX.2 klein 4B with and without mira.char" src="docs/results-flux2-klein.jpg" />

**Qwen Image Edit Plus (2509)**, 20 steps:

<img width="1200" alt="Qwen Image Edit Plus with and without mira.char" src="docs/results-qwen-edit.jpg" />

**Flux.1 Kontext dev**, 20 steps:

<img width="1200" alt="Flux.1 Kontext dev with and without mira.char" src="docs/results-kontext.jpg" />

**Your images keep their numbers.** A dog photo dropped into the prompt stays Image 1, and the
character becomes Images 2 and 3: `she walks the dog from Image 1 through a city park in autumn`.
Klein drew the dog twice at this seed; the numbering held on klein and Qwen Edit Plus.

<img width="900" alt="A user image kept as Image 1 next to the character" src="docs/results-numbering.jpg" />

## Create a Character

<img width="1600" alt="The Omnichar Characters tab with face and body references added" src="docs/characters-tab.png" />

1. **Install the builder once**: the tab shows **Install character builder** if it is missing. It
   installs [`omnichar-sdk`](https://pypi.org/project/omnichar-sdk/), the format's small
   pure-Python writer (Apache-2.0), into Swarm's Python, and needs Swarm's
   `install_features` permission.
2. **Name it**: `Mira` is saved as `Models/characters/Mira.char`.
3. **Describe it**: what stays the same in every image, such as face, hair, build and signature
   clothes.
4. **Add references**: up to 3 each for **Face**, **Body** and **Outfit** (PNG, JPEG or WebP,
   12 MB each). One clear face photo works; body and outfit shots help with build and clothes.
5. **Create**, then **Use on Generate tab** to switch over with the character selected.

The tab needs the `omnichar_create_character` permission, which power users have by default.
Characters made here hold references and a description. You can add a LoRA from Swarm's LoRA
picker alongside the character.

## Limits

- **Licensed characters are refused.** A `.char` that carries a license needs an online check this
  extension does not run, so it stops with a message instead of generating. Use those in Omnichar
  Studio or with the [ComfyUI nodes](https://github.com/omnichar/ComfyUI-Omnichar).
- The character applies to the main generation. Regional prompts and `<segment>` prompts do not
  get it.
- To train LoRAs inside Swarm, see the separate
  [SwarmUI Omnichar Trainer](https://github.com/omnichar/SwarmUI-Omnichar-Trainer) extension.

## Security

- A `.char` is opened read-only with `omnichar-sdk`'s limits: file count, per-file and total size,
  compression ratio, no symbolic links, no nested archives, and a capped manifest. References and
  the LoRA are checked against the checksums in the manifest.
- Only top-level files in `Models/characters` can be picked, and nothing in a `.char` can name a
  path. The extension turns angle brackets in a character's name or description into parentheses,
  so a file cannot inject Swarm prompt syntax such as `<lora:...>`.
- Generating with a character makes no network calls. The only download is the one-time builder
  install, which runs `pip` when you click it.
- Swarm checks each upload to the Characters tab by its file signature, then Pillow decodes it and
  refuses anything over 64 megapixels. Swarm names every file it writes.

## License

MIT.
