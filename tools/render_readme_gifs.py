#!/usr/bin/env python3
"""Assemble the README's animated demos from rendered frames.

The PNG frames are produced by the real DesktopTurntable renderers:

  tools/DemoGifFrames.cs        -> wheel-hero / wheel-space / backdrop-effects
  tools/RenderPanelFrames.ps1   -> control-panel pages

This script crops nothing: it only scales the frames down, adds short cross-fades
between pages/effects, quantizes the clips (a shared hybrid palette for the wheel
and panel, a per-frame median cut for the shifting full-screen gradients) and
writes optimized animated GIFs to docs/gifs. Requires Pillow (tested with 12.3).
"""
from __future__ import annotations

import argparse
from pathlib import Path
from typing import Iterable, Sequence

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
WIDTHS = {
    "wheel-hero.gif": 900,
    "wheel-space.gif": 900,
    "backdrop-effects.gif": 900,
    "control-panel.gif": 900,
}
PANEL_PAGES = ["general", "space-settings", "space-pins", "space-plugins", "space-store",
               "appearance-settings", "backdrop-home", "backdrop-store", "icons", "help"]
PANEL_HOLD_MS = {
    "general": 1700,
    "space-settings": 1500,
    "space-pins": 1400,
    "space-plugins": 1350,
    "space-store": 1500,
    "appearance-settings": 1500,
    "backdrop-home": 1400,
    "backdrop-store": 1500,
    "icons": 1550,
    "help": 1400,
}
EFFECT_GROUP_SIZE = 16


def load_rgb(path: Path, width: int) -> Image.Image:
    with Image.open(path) as opened:
        image = opened.convert("RGB")
    if image.width != width:
        height = round(image.height * width / image.width)
        image = image.resize((width, height), Image.Resampling.LANCZOS)
    return image


def read_manifest(path: Path) -> list[tuple[Path, int]]:
    rows: list[tuple[Path, int]] = []
    for line in path.read_text(encoding="utf-8").splitlines():
        if not line.strip():
            continue
        _clip, name, duration = line.split("\t")
        rows.append((path.parent / name, int(duration)))
    return rows


def extend_last(frame_durs: list[int], total_ms: int) -> list[int]:
    """Hold the final frame of an effect long enough to read it comfortably."""
    out = list(frame_durs)
    if out:
        out[-1] = max(out[-1], total_ms)
    return out


def interleave(
    frames: Sequence[Image.Image],
    durations: Sequence[int],
    *,
    fade_steps: int = 0,
    fade_ms: int = 45,
    wrap_fade: bool = False,
    fade_after: Iterable[int] = (),
) -> tuple[list[Image.Image], list[int]]:
    """Optionally insert cross-fades after the listed frame indexes."""
    after = set(fade_after)
    out_frames: list[Image.Image] = []
    out_durs: list[int] = []
    for i, (frame, ms) in enumerate(zip(frames, durations)):
        out_frames.append(frame)
        out_durs.append(ms)
        if fade_steps and i in after and i + 1 < len(frames):
            nxt = frames[i + 1]
            for step in range(1, fade_steps + 1):
                out_frames.append(Image.blend(frame, nxt, step / (fade_steps + 1)))
                out_durs.append(fade_ms)
    if fade_steps and wrap_fade and len(frames) > 1:
        first, last = frames[0], frames[-1]
        for step in range(1, fade_steps + 1):
            out_frames.append(Image.blend(last, first, step / (fade_steps + 1)))
            out_durs.append(fade_ms)
    return out_frames, out_durs


