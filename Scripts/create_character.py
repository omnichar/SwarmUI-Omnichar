# SPDX-License-Identifier: MIT
"""Builds a .char with omnichar-sdk, the format's own writer, from a spec SwarmUI wrote to a temp folder."""

import json
import sys
import warnings
from pathlib import Path


def build(spec: dict) -> dict:
    from PIL import Image
    from omnichar_sdk import FLUX2_KLEIN_ARCH, MINIMAX_H3_ARCH, encode_character, write

    # Pillow only warns between this and twice it, so the warning is promoted to make 64 MP a hard cap.
    Image.MAX_IMAGE_PIXELS = 64_000_000
    warnings.simplefilter("error", Image.DecompressionBombWarning)
    pairs = []
    for number, entry in enumerate(spec["images"], start=1):
        try:
            with Image.open(entry["path"]) as image:
                if image.format not in ("PNG", "JPEG", "WEBP"):
                    raise ValueError
                image.load()
                pairs.append((image.convert("RGB"), entry["role"]))
        except (Image.DecompressionBombError, Image.DecompressionBombWarning) as error:
            raise ValueError(f"Reference {number} is larger than 64 megapixels. Downscale it first.") from error
        except (OSError, ValueError) as error:
            raise ValueError(f"Reference {number} is not a readable PNG, JPEG or WebP image.") from error
    doc = encode_character(
        spec["name"],
        spec["description"],
        pairs,
        archs=(FLUX2_KLEIN_ARCH, MINIMAX_H3_ARCH),
        resolution=spec["resolution"] or None,
    )
    write(Path(spec["output"]), doc)
    return {"ok": True, "references": len(pairs)}


def main() -> None:
    try:
        result = build(json.loads(Path(sys.argv[1]).read_text(encoding="utf-8")))
    except ImportError:
        result = {"ok": False, "error": "omnichar-sdk is missing. Click Install Omnichar Characters on the Generate tab first."}
    except Exception as error:  # noqa: BLE001 - every failure goes back to Swarm as a message, not a traceback
        result = {"ok": False, "error": str(error) or type(error).__name__}
    print(json.dumps(result))


if __name__ == "__main__":
    main()
