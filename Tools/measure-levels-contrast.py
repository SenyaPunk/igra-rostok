#!/usr/bin/env python3
"""Measure level HUD contrast from paired Release captures and build baseline/paired comparison.

The `after` folder contains normal PNGs plus contrast/<stem>.background.png,
contrast/<stem>.mask.png, contrast/<stem>.white-background.png and contrast/<stem>.json. Mask PNGs show white Label
ink (without shadows) on black, at the same physical coordinates. JSON labels
contain text, className (or classes), x, y, width, height, color [r,g,b,a] and
opacity (the product of Label/ancestor opacities, excluding color alpha).

The white-background reference puts opaque white behind all HUD scrims and
hides every Label, including its own background. This supplies a conservative
route-independent reference; both actual and white-background ratios must pass.

After values are WCAG foreground/background ratios at glyph cores, using the
resolved text color composited at effective opacity over the hidden-label
background. Antialiasing and text shadows are excluded from the normative ratio.
Before values are estimates: the baseline capture has no hidden-label reference, so a
nearby ring excluding the paired text mask supplies its 95th-percentile background.
This assumes the caption/gauges retained approximately the same layout.
"""
from __future__ import annotations

import argparse
import json
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

LEVELS = ("seed-hall", "water-channels", "greenhouse-heart")
TITLES = {"seed-hall": "Семенной зал", "water-channels": "Водяные каналы",
          "greenhouse-heart": "Сердце оранжереи"}
ESSENTIAL_CLASSES = ("caption", "gauge", "legend")
PALETTE = {"paper": (0.94, 0.95, 0.89), "mint": (0.435, 0.827, 0.690),
           "amber": (0.914, 0.714, 0.361)}


def luminance(rgb: np.ndarray) -> np.ndarray:
    rgb = np.asarray(rgb, dtype=np.float64)
    linear = np.where(rgb <= 0.04045, rgb / 12.92, ((rgb + 0.055) / 1.055) ** 2.4)
    return linear @ np.array((0.2126, 0.7152, 0.0722))


def contrast(foreground: np.ndarray, background: np.ndarray) -> np.ndarray:
    a, b = luminance(foreground), luminance(background)
    return (np.maximum(a, b) + 0.05) / (np.minimum(a, b) + 0.05)


def rgb_image(path: Path) -> np.ndarray:
    with Image.open(path) as image:
        return np.asarray(image.convert("RGB"), dtype=np.float64) / 255.0


def classes(label: dict) -> str:
    value = label.get("className", label.get("classes", ""))
    return " ".join(value) if isinstance(value, list) else str(value)


def essential(label: dict) -> bool:
    if "essential" in label:
        return bool(label["essential"])
    name = classes(label).lower()
    text = label.get("text", "")
    return (any(part in name for part in ESSENTIAL_CLASSES)
            or name in ("status", "seed-count", "pause-hint")
            or text.startswith(("Семена ", "Удержи обе мышцы"))
            or "Касания " in text)


def box(label: dict, width: int, height: int) -> tuple[int, int, int, int]:
    x, y = float(label["x"]), float(label["y"])
    right, bottom = x + float(label["width"]), y + float(label["height"])
    return (max(0, int(np.floor(x))), max(0, int(np.floor(y))),
            min(width, int(np.ceil(right))), min(height, int(np.ceil(bottom))))