def build_palette(
    frames: Sequence[Image.Image], background_colors: int = 176, sample_count: int = 8
) -> Image.Image:
    """Make one stable palette per clip from a handful of representative frames.

    A plain median cut on these dark UI clips spends almost every slot on the
    background gradient and turns white icons beige. Max-coverage keeps crisp
    icons but bands the gradient. Combine both: 176 smooth background colors
    from a median cut, 79 neutral/vivid UI accents from max-coverage palettes.
    The fixed palette also makes Pillow's transparent delta frames compact.
    """
    sample_count = min(sample_count, len(frames))
    accent_colors = 255 - background_colors
    neutral_count = round(accent_colors * 22 / 79)
    vivid_count = accent_colors - neutral_count
    picks = sorted(set(round(i * (len(frames) - 1) / (sample_count - 1)) for i in range(sample_count)))
    columns = 4
    rows = (len(picks) + columns - 1) // columns
    sheet = Image.new("RGB", (columns * 360, rows * 225), (0, 0, 0))
    raw_accents: list[tuple[int, int, int]] = []
    for i, pick in enumerate(picks):
        frame = frames[pick]
        thumb = frame.resize((360, 225), Image.Resampling.LANCZOS)
        sheet.paste(thumb, ((i % 4) * 360, (i // 4) * 225))
        accent_quant = frame.quantize(
            colors=96, method=Image.Quantize.MAXCOVERAGE, dither=Image.Dither.NONE
        )
        palette = accent_quant.getpalette()[: 96 * 3]
        raw_accents.extend(tuple(palette[j : j + 3]) for j in range(0, len(palette), 3))
    background = sheet.quantize(
        colors=background_colors, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE
    ).getpalette()[: background_colors * 3]
    unique_accents = list(dict.fromkeys(raw_accents))
    neutral = sorted(
        (c for c in unique_accents if max(c) - min(c) <= 18 and max(c) >= 80),
        key=max,
        reverse=True,
    )
    vivid = sorted(
        (c for c in unique_accents if max(c) - min(c) > 18 and max(c) >= 70),
        key=lambda c: max(c) + 0.35 * (max(c) - min(c)),
        reverse=True,
    )
    accents = neutral[:neutral_count] + vivid[:vivid_count]
    reference = Image.new("P", (1, 1))
    reference.putpalette(background + [channel for color in accents for channel in color])
    return reference


def write_gif(
    frames: Sequence[Image.Image],
    durations: Sequence[int],
    out_path: Path,
    *,
    background_colors: int = 176,
    sample_count: int = 8,
    adaptive_palette: bool = False,
) -> dict:
    if adaptive_palette:
        # Full-screen animated gradients shift too much for one shared palette:
        # a per-frame median-cut keeps each gradient smooth without dithering noise.
        paletted = [
            f.quantize(colors=255, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
            for f in frames
        ]
    else:
        palette = build_palette(frames, background_colors=background_colors, sample_count=sample_count)
        paletted = [f.quantize(palette=palette, dither=Image.Dither.NONE) for f in frames]
    out_path.parent.mkdir(parents=True, exist_ok=True)
    paletted[0].save(
        out_path,
        format="GIF",
        save_all=True,
        append_images=paletted[1:],
        duration=list(durations),
        loop=0,
        optimize=True,
    )
    with Image.open(out_path) as gif:
        n = gif.n_frames
        size = gif.size
        total = sum((gif.seek(i) or gif.info.get("duration", 0)) for i in range(n))
    return {"path": out_path, "frames": n, "size": size, "total_ms": total, "bytes": out_path.stat().st_size}


def make_wheel_gif(frames_dir: Path, manifest_name: str, gif_name: str) -> dict:
    rows = read_manifest(frames_dir / manifest_name)
    width = WIDTHS[gif_name]
    frames = [load_rgb(path, width) for path, _ in rows]
    durations = [ms for _, ms in rows]
    result = write_gif(frames, durations, ROOT / "docs" / "gifs" / gif_name)
    return result


def make_effects_gif(frames_dir: Path) -> dict:
    rows = read_manifest(frames_dir / "manifest_effects.tsv")
    width = WIDTHS["backdrop-effects.gif"]
    frames = [load_rgb(path, width) for path, _ in rows]
    durations = [ms for _, ms in rows]
    if len(frames) % EFFECT_GROUP_SIZE != 0:
        raise SystemExit(f"expected effect groups of {EFFECT_GROUP_SIZE}, got {len(frames)} frames")
    # Hold the last frame of each effect a little longer, then cross-fade to the next.
    groups = len(frames) // EFFECT_GROUP_SIZE
    holds = [1550, 1550, 1550, 1750][:groups]
    for g in range(groups):
        start = g * EFFECT_GROUP_SIZE
        durations[start: start + EFFECT_GROUP_SIZE] = extend_last(
            durations[start: start + EFFECT_GROUP_SIZE], holds[g]
        )
    fade_after = [g * EFFECT_GROUP_SIZE + EFFECT_GROUP_SIZE - 1 for g in range(groups)]
    frames, durations = interleave(
        frames, durations, fade_steps=4, fade_ms=45, wrap_fade=True, fade_after=fade_after
    )
    return write_gif(
        frames,
        durations,
        ROOT / "docs" / "gifs" / "backdrop-effects.gif",
        adaptive_palette=True,
    )


def make_panel_gif(frames_dir: Path) -> dict:
    panel_dir = frames_dir / "panel"
    width = WIDTHS["control-panel.gif"]
    pages = [load_rgb(panel_dir / f"{name}.png", width) for name in PANEL_PAGES]
    # Hold each page, then dissolve to the next. Wrap the last one back to overview.
    frames: list[Image.Image] = []
    durations: list[int] = []
    for page, name in zip(pages, PANEL_PAGES):
        frames.append(page)
        durations.append(PANEL_HOLD_MS[name])
        nxt = pages[(pages.index(page) + 1) % len(pages)]
        for step in range(1, 5):
            frames.append(Image.blend(page, nxt, step / 5))
            durations.append(48)
    return write_gif(frames, durations, ROOT / "docs" / "gifs" / "control-panel.gif")


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--frames", type=Path, required=True, help="directory containing rendered PNG frames and manifest_*.tsv")
    ap.add_argument("--only", choices=["wheel", "space", "effects", "panel"], action="append", help="build only selected clip(s)")
    args = ap.parse_args()
    frames_dir = args.frames.resolve()
    only = set(args.only or ["wheel", "space", "effects", "panel"])
    jobs = []
    if "wheel" in only:
        jobs.append(lambda: make_wheel_gif(frames_dir, "manifest_wheel.tsv", "wheel-hero.gif"))
    if "space" in only:
        jobs.append(lambda: make_wheel_gif(frames_dir, "manifest_space.tsv", "wheel-space.gif"))
    if "effects" in only:
        jobs.append(lambda: make_effects_gif(frames_dir))
    if "panel" in only:
        jobs.append(lambda: make_panel_gif(frames_dir))
    for job in jobs:
        info = job()
        print(f"{info['path'].relative_to(ROOT)}: {info['bytes'] / 1024:.0f} KB, {info['frames']} frames, "
              f"{info['total_ms'] / 1000:.1f}s, {info['size'][0]}x{info['size'][1]}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
