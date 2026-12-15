"""
ocr_engine.py
Core OCR logic for MC Ludhiana multilingual document OCR.

Architecture per script type:
  - English / Hindi printed  -> PaddleOCR (PP-OCRv5 detection + recognition)
  - Gurmukhi Punjabi (any)   -> PaddleOCR for text region DETECTION only
                                + Tesseract LSTM (pan.traineddata) for CHARACTER RECOGNITION
  - Mixed                    -> PaddleOCR detection + script-aware recognition routing
"""

import io
import os
import unicodedata
from dataclasses import dataclass, field
from typing import Optional

import numpy as np
import pytesseract
from PIL import Image
from paddleocr import PaddleOCR
import fitz

# Configure Tesseract binary and tessdata paths
tesseract_bin = r"C:\Program Files\Tesseract-OCR\tesseract.exe"
if os.path.exists(tesseract_bin):
    pytesseract.pytesseract.tesseract_cmd = tesseract_bin

tessdata_path = r"D:\yash_atishay\MC_Ludhiana\src\MC.DMS.Api\tessdata"
if os.path.exists(tessdata_path):
    os.environ["TESSDATA_PREFIX"] = tessdata_path


# ---------------------------------------------------------------------------
# Script / language detection helpers
# ---------------------------------------------------------------------------

GURMUKHI_RANGE = ("\u0A00", "\u0A7F")
DEVANAGARI_RANGE = ("\u0900", "\u097F")


def _count_script_chars(text: str) -> tuple[int, int, int]:
    """Returns (gurmukhi_count, devanagari_count, latin_count) for text."""
    g = sum(1 for c in text if GURMUKHI_RANGE[0] <= c <= GURMUKHI_RANGE[1])
    d = sum(1 for c in text if DEVANAGARI_RANGE[0] <= c <= DEVANAGARI_RANGE[1])
    lat = sum(1 for c in text if c.isalpha() and c.isascii())
    return g, d, lat


def detect_language(text: str) -> str:
    """Detect dominant script(s) in extracted text."""
    if not text or not text.strip():
        return "Unknown"
    g, d, lat = _count_script_chars(text)
    langs = []
    if g > 0:
        langs.append("Punjabi")
    if d > 0:
        langs.append("Hindi")
    if lat > 0:
        langs.append("English")
    return ", ".join(langs) if langs else "Unknown"


def has_significant_gurmukhi(text: str) -> bool:
    """Returns True if the text contains meaningful Gurmukhi content."""
    g, d, lat = _count_script_chars(text)
    total = g + d + lat
    return total > 0 and (g / total) >= 0.2


# ---------------------------------------------------------------------------
# Image utilities
# ---------------------------------------------------------------------------

MAX_OCR_DIMENSION = 1920  # px — prevents large tensor allocation issues


def resize_if_needed(image: Image.Image) -> Image.Image:
    """Downscale image if its largest dimension exceeds MAX_OCR_DIMENSION."""
    w, h = image.size
    if w > MAX_OCR_DIMENSION or h > MAX_OCR_DIMENSION:
        scale = MAX_OCR_DIMENSION / max(w, h)
        new_size = (int(w * scale), int(h * scale))
        return image.resize(new_size, Image.LANCZOS)
    return image


def image_to_numpy(image: Image.Image) -> np.ndarray:
    """Convert PIL Image to RGB numpy array."""
    return np.array(image.convert("RGB"))


# ---------------------------------------------------------------------------
# Result data types
# ---------------------------------------------------------------------------

@dataclass
class TextRegion:
    text: str
    confidence: float
    x: int
    y: int
    width: int
    height: int
    is_handwritten: bool
    engine: str  # "PaddleOCR" or "Tesseract-pan"


@dataclass
class OcrEngineResult:
    full_text: str
    regions: list[TextRegion]
    overall_confidence: float
    detected_language: str
    engine_used: str
    duration_ms: int


# ---------------------------------------------------------------------------
# Tesseract helpers (for Gurmukhi recognition)
# ---------------------------------------------------------------------------

def _tesseract_on_region(region_image: Image.Image, lang: str = "pan+eng") -> tuple[str, float]:
    """
    Run Tesseract LSTM on a cropped region image.
    Returns (text, confidence).
    """
    try:
        config = "--oem 1 --psm 6"
        data = pytesseract.image_to_data(
            region_image,
            lang=lang,
            config=config,
            output_type=pytesseract.Output.DICT
        )
        words = []
        confidences = []
        for i, conf in enumerate(data["conf"]):
            word = data["text"][i].strip() if i < len(data["text"]) else ""
            if word:
                words.append(word)
                if isinstance(conf, (int, float)) and conf > 0:
                    confidences.append(conf / 100.0)

        text = " ".join(words).strip()
        avg_conf = sum(confidences) / len(confidences) if confidences else (0.70 if text else 0.0)

        if not text:
            text = pytesseract.image_to_string(region_image, lang=lang, config="--oem 1 --psm 11").strip()
            avg_conf = 0.65 if text else 0.0

        return text, avg_conf
    except Exception:
        return "", 0.0


