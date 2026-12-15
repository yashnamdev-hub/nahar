import os
import fitz
from PIL import Image
import io
from paddleocr import PaddleOCR
import requests
import json
import time

print("Initializing PaddleOCR for demo document test...")
ocr = PaddleOCR(use_angle_cls=True, lang='en')

pdf_path = r"C:\Users\Lenovo_Owner\Downloads\demo\selection of agency.pdf"
doc = fitz.open(pdf_path)
print(f"Opened {pdf_path}: {len(doc)} pages.")

# Render Page 0 as image at 200 DPI
page0 = doc[0]
pix = page0.get_pixmap(dpi=200)
img_bytes = pix.tobytes("png")
print(f"Rendered Page 0: {pix.width}x{pix.height}, {len(img_bytes)} bytes.")

# Run PaddleOCR
print("Running PaddleOCR on Page 0...")
t0 = time.time()
result = ocr.ocr(img_bytes, cls=True)
ocr_time = time.time() - t0
print(f"OCR finished in {ocr_time:.2f}s.")

extracted_lines = []
for line in result[0]:
    text = line[1][0]
    conf = line[1][1]
    extracted_lines.append(text)

page_ocr_text = "\n".join(extracted_lines)
print("\n--- OCR Text Sample (First 1000 chars) ---")
print(page_ocr_text[:1000])

# Define schema for Selection of Agency / Tender
schema_fields = [
    {"id": 1, "name": "WorkName", "label": "Name of Work / Project", "type": "text", "required": True},
    {"id": 2, "name": "TenderNumber", "label": "Tender / E-Tender Ref No", "type": "text", "required": False},
    {"id": 3, "name": "Department", "label": "Department / Issuing Authority", "type": "text", "required": True},
    {"id": 4, "name": "DocumentDate", "label": "Notice / Document Date", "type": "date", "required": False},
    {"id": 5, "name": "EstimatedCost", "label": "Estimated Cost", "type": "decimal", "required": False},
    {"id": 6, "name": "Zone", "label": "Zone", "type": "dropdown", "required": False},
]

fields_schema_text = "\n".join([
    f"- FieldId: {f['id']}, FieldName: \"{f['name']}\", Label: \"{f['label']}\", DataType: \"{f['type']}\"" +
    (" (MANDATORY)" if f.get('required') else "")
    for f in schema_fields
])

system_prompt = """You are a specialized Municipal Corporation document metadata extraction engine.
Your task is to extract ONLY the specific target fields requested according to the schema provided.
Rules:
1. Extract accurate values found in the document text (including English, Hindi, and Punjabi/Gurmukhi).
2. Clean and standardize:
   - Dates: YYYY-MM-DD or DD/MM/YYYY.
   - Numbers/Amounts: extract clean digits/amounts as strings.
   - Names: extract proper individual/organization names.
3. If a field is NOT present in the text, return null for that field's value. Do NOT hallucinate.
4. Provide a confidence score (0.0 to 100.0) for each field.
5. Return strictly valid JSON matching this schema:
{
  "overallConfidence": 90.0,
  "summary": "brief 1-sentence document summary",
  "extractedFields": [
    {
      "fieldId": 1,
      "fieldName": "exact field name",
      "value": "extracted value or null",
      "confidence": 95.0
    }
  ]
}"""

user_prompt = f"""TARGET FIELDS SCHEMA:
{fields_schema_text}

DOCUMENT TEXT:
{page_ocr_text}

Extract all schema fields and return the JSON object."""

payload = {
    "model": "qwen2.5:3b",
    "messages": [
        {"role": "system", "content": system_prompt},
        {"role": "user", "content": user_prompt}
    ],
    "format": "json",
    "stream": False,
    "options": {
        "temperature": 0.1
    }
}

print("\nSending OCR text to local Qwen 2.5 3B on Ollama...")
t1 = time.time()
resp = requests.post("http://localhost:11434/api/chat", json=payload, timeout=90)
qwen_time = time.time() - t1
print(f"Qwen extraction finished in {qwen_time:.2f}s.")

if resp.status_code == 200:
    content = resp.json().get("message", {}).get("content", "")
    data = json.loads(content)
    print("\n--- Extracted Metadata by Qwen 2.5 3B ---")
    print(f"Overall Confidence: {data.get('overallConfidence')}%")
    print(f"Summary: {data.get('summary')}")
    print("\nFields:")
    for f in data.get("extractedFields", []):
        print(f"  [{f.get('fieldId')}] {f.get('fieldName')}: '{f.get('value')}' (Confidence: {f.get('confidence')}%)")
else:
    print("Error:", resp.text)

