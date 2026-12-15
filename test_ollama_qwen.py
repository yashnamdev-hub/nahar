import requests
import json
import time

system_prompt = """You are a specialized Municipal Corporation document metadata extraction engine.
Your task is to extract ONLY the specific target fields requested according to the schema provided.
Rules:
1. Extract accurate values found in the document text (including English, Hindi, and Punjabi/Gurmukhi).
2. Clean and standardize:
   - Dates: YYYY-MM-DD or DD/MM/YYYY.
   - Numbers/Amounts: extract clean digits/amounts.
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

user_prompt = """TARGET FIELDS SCHEMA:
- FieldId: 1, FieldName: "PropertyId", Label: "Property ID", DataType: "text" (MANDATORY)
- FieldId: 2, FieldName: "OwnerName", Label: "Owner Name", DataType: "text" (MANDATORY)
- FieldId: 4, FieldName: "HouseNumber", Label: "House Number", DataType: "text"
- FieldId: 5, FieldName: "WardNumber", Label: "Ward Number", DataType: "dropdown" (MANDATORY)
- FieldId: 6, FieldName: "Zone", Label: "Zone", DataType: "dropdown" (MANDATORY)
- FieldId: 8, FieldName: "AssessmentYear", Label: "Assessment Year", DataType: "year" (MANDATORY)
- FieldId: 10, FieldName: "TaxAmount", Label: "Tax Amount", DataType: "decimal"

DOCUMENT TEXT:
MUNICIPAL CORPORATION LUDHIANA
PROPERTY TAX ASSESSMENT ORDER
Assessment Year: 2023-2024
Property Unique ID: PROP-LDH-2023-88219
Owner Name: Shri Harpreet Singh
Father's Name: Sardar Gurmukh Singh
Address / House No: House No. 452-B, Model Town Ext.
Ward Number: Ward No. 34
Zone: Zone D
Calculated Annual Tax Amount: Rs. 14,500.00
Payment Status: Unpaid
Date of Assessment: 15/07/2023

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

print("Sending request to Ollama with model qwen2.5:3b...")
t0 = time.time()
try:
    resp = requests.post("http://localhost:11434/api/chat", json=payload, timeout=60)
    elapsed = time.time() - t0
    print(f"Status Code: {resp.status_code} in {elapsed:.2f}s")
    if resp.status_code == 200:
        data = resp.json()
        content = data.get("message", {}).get("content", "")
        print("Raw Content:")
        print(content)
        parsed = json.loads(content)
        print("\nParsed JSON successfully:")
        print(json.dumps(parsed, indent=2))
    else:
        print("Error response:", resp.text)
except Exception as e:
    print(f"Failed with exception: {e}")

