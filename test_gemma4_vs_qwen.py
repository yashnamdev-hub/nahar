import os
import fitz
import json
import requests
import time

test_files = [
    {
        "filename": "01_Property_Tax_Assessment_Order.pdf",
        "category_id": 1,
        "category_name": "Property Tax Assessment",
        "schema": [
            {"id": 1, "name": "PropertyId", "label": "Property ID", "type": "text", "required": True},
            {"id": 2, "name": "OwnerName", "label": "Owner Name", "type": "text", "required": True},
            {"id": 3, "name": "FatherHusbandName", "label": "Father/Husband Name", "type": "text", "required": False},
            {"id": 4, "name": "HouseNumber", "label": "House Number", "type": "text", "required": False},
            {"id": 5, "name": "WardNumber", "label": "Ward Number", "type": "dropdown", "required": True},
            {"id": 6, "name": "Zone", "label": "Zone", "type": "dropdown", "required": True},
            {"id": 7, "name": "Locality", "label": "Locality", "type": "text", "required": False},
            {"id": 8, "name": "AssessmentYear", "label": "Assessment Year", "type": "year", "required": True},
            {"id": 9, "name": "MutationNumber", "label": "Mutation Number", "type": "text", "required": False},
            {"id": 10, "name": "TaxAmount", "label": "Tax Amount", "type": "decimal", "required": False},
            {"id": 11, "name": "ReceiptNumber", "label": "Receipt Number", "type": "text", "required": False},
        ]
    },
    {
        "filename": "02_Mutation_Sanction_Order.pdf",
        "category_id": 3,
        "category_name": "Mutation Files",
        "schema": [
            {"id": 1, "name": "PropertyId", "label": "Property ID", "type": "text", "required": True},
            {"id": 2, "name": "OwnerName", "label": "Owner Name", "type": "text", "required": True},
            {"id": 3, "name": "FatherHusbandName", "label": "Father/Husband Name", "type": "text", "required": False},
            {"id": 9, "name": "MutationNumber", "label": "Mutation Number", "type": "text", "required": True},
            {"id": 5, "name": "WardNumber", "label": "Ward Number", "type": "dropdown", "required": True},
            {"id": 6, "name": "Zone", "label": "Zone", "type": "dropdown", "required": True},
            {"id": 14, "name": "PropertyNumber", "label": "Property Number", "type": "text", "required": False},
        ]
    },
    {
        "filename": "03_Council_Resolution_Letter.pdf",
        "category_id": 130,
        "category_name": "Council Resolution",
        "schema": [
            {"id": 73, "name": "LetterNumber", "label": "Letter Number", "type": "text", "required": True},
            {"id": 74, "name": "Subject", "label": "Subject", "type": "text", "required": True},
            {"id": 75, "name": "FromDepartment", "label": "From Department", "type": "text", "required": False},
            {"id": 76, "name": "ToDepartment", "label": "To Department", "type": "text", "required": False},
            {"id": 77, "name": "DocumentDate", "label": "Date", "type": "date", "required": True},
        ]
    }
]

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

def clean_json(text):
    t = text.strip()
    if t.startswith("```json"):
        t = t[7:]
    elif t.startswith("```"):
        t = t[3:]
    if t.endswith("```"):
        t = t[:-3]
    return t.strip()

def run_extraction_for_model(model_name, test_doc):
    fields_schema_text = "\n".join([
        f"- FieldId: {f['id']}, FieldName: \"{f['name']}\", Label: \"{f['label']}\", DataType: \"{f['type']}\"" +
        (" (MANDATORY)" if f.get('required') else "")
        for f in test_doc["schema"]
    ])

    user_prompt = f"""TARGET FIELDS SCHEMA:
{fields_schema_text}

DOCUMENT TEXT:
{test_doc['text']}

Extract all schema fields and return the JSON object."""

    payload = {
        "model": model_name,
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

    t0 = time.time()
    try:
        resp = requests.post("http://localhost:11434/api/chat", json=payload, timeout=120)
        dur = time.time() - t0
        if resp.status_code != 200:
            return {"status": "error", "error": resp.text, "duration": dur}

        raw = resp.json().get("message", {}).get("content", "")
        cleaned = clean_json(raw)
        parsed = json.loads(cleaned)

        extracted = {e.get("fieldId"): e for e in parsed.get("extractedFields", []) if isinstance(e, dict)}
        populated = 0
        field_results = []
        for sf in test_doc["schema"]:
            match = extracted.get(sf["id"])
            if not match:
                for e in parsed.get("extractedFields", []):
                    if isinstance(e, dict) and e.get("fieldName", "").lower() == sf["name"].lower():
                        match = e
                        break
            val = match.get("value") if match else None
            conf = match.get("confidence") if match else 0
            if val is not None and str(val).strip() != "" and str(val).lower() not in ("null", "none", "n/a"):
                populated += 1
            field_results.append({"label": sf["label"], "val": val, "conf": conf})

        return {
            "status": "ok",
            "duration": round(dur, 2),
            "populated": populated,
            "total": len(test_doc["schema"]),
            "confidence": parsed.get("overallConfidence", 0),
            "summary": parsed.get("summary", ""),
            "fields": field_results
        }
    except Exception as ex:
        return {"status": "exception", "error": str(ex), "duration": round(time.time() - t0, 2)}

# Load text for test files
test_dir = r"C:\Users\Lenovo_Owner\Downloads\demo\test_ready"
for doc_info in test_files:
    pdf_p = os.path.join(test_dir, doc_info["filename"])
    d = fitz.open(pdf_p)
    txt = ""
    for p in d:
        txt += p.get_text() + "\n"
    doc_info["text"] = txt.strip()

print("=" * 70)
print("HEAD-TO-HEAD BENCHMARK: Qwen 2.5 (3B) vs Gemma 4 (e2b)")
print("=" * 70)

models_to_test = ["qwen2.5:3b", "gemma4:e2b"]

for doc_info in test_files:
    print(f"\n>>> TESTING: {doc_info['filename']} ({doc_info['category_name']})")
    for m in models_to_test:
        print(f"--- Running {m} ---")
        res = run_extraction_for_model(m, doc_info)
        if res["status"] == "ok":
            print(f"  [RESULT] {m} => {res['populated']}/{res['total']} fields extracted in {res['duration']}s (Confidence: {res['confidence']}%)")
            for f in res["fields"][:4]: # print first 4 sample fields
                print(f"     * {f['label']}: '{f['val']}' ({f['conf']}%)")
        else:
            print(f"  [FAILED] {m} => {res.get('error')} in {res['duration']}s")

