import os
import fitz
import json
import requests
import time

test_files = [
    {
        "filename": "01_Property_Tax_Assessment_Order.pdf",
        "category_id": 1,
        "category_name": "Property Tax Assessment Files",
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
    },
    {
        "filename": "04_Badminton_Court_Work_Order.pdf",
        "category_id": 130,
        "category_name": "Council Resolution / Work Order",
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

test_dir = r"C:\Users\Lenovo_Owner\Downloads\demo\test_ready"

for item in test_files:
    pdf_path = os.path.join(test_dir, item["filename"])
    doc = fitz.open(pdf_path)
    text = ""
    for page in doc:
        text += page.get_text() + "\n"
    
    print(f"\n======================================================================")
    print(f"DOCUMENT: {item['filename']} (Category: {item['category_name']})")
    print(f"======================================================================")
    
    fields_schema_text = "\n".join([
        f"- FieldId: {f['id']}, FieldName: \"{f['name']}\", Label: \"{f['label']}\", DataType: \"{f['type']}\"" +
        (" (MANDATORY)" if f.get('required') else "")
        for f in item["schema"]
    ])
    
    user_prompt = f"""TARGET FIELDS SCHEMA:
{fields_schema_text}

DOCUMENT TEXT:
{text.strip()}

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
    
    t0 = time.time()
    resp = requests.post("http://localhost:11434/api/chat", json=payload, timeout=90)
    dur = time.time() - t0
    
    if resp.status_code == 200:
        data = resp.json()
        content = data.get("message", {}).get("content", "")
        parsed = json.loads(content)
        print(f"Success in {dur:.2f}s | Overall Confidence: {parsed.get('overallConfidence')}%")
        print(f"Summary: {parsed.get('summary')}")
        extracted = {e.get("fieldId"): e for e in parsed.get("extractedFields", []) if isinstance(e, dict)}
        
        for sf in item["schema"]:
            match = extracted.get(sf["id"])
            if not match:
                for e in parsed.get("extractedFields", []):
                    if isinstance(e, dict) and e.get("fieldName", "").lower() == sf["name"].lower():
                        match = e
                        break
            val = match.get("value") if match else None
            conf = match.get("confidence") if match else 0
            print(f"  Field [{sf['id']}] {sf['label']}: '{val}' ({conf}%)")
    else:
        print(f"Failed with HTTP {resp.status_code}: {resp.text}")

