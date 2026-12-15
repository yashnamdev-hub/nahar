"""
main.py
FastAPI OCR sidecar for MC Ludhiana DMS.
Called by .NET MC.DMS.Api after Python OCR is independently validated.

Start:
    uvicorn main:app --host 127.0.0.1 --port 8500

POST /ocr
  - file:          multipart image or PDF page image
  - language_hint: "mixed" | "punjabi" | "hindi" | "english"

Returns JSON: OcrPreviewResponseDto-compatible shape.
"""

import time
from typing import Optional
from fastapi import FastAPI, File, UploadFile, Form
from fastapi.responses import JSONResponse
from ocr_engine import MultilingualOcrEngine

app = FastAPI(
    title="MC Ludhiana OCR Service",
    description="Python PaddleOCR + Tesseract sidecar for multilingual Punjabi/Hindi/English OCR",
    version="1.0.0"
)


@app.on_event("startup")
async def startup():
    """Pre-warm OCR engine on startup so first request isn't slow."""
    MultilingualOcrEngine.get_instance()


@app.post("/ocr")
async def run_ocr(
    file: UploadFile = File(...),
    language_hint: Optional[str] = Form(default="mixed"),
):
    content = await file.read()
    if not content:
        return JSONResponse({"error": "Empty file received"}, status_code=400)

    try:
        engine = MultilingualOcrEngine.get_instance()
        hint = language_hint or "mixed"
        result = engine.run(content, file.filename or "document", hint)
    except Exception as e:
        import traceback
        traceback.print_exc()
        return JSONResponse({"error": f"OCR failed: {str(e)}"}, status_code=500)

    return {
        "extractedText": result.full_text,
        "ocrLanguage": result.detected_language,
        "ocrConfidence": result.overall_confidence,
        "regionCount": len(result.regions),
        "engineUsed": result.engine_used,
        "durationMs": result.duration_ms,
        "isHandwritten": sum(1 for r in result.regions if r.is_handwritten) > len(result.regions) * 0.5,
        "textRegions": [
            {
                "text": r.text,
                "confidence": r.confidence,
                "boundingBox": {"x": r.x, "y": r.y, "width": r.width, "height": r.height},
                "isHandwritten": r.is_handwritten,
                "engine": r.engine,
            }
            for r in result.regions
        ],
    }


@app.get("/health")
def health():
    return {"status": "ok", "service": "MC-Ludhiana-PaddleOCR"}
