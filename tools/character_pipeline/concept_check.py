#!/usr/bin/env python3
"""Verify a concept image by garment hue signature, without trusting the viewer.

The image service has served mismatched pictures for a given path at least once
this session, so a generated concept is checked here against the palette its
dossier promises before it is kept:

    python3 tools/character_pipeline/concept_check.py --role Q \
        Assets/Art/Characters/Q/Concept/lihui_front.png

Checks:
  * the border is paper-like (light, low saturation);
  * the garment pixels in the torso band carry the role's hue family:
    Protagonist = warm brown (15-55 deg), Q = olive (55-100 deg),
    N = sage green (55-110 deg), each as a share of saturated garment pixels;
  * skin tone is present in the head band.
Exit code 1 and a report when a check fails.
"""
from __future__ import annotations

import argparse
import sys
from pathlib import Path

import numpy as np
from PIL import Image

# Minimum share of garment pixels whose hue must fall inside the family.
HUE_FAMILY = {
    "Protagonist": (15.0, 55.0, 0.35),
    "Q": (55.0, 100.0, 0.15),
    "N": (55.0, 110.0, 0.15),
}


def garment_hues(pixels: np.ndarray) -> np.ndarray:
    """Hue in degrees for saturated, mid-value pixels of an RGB float array in 0..1."""
    mx = pixels.max(axis=1)
    mn = pixels.min(axis=1)
    d = np.maximum(mx - mn, 1e-6)
    s = np.where(mx > 0, (mx - mn) / np.maximum(mx, 1e-6), 0.0)
    mask = (s > 0.12) & (mx > 0.15) & (mx < 0.92)
    px = pixels[mask]
    if len(px) == 0:
        return np.array([])
    r, g, b = px[:, 0], px[:, 1], px[:, 2]
    hr = ((g - b) / d[mask]) % 6
    hg = (b - r) / d[mask] + 2
    hb = (r - g) / d[mask] + 4
    hue = np.where(mx[mask] == r, hr, np.where(mx[mask] == g, hg, hb)) * 60.0
    return hue


def check(path: Path, role: str) -> list[str]:
    problems: list[str] = []
    im = Image.open(path).convert("RGB")
    w, h = im.size
    rgb = np.asarray(im, dtype=np.float32) / 255.0

    # Background: the border ring must be light and unsaturated.
    ring = np.concatenate([
        rgb[: max(8, h // 40)].reshape(-1, 3),
        rgb[-max(8, h // 40):].reshape(-1, 3),
    ])
    bg_mean = ring.mean() * 255.0
    bg_sat = float((ring.max(axis=1) - ring.min(axis=1)).mean() * 255.0)
    if not (110 <= bg_mean <= 235):
        problems.append(f"background too dark for paper: mean {bg_mean:.0f}")
    if bg_sat > 70:
        problems.append(f"background too saturated for paper: mean sat {bg_sat:.0f}")

    # Torso band: the role's garment hue family must be present.
    torso = rgb[int(h * 0.35):int(h * 0.70), int(w * 0.35):int(w * 0.65)].reshape(-1, 3)
    hues = garment_hues(torso)
    low, high, minimum = HUE_FAMILY[role]
    if len(hues) == 0:
        problems.append("torso band has no saturated garment pixels at all")
    else:
        share = float(np.mean((hues >= low) & (hues <= high)))
        if share < minimum:
            problems.append(
                f"garment hue share in {low:.0f}-{high:.0f} deg is {share:.1%}, "
                f"below the {minimum:.0%} this role's dossier promises")
        else:
            print(f"  ok: hue {low:.0f}-{high:.0f} covers {share:.1%} of garment pixels")

    # Head band: skin must be present (warm, light) for a character with a face.
    head = rgb[int(h * 0.04):int(h * 0.30), :].reshape(-1, 3)
    head255 = head * 255.0
    skin = np.all((head255 >= [150, 100, 70]) & (head255 <= [250, 220, 190]), axis=1)
    share = float(np.mean(skin))
    if share < 0.05:
        problems.append(f"head band has almost no skin tone ({share:.1%})")
    else:
        print(f"  ok: skin tone covers {share:.1%} of the head band")

    return problems


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("images", nargs="+", type=Path)
    parser.add_argument("--role", required=True, choices=sorted(HUE_FAMILY))
    args = parser.parse_args(argv)

    failed = False
    for image in args.images:
        print(f"{image}:")
        problems = check(image, args.role)
        if problems:
            failed = True
            for problem in problems:
                print(f"  FAIL: {problem}")
        else:
            print("  verdict: pass")
    return 1 if failed else 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
