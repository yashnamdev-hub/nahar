import requests
import json
import time

def test_extraction(test_name, category_name, schema_fields, document_text):
    print(f"\n======================================================================")
    print(f"TEST: {test_name} (Category: {category_name})")
    print(f"======================================================================")

    fields_schema_text = "\n".join([
        f"- FieldId: {f['id']}, FieldName: \"{f['name']}\", Label: \"{f['label']}\", DataType: \"{f['type']}\"" +
        (f", FormatRegex: \"{f['regex']}\"" if f.get('regex') else "") +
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
{document_text}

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
    try:
        resp = requests.post("http://localhost:11434/api/chat", json=payload, timeout=90)
        elapsed = time.time() - t0
        print(f"Response status: {resp.status_code} in {elapsed:.2f}s")
        if resp.status_code != 200:
            print("HTTP ERROR:", resp.text)
            return None

        content = resp.json().get("message", {}).get("content", "")
        # Try parsing JSON
        data = json.loads(content)
        print(f"Overall Confidence: {data.get('overallConfidence')}%")
        print(f"Summary: {data.get('summary')}")
        print("\nExtracted Fields:")
        
        extracted = data.get("extractedFields", [])
        extracted_map = {e.get("fieldId"): e for e in extracted if isinstance(e, dict)}
        
        # Check against schema
        populated = 0
        for sf in schema_fields:
            match = extracted_map.get(sf["id"])
            if not match:
                # Try matching by name
                for e in extracted:
                    if isinstance(e, dict) and e.get("fieldName", "").lower() == sf["name"].lower():
                        match = e
                        break
            
            val = match.get("value") if match else None
            conf = match.get("confidence") if match else 0
            val_type = type(val).__name__
            if val is not None and str(val).strip() != "":
                populated += 1
                status = f"FOUND: '{val}' (type: {val_type}, conf: {conf}%)"
            else:
                status = "NULL (Not Found)"
            print(f"  [{sf['id']}] {sf['label']} ({sf['name']}): {status}")
            
        print(f"\nResult: {populated}/{len(schema_fields)} fields populated.")
        return data
    except Exception as e:
        print(f"Exception during test: {e}")
        return None


# -----------------------------------------------------------------------------
# TEST CASES
# -----------------------------------------------------------------------------

# Case 1: Punjabi / Gurmukhi Birth Certificate
punjabi_birth_schema = [
    {"id": 20, "name": "RegistrationNumber", "label": "Registration Number", "type": "text", "required": True},
    {"id": 21, "name": "DateOfBirth", "label": "Date of Birth", "type": "date", "required": True},
    {"id": 22, "name": "ChildName", "label": "Child Name", "type": "text", "required": True},
    {"id": 23, "name": "FatherName", "label": "Father's Name", "type": "text", "required": True},
    {"id": 24, "name": "MotherName", "label": "Mother's Name", "type": "text", "required": True},
    {"id": 25, "name": "Gender", "label": "Gender", "type": "dropdown", "required": True},
    {"id": 26, "name": "PlaceOfBirth", "label": "Place of Birth", "type": "text", "required": False},
    {"id": 27, "name": "WardNumber", "label": "Ward Number", "type": "dropdown", "required": False},
]

punjabi_birth_text = """ਨਗਰ ਨਿਗਮ ਲੁਧਿਆਣਾ (MUNICIPAL CORPORATION LUDHIANA)
ਜਨਮ ਅਤੇ ਮੌਤ ਰਜਿਸਟ੍ਰੇਸ਼ਨ ਵਿਭਾਗ
ਜਨਮ ਸਰਟੀਫਿਕੇਟ (BIRTH CERTIFICATE)
(ਜਨਮ ਅਤੇ ਮੌਤ ਰਜਿਸਟ੍ਰੇਸ਼ਨ ਐਕਟ, 1969 ਦੀ ਧਾਰਾ 12/17 ਅਧੀਨ ਜਾਰੀ)

ਰਜਿਸਟ੍ਰੇਸ਼ਨ ਨੰਬਰ (Registration No.): LDH/B/2023/0048291
ਰਜਿਸਟ੍ਰੇਸ਼ਨ ਮਿਤੀ (Registration Date): 12-08-2023

ਬੱਚੇ ਦਾ ਨਾਮ (Name of Child): ਗੁਰਪ੍ਰੀਤ ਕੌਰ (Gurpreet Kaur)
ਲਿੰਗ (Gender): ਇਸਤਰੀ (Female)
ਜਨਮ ਮਿਤੀ (Date of Birth): 05-08-2023 (Five August Two Thousand Twenty-Three)
ਜਨਮ ਸਥਾਨ (Place of Birth): ਸਿਵਲ ਹਸਪਤਾਲ, ਲੁਧਿਆਣਾ (Civil Hospital, Ludhiana)
ਪਿਤਾ ਦਾ ਨਾਮ (Father's Name): ਜਸਵਿੰਦਰ ਸਿੰਘ (Jaswinder Singh)
ਮਾਤਾ ਦਾ ਨਾਮ (Mother's Name): ਮਨਜੀਤ ਕੌਰ (Manjeet Kaur)
ਵਾਰਡ ਨੰਬਰ (Ward No.): ਵਾਰਡ ਨੰਬਰ 22 (Ward 22)
ਸਥਾਈ ਪਤਾ (Permanent Address): ਮਕਾਨ ਨੰਬਰ 114, ਗੁਰੂ ਨਾਨਕ ਨਗਰ, ਲੁਧਿਆਣਾ
"""

# Case 2: Tender / Work Order (selection of agency style from demo)
tender_schema = [
    {"id": 30, "name": "TenderNumber", "label": "Tender / NIT Number", "type": "text", "required": True},
    {"id": 31, "name": "WorkName", "label": "Name of Work", "type": "text", "required": True},
    {"id": 32, "name": "EstimatedCost", "label": "Estimated Cost (INR)", "type": "decimal", "required": True},
    {"id": 33, "name": "AgencyName", "label": "Selected Agency / Contractor", "type": "text", "required": True},
    {"id": 34, "name": "WorkOrderDate", "label": "Date of Work Order", "type": "date", "required": True},
    {"id": 35, "name": "CompletionPeriod", "label": "Completion Period", "type": "text", "required": False},
    {"id": 36, "name": "Zone", "label": "Zone", "type": "dropdown", "required": False},
]

tender_text = """MUNICIPAL CORPORATION LUDHIANA
OPERATION & MAINTENANCE CELL
WORK ORDER / ALLOTMENT LETTER

No: MCL/O&M/2023/NIT-942                                   Dated: 18.11.2023

To,
M/s Green Valley Infra Projects Pvt. Ltd.
Plot No. 45, Focal Point, Ludhiana, Punjab.

Subject: Work Order for Selection of Agency providing Garden and Landscaping Maintenance Around Piers Of Flyover Southern Bypass, Zone-D, Ludhiana.

Reference: Your tender against NIT No. 18/MCL/2023-24 item no. 3.

Sir,
The competent authority of Municipal Corporation Ludhiana has approved your tender for the subject cited work at the estimated cost of Rs. 48,75,000/- (Rupees Forty-Eight Lakhs Seventy-Five Thousand Only).

1. Name of Work: Maintenance and retrofitting of vertical gardens around piers of flyover southern bypass.
2. Zone: Zone D.
3. Contract Amount: Rs. 48,75,000.00
4. Time Limit for Completion: 12 Months from the date of issuance of this letter.
5. Date of Agreement: 18-11-2023.

Executive Engineer
Municipal Corporation Ludhiana"""

# Case 3: Empty / No Text Test (Simulating failed OCR)
empty_schema = [
    {"id": 1, "name": "PropertyId", "label": "Property ID", "type": "text", "required": True},
    {"id": 2, "name": "OwnerName", "label": "Owner Name", "type": "text", "required": True},
]
empty_text = "No OCR text extracted from document."

print("Starting Qwen 2.5 3B Dedicated Metadata Extraction Tests...")
test_extraction("Punjabi Birth Certificate", "Birth Register", punjabi_birth_schema, punjabi_birth_text)
test_extraction("Tender / Work Order (MC Ludhiana)", "Tender Files", tender_schema, tender_text)
test_extraction("Empty OCR Text (Failure Mode)", "Property Tax", empty_schema, empty_text)