def measure_frame(before: Path, after: Path, stem: str, threshold: int) -> dict:
    sidecar = after / "contrast" / f"{stem}.json"
    metadata = json.loads(sidecar.read_text())
    normal = rgb_image(after / f"{stem}.png")
    background = rgb_image(after / "contrast" / f"{stem}.background.png")
    white_background = rgb_image(after / "contrast" / f"{stem}.white-background.png")
    mask_rgb = rgb_image(after / "contrast" / f"{stem}.mask.png")
    previous = rgb_image(before / f"{stem}.png")
    if any(normal.shape != image.shape for image in (background, white_background, mask_rgb, previous)):
        raise ValueError(f"Mismatched capture sizes for {stem}")
    height, width, _ = normal.shape
    # A white core must be white in all channels; colored scene fragments cannot qualify.
    mask = mask_rgb.min(axis=2) >= threshold / 255.0
    mask_byte = Image.fromarray((mask * 255).astype(np.uint8))
    # The ring is close enough to represent each glyph's surroundings, while the
    # inner exclusion removes antialiasing and the baseline text-shadow vicinity.
    dilated = np.asarray(mask_byte.filter(ImageFilter.MaxFilter(15))) != 0
    inner = np.asarray(mask_byte.filter(ImageFilter.MaxFilter(5))) != 0
    ring = dilated & ~inner
    labels = []
    for label in metadata["labels"]:
        if not label.get("text", "").strip():
            continue
        left, top, right, bottom = box(label, width, height)
        core = mask[top:bottom, left:right]
        required = essential(label)
        item = {"text": label["text"], "className": classes(label),
                "rect": [left, top, right, bottom], "essential": required,
                "corePixels": int(core.sum())}
        if not core.any():
            item.update(status="no-core-pixels", passed=not required)
            labels.append(item)
            continue
        color = np.asarray(label.get("color", PALETTE["paper"] + (1.0,)), dtype=np.float64)
        if len(color) == 3:
            color = np.append(color, 1.0)
        if len(color) != 4 or np.any(color < 0) or np.any(color > 1):
            raise ValueError(f"Expected 0..1 RGBA for {label['text']!r}")
        alpha = float(color[3]) * float(label.get("opacity", 1.0))
        if not 0 <= alpha <= 1:
            raise ValueError(f"Invalid effective opacity for {label['text']!r}: {alpha}")
        bg = background[top:bottom, left:right][core]
        ink = color[:3] * alpha + bg * (1.0 - alpha)
        ratios = contrast(ink, bg)
        white_bg = white_background[top:bottom, left:right][core]
        white_ink = color[:3] * alpha + white_bg * (1.0 - alpha)
        white_ratios = contrast(white_ink, white_bg)
        observed = contrast(normal[top:bottom, left:right][core], bg)
        family = min(PALETTE, key=lambda key: float(np.linalg.norm(color[:3] - PALETTE[key])))
        item.update(status="measured", color=color.tolist(), effectiveAlpha=alpha,
                    colorFamily=family, minimumContrast=float(ratios.min()),
                    fifthPercentileContrast=float(np.quantile(ratios, 0.05)),
                    worstWhiteContrast=float(white_ratios.min()),
                    brightestWhiteBackgroundLuminance=float(luminance(white_bg).max()),
                    observedCoreMinimumContrast=float(observed.min()),
                    observedCoreFifthPercentileContrast=float(np.quantile(observed, 0.05)),
                    brightestBackgroundLuminance=float(luminance(bg).max()),
                    passedActual=bool(ratios.min() >= 4.5),
                    passedWorstWhite=bool(white_ratios.min() >= 4.5),
                    passed=bool(ratios.min() >= 4.5 and white_ratios.min() >= 4.5))
        candidates = previous[top:bottom, left:right][ring[top:bottom, left:right]]
        if len(candidates):
            values = luminance(candidates)
            p95 = float(np.quantile(values, 0.95))
            candidate = candidates[int(np.argmin(np.abs(values - p95)))]
            previous_ink = color[:3] * alpha + candidate * (1.0 - alpha)
            item.update(beforeEstimatedContrast=float(contrast(previous_ink, candidate)),
                        beforeEstimatedBackgroundLuminance=p95,
                        beforeRingPixels=len(candidates))
        labels.append(item)
    required = [label for label in labels if label["essential"]]
    if not required:
        raise ValueError(f"No essential labels identified in {sidecar}; include className/classes")
    measured = [label for label in required if label.get("status") == "measured"]
    before_values = [label["beforeEstimatedContrast"] for label in measured
                     if "beforeEstimatedContrast" in label]
    return {"file": f"{stem}.png", "dimensions": [width, height], "labels": labels,
            "minimumEssentialContrast": min((label["minimumContrast"] for label in measured), default=0),
            "minimumEssentialWorstWhiteContrast": min((label["worstWhiteContrast"] for label in measured), default=0),
            "beforeEstimatedMinimumEssentialContrast": min(before_values, default=0),
            "passed": all(label.get("passed", False) for label in required),
            "scrimGuarantee": metadata.get("scrimGuarantee", metadata.get("scrim_guarantee"))}


def font(size: int) -> ImageFont.FreeTypeFont:
    for path in ("/usr/share/fonts/google-noto/NotoSans-Regular.ttf",
                 "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"):
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    return ImageFont.load_default(size=size)


