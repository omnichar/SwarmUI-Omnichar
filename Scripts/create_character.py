# SPDX-License-Identifier: MIT
"""Builds a .char with omnichar-sdk, the format's own writer, from a spec SwarmUI wrote to a temp folder; --check and --install manage the SDK."""

import json
import subprocess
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


#: Pinned to the format version this extension reads; a newer SDK could write files it does not understand.
SDK_REQUIREMENT = "omnichar-sdk>=0.1.2,<0.2"


def check() -> dict:
    from importlib.metadata import version

    import omnichar_sdk  # noqa: F401 - importing is the check
    import PIL  # noqa: F401

    return {"ok": True, "version": version("omnichar-sdk")}


def install() -> dict:
    done = subprocess.run(
        [sys.executable, "-m", "pip", "install", SDK_REQUIREMENT, "Pillow>=10.0"],
        capture_output=True,
        text=True,
        timeout=540,
    )
    if done.returncode != 0:
        return {"ok": False, "error": "pip could not install omnichar-sdk: " + (done.stderr.strip().splitlines() or ["no output"])[-1]}
    return {"ok": True}


def main() -> None:
    try:
        if sys.argv[1] == "--check":
            result = check()
        elif sys.argv[1] == "--install":
            result = install()
        else:
            result = build(json.loads(Path(sys.argv[1]).read_text(encoding="utf-8")))
    except ImportError:
        result = {"ok": False, "error": "omnichar-sdk is not installed. Click Install character builder in the Omnichar Characters tab."}
    except Exception as error:  # noqa: BLE001 - every failure goes back to Swarm as a message, not a traceback
        result = {"ok": False, "error": str(error) or type(error).__name__}
    print(json.dumps(result))


if __name__ == "__main__":
    main()