# ---------------------------------------------------------------------------
# Core OCR engine
# ---------------------------------------------------------------------------

class MultilingualOcrEngine:
    """
    Multilingual OCR engine with per-script recognition routing.

    Detection:  PaddleOCR (PP-OCRv5 or available model)
    Recognition:
      - English / Hindi printed  -> PaddleOCR
      - Gurmukhi regions         -> Tesseract LSTM (pan+eng)
    """

    _instance: Optional["MultilingualOcrEngine"] = None

    def __init__(self):
        # PaddleOCR 3.x — CPU, angle classification enabled for rotated docs
        # lang='en' gives PP-OCRv5 English+Latin recognition pipeline
        # We use it for detection + English/Hindi recognition.
        # Gurmukhi text is re-run through Tesseract on the cropped region.
        self._ocr = PaddleOCR(
            use_angle_cls=True,
            lang="en",
        )

    @classmethod
    def get_instance(cls) -> "MultilingualOcrEngine":
        if cls._instance is None:
            cls._instance = cls()
        return cls._instance

    def run(self, image_bytes: bytes, filename: str, language_hint: str = "mixed") -> OcrEngineResult:
        """
        Main entry point. Accepts raw image or PDF bytes.
        Returns OcrEngineResult with full text, regions, and metadata.
        """
        if not image_bytes:
            return OcrEngineResult(
                full_text="", regions=[], overall_confidence=0.0,
                detected_language="Unknown", engine_used="None",
                duration_ms=0
            )

        if image_bytes.startswith(b"%PDF") or (filename and filename.lower().endswith(".pdf")):
            return self._run_pdf(image_bytes, filename, language_hint)
        else:
            return self._run_image(image_bytes, filename, language_hint)

    def _run_pdf(self, pdf_bytes: bytes, filename: str, language_hint: str = "mixed", max_pages: int = 5) -> OcrEngineResult:
        import time
        start = time.time()
        try:
            doc = fitz.open(stream=pdf_bytes, filetype="pdf")
            total_pages = len(doc)

            # 1. First, check if native digital text exists across the PDF
            digital_pages = []
            for page in doc:
                txt = page.get_text().strip()
                if txt:
                    digital_pages.append(txt)

            combined_digital = "\n\n".join(digital_pages).strip()
            if len(combined_digital) > 60:
                duration_ms = int((time.time() - start) * 1000)
                lang = detect_language(combined_digital)
                return OcrEngineResult(
                    full_text=combined_digital,
                    regions=[
                        TextRegion(
                            text=combined_digital,
                            confidence=0.95,
                            x=0, y=0, width=1000, height=1000,
                            is_handwritten=False,
                            engine="PyMuPDF-Digital"
                        )
                    ],
                    overall_confidence=0.95,
                    detected_language=lang,
                    engine_used="PyMuPDF-Native",
                    duration_ms=duration_ms
                )

            # 2. Scanned PDF: Render key pages (first 1 to max_pages) at 150 DPI and OCR
            pages_to_process = min(max_pages, total_pages)
            all_full_text = []
            all_regions = []
            page_confidences = []

            for page_idx in range(pages_to_process):
                page = doc[page_idx]
                pix = page.get_pixmap(dpi=150)
                page_img_bytes = pix.tobytes("png")
                page_result = self._run_image(page_img_bytes, f"page_{page_idx}.png", language_hint)
                if page_result.full_text.strip():
                    all_full_text.append(f"--- Page {page_idx + 1} ---\n" + page_result.full_text)
                    all_regions.extend(page_result.regions)
                    page_confidences.append(page_result.overall_confidence)

            duration_ms = int((time.time() - start) * 1000)
            combined_text = "\n\n".join(all_full_text).strip()
            avg_conf = sum(page_confidences) / len(page_confidences) if page_confidences else 0.0
            lang = detect_language(combined_text)

            return OcrEngineResult(
                full_text=combined_text,
                regions=all_regions,
                overall_confidence=round(avg_conf, 4),
                detected_language=lang,
                engine_used="PaddleOCR+PyMuPDF",
                duration_ms=duration_ms
            )
        except Exception as e:
            return OcrEngineResult(
                full_text="", regions=[], overall_confidence=0.0,
                detected_language="Unknown", engine_used="Error",
                duration_ms=int((time.time() - start) * 1000)
            )

    def _run_image(self, image_bytes: bytes, filename: str, language_hint: str = "mixed") -> OcrEngineResult:
        """
        Single image OCR logic.
        """
        import time
        start = time.time()

        # 1. Decode + resize
        try:
            image = Image.open(io.BytesIO(image_bytes)).convert("RGB")
        except Exception as e:
            return OcrEngineResult(
                full_text="", regions=[], overall_confidence=0.0,
                detected_language="Unknown", engine_used="None",
                duration_ms=0
            )

        image = resize_if_needed(image)
        img_array = image_to_numpy(image)

        # 2. PaddleOCR full run (detection + recognition) on the whole image
        paddle_result = self._ocr.ocr(img_array, cls=True)

        regions: list[TextRegion] = []
        full_text_lines: list[str] = []

        if paddle_result and paddle_result[0]:
            for line in paddle_result[0]:
                box, (text, confidence) = line
                confidence = float(confidence)

                # Compute bounding box from 4 polygon corners
                xs = [p[0] for p in box]
                ys = [p[1] for p in box]
                x, y = int(min(xs)), int(min(ys))
                w = int(max(xs) - min(xs))
                h = int(max(ys) - min(ys))

                # 3. Script detection & routing:
                # Always test crop with Tesseract pan+eng if language_hint is mixed/punjabi
                # or if PaddleOCR confidence is below 0.85
                is_mixed_or_punjabi = language_hint.lower() in ("punjabi", "pa", "gurmukhi", "mixed", "all", "")
                should_check_tesseract = is_mixed_or_punjabi or confidence < 0.85 or any(c > "\x7F" for c in text)

                if should_check_tesseract:
                    try:
                        padding = 6
                        crop_box = (
                            max(0, x - padding),
                            max(0, y - padding),
                            min(image.width, x + w + padding),
                            min(image.height, y + h + padding),
                        )
                        crop = image.crop(crop_box)
                        tess_text, tess_conf = _tesseract_on_region(crop, lang="pan+eng")

                        # Check if Tesseract extracted Gurmukhi script characters (\u0A00 - \u0A7F)
                        contains_gurmukhi = any("\u0A00" <= c <= "\u0A7F" for c in tess_text)
                        is_pure_punjabi = language_hint.lower() in ("punjabi", "pa", "gurmukhi")

                        # If Tesseract returned text AND (it has Gurmukhi script OR explicit Punjabi hint OR Tesseract has decent score OR PaddleOCR score < 0.85)
                        if tess_text.strip() and (contains_gurmukhi or is_pure_punjabi or tess_conf >= 0.25 or confidence < 0.85):
                            text = tess_text.strip()
                            confidence = tess_conf if tess_conf > 0 else confidence
                            engine = "Tesseract-pan"
                        else:
                            engine = "PaddleOCR"
                    except Exception:
                        engine = "PaddleOCR"
                else:
                    engine = "PaddleOCR"

                if text.strip():
                    full_text_lines.append(text.strip())
                    regions.append(TextRegion(
                        text=text.strip(),
                        confidence=round(confidence, 4),
                        x=x, y=y, width=w, height=h,
                        is_handwritten=confidence < 0.55,
                        engine=engine,
                    ))

        # 4. Safety Net: If no Gurmukhi script was found in region crops and language_hint is punjabi/mixed,
        # run full image Tesseract pan+eng to capture any un-segmented Gurmukhi text
        if not any("\u0A00" <= c <= "\u0A7F" for r in regions for c in r.text) and is_mixed_or_punjabi:
            try:
                full_tess_text, full_tess_conf = _tesseract_on_region(image, lang="pan+eng")
                if full_tess_text.strip() and any("\u0A00" <= c <= "\u0A7F" for c in full_tess_text):
                    full_text_lines.append(full_tess_text.strip())
                    regions.append(TextRegion(
                        text=full_tess_text.strip(),
                        confidence=round(full_tess_conf if full_tess_conf > 0 else 0.70, 4),
                        x=0, y=0, width=image.width, height=image.height,
                        is_handwritten=full_tess_conf < 0.55,
                        engine="Tesseract-pan"
                    ))
            except Exception:
                pass

        full_text = "\n".join(full_text_lines)

        # 4. Calculate weighted confidence
        if regions:
            total_weight = sum(max(1, len(r.text)) for r in regions)
            overall_confidence = sum(
                r.confidence * max(1, len(r.text)) for r in regions
            ) / total_weight
        else:
            overall_confidence = 0.0

        detected_language = detect_language(full_text)
        duration_ms = int((time.time() - start) * 1000)

        engine_names = set(r.engine for r in regions)
        engine_used = "+".join(sorted(engine_names)) if engine_names else "None"

        return OcrEngineResult(
            full_text=full_text,
            regions=regions,
            overall_confidence=round(overall_confidence, 4),
            detected_language=detected_language,
            engine_used=engine_used,
            duration_ms=duration_ms,
        )
