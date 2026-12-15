"""
test_ocr.py
Standalone test script — runs OCR on your actual Punjabi/Hindi/English document images.
Run this BEFORE setting up FastAPI.

Usage:
    python test_ocr.py --image path/to/your/document.jpg [--lang mixed]

Test images to prepare:
    Test 1: English printed municipal document
    Test 2: Hindi printed document
    Test 3: Punjabi/Gurmukhi printed document
    Test 4: Punjabi handwritten stamp paper / deed
    Test 5: Mixed Punjabi + Hindi + English document
    Test 6: Rotated / skewed document
"""

import argparse
import sys
import time
from pathlib import Path

from ocr_engine import MultilingualOcrEngine


def run_test(image_path: str, language_hint: str = "mixed"):
    path = Path(image_path)
    if not path.exists():
        print(f"[ERROR] File not found: {image_path}")
        sys.exit(1)

    print(f"\n{'='*60}")
    print(f"  MC Ludhiana OCR Test")
    print(f"  Image   : {path.name}")
    print(f"  LangHint: {language_hint}")
    print(f"{'='*60}")

    image_bytes = path.read_bytes()
    engine = MultilingualOcrEngine.get_instance()

    print("  Initializing OCR engine (first run downloads models)...")
    result = engine.run(image_bytes, path.name, language_hint)

    print(f"\n  ENGINE USED   : {result.engine_used}")
    print(f"  LANGUAGE(S)   : {result.detected_language}")
    print(f"  CONFIDENCE    : {result.overall_confidence * 100:.1f}%")
    print(f"  REGIONS FOUND : {len(result.regions)}")
    print(f"  DURATION      : {result.duration_ms}ms")
    print(f"\n--- EXTRACTED TEXT ({len(result.full_text)} chars) ---")
    print(result.full_text if result.full_text else "[NO TEXT EXTRACTED]")
    print(f"\n--- REGION BREAKDOWN ---")
    for i, region in enumerate(result.regions[:10], 1):  # show first 10
        print(f"  [{i:02d}] [{region.engine:15s}] conf={region.confidence:.2f} "
              f"{'[HW]' if region.is_handwritten else '    '} | {region.text[:60]}")
    if len(result.regions) > 10:
        print(f"  ... and {len(result.regions) - 10} more regions")
    print(f"{'='*60}\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="MC Ludhiana OCR test")
    parser.add_argument("--image", required=True, help="Path to image file")
    parser.add_argument("--lang", default="mixed",
                        choices=["mixed", "punjabi", "hindi", "english"],
                        help="Language hint")
    args = parser.parse_args()
    run_test(args.image, args.lang)