def comparison(before: Path, after: Path, frames: list[dict], output: Path) -> None:
    image_width, image_height, header, row_caption = 720, 324, 52, 78
    sheet = Image.new("RGB", (image_width * 2, header + (image_height + row_caption) * len(frames)), "#102c24")
    draw = ImageDraw.Draw(sheet)
    draw.text((18, 12), "До (контраст оценочный)", font=font(24), fill="#eef2e2")
    draw.text((image_width + 18, 12), "После (парный замер)", font=font(24), fill="#eef2e2")
    for row, frame in enumerate(frames):
        filename = frame["file"]
        level = next((level for level in LEVELS if filename.startswith(level)), None)
        title = "Выбор комнаты" if "_00_selection" in filename else TITLES.get(level, filename)
        y = header + row * (image_height + row_caption)
        for col, folder in enumerate((before, after)):
            with Image.open(folder / filename) as image:
                image = image.convert("RGB")
                image.thumbnail((image_width, image_height), Image.Resampling.LANCZOS)
                sheet.paste(image, (col * image_width, y))
            value = frame["beforeEstimatedMinimumEssentialContrast"] if col == 0 else frame["minimumEssentialContrast"]
            prefix = "≈ " if col == 0 else "min "
            draw.text((col * image_width + 16, y + image_height + 8),
                      f"{title} · {prefix}{value:.2f}:1", font=font(21), fill="#eef2e2")
            note = "До: оценка по соседнему фону" if col == 0 else f"Белый фон за HUD: ≥ {frame['minimumEssentialWorstWhiteContrast']:.2f}:1"
            draw.text((col * image_width + 16, y + image_height + 39),
                      note, font=font(18), fill="#b9d9c9")
    sheet.save(output)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--before", type=Path, required=True, help="Baseline directory at the same resolution")
    parser.add_argument("--after", type=Path, required=True, help="Paired directory containing contrast/ sidecars")
    parser.add_argument("--output", type=Path, required=True, help="Output report directory")
    parser.add_argument("--threshold", type=int, default=245, help="White glyph core threshold, 0..255")
    parser.add_argument("--stems", nargs="+", help="Capture stems without .png; default: three starts plus selection when its sidecar exists")
    args = parser.parse_args()
    if not 1 <= args.threshold <= 255:
        parser.error("--threshold must be in 1..255")
    args.output.mkdir(parents=True, exist_ok=True)
    stems = args.stems or [f"{level}_01_start" for level in LEVELS]
    selection = "seed-hall_00_selection"
    if args.stems is None and (args.after / "contrast" / f"{selection}.json").exists():
        stems.append(selection)
    frames = [measure_frame(args.before, args.after, stem, args.threshold) for stem in stems]
    colors = {name: min((label["minimumContrast"] for frame in frames for label in frame["labels"]
                        if label.get("colorFamily") == name and label.get("essential")), default=None)
              for name in PALETTE}
    white_colors = {name: min((label["worstWhiteContrast"] for frame in frames for label in frame["labels"]
                              if label.get("colorFamily") == name and label.get("essential")), default=None)
                    for name in PALETTE}
    report = {
        "method": "WCAG 2.x relative luminance, linearized sRGB; resolved text color and effective opacity over hidden-label background at mask cores",
        "maskCoreThreshold": args.threshold, "requiredContrast": 4.5,
        "worstWhiteMethod": "Opaque white reference behind HUD scrims; all Labels hidden including their own backgrounds. Conservative full-white scene bound at each glyph core; both actual and white-bound ratios must be >=4.5",
        "beforeMethod": "Approximation only: same layout registration, 95th percentile nearby baseline background ring excluding a dilated paired glyph mask; no baseline hidden-label reference exists",
        "observedCoreNote": "Observed raster core ratios are supplementary; antialiasing and text shadows are excluded from normative WCAG foreground/background ratios",
        "minimumByColorFamily": colors, "minimumWorstWhiteByColorFamily": white_colors, "frames": frames,
        "passed": all(frame["passed"] for frame in frames),
    }
    (args.output / "contrast-report.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
    comparison(args.before, args.after, frames, args.output / "contrast-before-after.png")
    for frame in frames:
        print(f"{frame['file']}: before estimate {frame['beforeEstimatedMinimumEssentialContrast']:.2f}:1; "
              f"after min {frame['minimumEssentialContrast']:.2f}:1; white-bound {frame['minimumEssentialWorstWhiteContrast']:.2f}:1; {'PASS' if frame['passed'] else 'FAIL'}")
    print("Minimum by color:", json.dumps(colors, ensure_ascii=False))
    print("White-bound minimum by color:", json.dumps(white_colors, ensure_ascii=False))
    if not report["passed"]:
        failed = [{"file": frame["file"], "labels": [{"text": label["text"], "ratio": label.get("minimumContrast"), "worstWhiteRatio": label.get("worstWhiteContrast"),
                    "status": label["status"]} for label in frame["labels"] if label["essential"] and not label["passed"]]}
                  for frame in frames if not frame["passed"]]
        raise SystemExit("Text contrast below 4.5:1 or missing glyph cores: " + json.dumps(failed, ensure_ascii=False))


if __name__ == "__main__":
    main()
