<div align="center">

# SwarmUI Omnichar

**Consistent `.char` characters and LoRA training inside SwarmUI.**

Official Omnichar extension for [SwarmUI](https://github.com/mcmonkeyprojects/SwarmUI). Create a
character from a few photos, pick it on the Generate tab and get the same person in every image, or
train a LoRA on your own GPU from a new Trainer tab. Reference images currently go to FLUX.2 dev and klein 9B / 4B, and the
trainer covers Z-Image, FLUX.2 klein and Krea 2.

[**Install**](#installation) ·
[**Omnichar Studio**](https://github.com/omnichar/OmniChar) ·
[**ComfyUI nodes**](https://github.com/omnichar/ComfyUI-Omnichar) ·
[**Try it in your browser**](https://cloud.omnichar.org) ·
[**How licensing works?**](https://www.omnichar.org/licensing)

[![Website][website-shield]][website-url]
[![License: MIT][license-shield]][license-url]
[![SwarmUI extension][swarm-shield]][swarm-url]
<br>
[![Discord][discord-shield]][discord-url]
[![Reddit][reddit-shield]][reddit-url]

<img width="1600" alt="A character selected on SwarmUI's Generate tab" src="docs/generate-tab.png" />

</div>

[website-shield]: https://img.shields.io/badge/Website-omnichar.org-blue?style=flat
[website-url]: https://omnichar.org
[license-shield]: https://img.shields.io/badge/License-MIT-blue?style=flat
[license-url]: LICENSE
[swarm-shield]: https://img.shields.io/badge/SwarmUI-extension-blue?style=flat
[swarm-url]: https://github.com/mcmonkeyprojects/SwarmUI
[discord-shield]: https://img.shields.io/badge/Discord-Join%20the%20community-5865F2?logo=discord&logoColor=white&style=flat
[discord-url]: https://discord.gg/cSUS88VdY9
[reddit-shield]: https://img.shields.io/badge/Reddit-r%2Fomnichar-FF4500?logo=reddit&logoColor=white&style=flat
[reddit-url]: https://www.reddit.com/r/omnichar/

A `.char` holds a character's reference images, its locked description, and often a trained LoRA.
Build one right here in the Omnichar Characters tab, in [Omnichar Studio](https://omnichar.org) on
your own GPU, in [Omnichar Cloud](https://cloud.omnichar.org), or with the
[ComfyUI nodes](https://github.com/omnichar/ComfyUI-Omnichar). Every one of them works in Swarm.
Everything runs locally. There is no account, and nothing is uploaded.

## Features

- **Create Characters**: Build a `.char` from face, body and outfit photos plus a description
- **Character Picker**: Choose a `.char` from a dropdown on the Generate tab
- **Locked Description**: The character's description goes into your prompt
- **Reference Images**: Sent as reference latents on FLUX.2, in the order the prompt addresses them
- **Trained LoRA**: Applied automatically when the character has one for the model you picked
- **Trainer Tab**: Build a dataset, auto-caption it and train a LoRA on your own GPU
- **Base Models**: The trainer downloads the base weights it needs with one click
- **Checkpoints**: Export any saved step mid-run, straight into Swarm's LoRA picker
- **GPU Hand-off**: Swarm frees its ComfyUI VRAM before a training run starts

## Requirements

- SwarmUI with its ComfyUI backend
- An NVIDIA GPU
- Python 3.10+ on PATH (for the trainer only)

## Installation

1. Go to Swarm's extensions folder:
   ```bash
   cd SwarmUI/src/Extensions
   ```

2. Clone this repository:
   ```bash
   git clone https://github.com/omnichar/SwarmUI-Omnichar
   ```

3. Rebuild Swarm by running its update script, or launching with `launch-dev`

4. On the Generate tab, open **Omnichar Character** and click **Install Omnichar Characters**. This
   installs [ComfyUI-Omnichar](https://github.com/omnichar/ComfyUI-Omnichar) into Swarm's ComfyUI backend.

## Create a Character

<img width="1600" alt="The Omnichar Characters tab with face and body references added" src="docs/characters-tab.png" />

1. **Open the tab**: Click **Omnichar Characters** in Swarm's top bar.

2. **Name it**: The name becomes the file name, so `Mira` is saved as `Models/characters/Mira.char`.

3. **Describe it**: Write what stays the same in every image: face, hair, build and signature
   clothes. Every model reads this text, and a LoRA trained later binds to it.

4. **Add references**: Up to 3 images each for **Face**, **Body** and **Outfit** (PNG, JPEG or
   WebP, 12 MB each). Face references carry the identity. A single clear face photo works; a body
   and an outfit shot help with build and clothes. Click the cross on a thumbnail to remove it.

5. **Pick a reference size**: 512 suits FLUX.2 klein. **Each model's own size** keeps more detail
   in a bigger file.

6. **Create**: Click **Create character**. It takes a few seconds and needs the
   **Install Omnichar Characters** step above, because the file is built with the official
   `omnichar-sdk` in Swarm's ComfyUI environment. Tick **Overwrite** to replace a character of the
   same name.

7. **Use it**: Click **Use on Generate tab** next to it under **Your characters**. Swarm switches to
   the Generate tab with the character selected in the Omnichar Character group.

The tab needs the `omnichar_create_character` permission, which power users have by default. This
version stores references and the description. To give a character a trained LoRA, build it in
Omnichar Studio, or apply the trained LoRA from Swarm's LoRA picker alongside the character.

## Where Characters Live

Put `.char` files in `SwarmUI/Models/characters/`, or create them in the Omnichar Characters tab.
The Character dropdown lists whatever is there.

To share one folder with Omnichar Studio, set Studio's `INLINE_CHARACTERS_DIR` to Swarm's
`Models/characters` and both read the same files.

## Parameters

<img width="394" alt="The Omnichar Character parameter group" src="docs/character-params.png" />

| Parameter | What it does |
| --- | --- |
| Omnichar Character | The `.char` file to use. |
| Character LoRA | **Auto** applies the character's LoRA when the file has one. **Off** never applies it. |
| Character LoRA Strength | Set to -1 to use the strength saved in the character. |
| Character References | **Auto** sends reference images on FLUX.2 (dev, klein 4B and 9B). Other models get the description and LoRA only. |
| Character Max References | Caps the number of reference images. Set to 0 for no cap. |

The same four seeds on FLUX.2 klein 4B, without a character and with `mira.char`:

<img width="1330" alt="The same seeds with and without a character" src="docs/consistency.jpg" />

### Limits

- The character applies to the base generation. The refiner, regional prompts and `<segment>`
  prompts do not get it.
- Remote ComfyUI backends (API-by-URL) need the same `.char` file in their own `models/characters`.
- For anything else, use the Omnichar nodes directly in the Comfy Workflow tab.

### Licensed characters

Enter the license once, using the Omnichar license button in the Comfy Workflow tab. The extension
never puts a license key into a workflow, because Swarm writes workflows to its debug log.

## Trainer

The Omnichar Trainer tab needs the `omnichar_train` permission, which power users have by default.

1. **Install trainer**: Creates a Python venv in `dlbackend/omnichar` and installs
   `omnichar-core[all]`. The download is several GB.

2. **Start trainer**: Runs Omnichar's engine on a random port, bound to `127.0.0.1` only.

3. **Dataset**: Create one and add 10 to 30 images. Then auto-caption them, or write the captions
   yourself.

4. **Train**: Pick a model (Z-Image, FLUX.2 klein or Krea 2). If its base weights are missing,
   click **Download base model**. Then click **Start training**.

<img width="1600" alt="The Omnichar Trainer tab after a finished run" src="docs/trainer-tab.png" />

Results land in `Models/Lora/Omnichar`, and the model list refreshes when a run finishes. Avoid
generating in Swarm while a run is going, because both need the GPU.

Base model weights download into `dlbackend/omnichar/models`. Weights already in Swarm's model
folders are picked up when their layout matches.

A 300-step FLUX.2 klein run on 26 skin-texture images, same seeds without (top) and with (bottom)
the LoRA:

<img width="768" alt="The same seeds without and with the trained LoRA" src="docs/trained-lora.jpg" />

## Security

- The trainer listens on `127.0.0.1` only. The browser never talks to it directly: every call goes
  through Swarm, is checked against your Swarm permissions, and is limited to a fixed list of
  training channels.
- Calls that take a server path or download from a URL are not exposed. The base-model download
  only fetches the trainer's own fixed list of files.
- Trainer uploads must be PNG, JPEG or WebP, up to 32 MB each.
- Character references are checked twice: by file signature in Swarm, then decoded by Pillow, which
  refuses anything over 64 megapixels. Swarm names every file it writes, so nothing from an upload
  reaches a path, and a character can only be saved inside `Models/characters`.

## License

MIT. [ComfyUI-Omnichar](https://github.com/omnichar/ComfyUI-Omnichar), which this extension
installs, is GPL-3.0-or-later.

## Links

- [Omnichar Studio](https://omnichar.org)
- [Omnichar Cloud](https://cloud.omnichar.org)
- [ComfyUI Omnichar](https://github.com/omnichar/ComfyUI-Omnichar)
- [SwarmUI](https://github.com/mcmonkeyprojects/SwarmUI)
- [Report an issue](https://github.com/omnichar/SwarmUI-Omnichar/issues)
