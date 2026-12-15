import fitz
import os

output_dir = r"C:\Users\Lenovo_Owner\Downloads\demo\test_ready"
os.makedirs(output_dir, exist_ok=True)

# -----------------------------------------------------------------------------
# Document 1: Property Tax Assessment (Category 1)
# -----------------------------------------------------------------------------
doc1 = fitz.open()
page1 = doc1.new_page(width=595, height=842)

content1 = """MUNICIPAL CORPORATION LUDHIANA
PROPERTY TAX ASSESSMENT BRANCH, ZONE-D
SARABHA NAGAR, LUDHIANA, PUNJAB

OFFICIAL ASSESSMENT ORDER & DEMAND NOTICE
(Under Section 90 of Punjab Municipal Corporation Act, 1976)

Assessment Year: 2024-2025
Order Reference No: MCL/PT/ZD/2024/88921
Issue Date: 15-06-2024

PROPERTY & ASSESSEE DETAILS:
-----------------------------------------------------------------
Property Unique ID        : PROP-LDH-2024-91823
Owner Name                 : S. Balwinder Singh
Father / Husband Name      : S. Amarjit Singh
House Number / Address     : House No. 148-C, Sarabha Nagar Extension
Locality                   : Sarabha Nagar
Ward Number                : Ward 42
Zone                       : Zone D
Mutation Number            : MUT/2024/771

ANNUAL VALUE & TAX CALCULATION:
-----------------------------------------------------------------
Property Category          : Residential (Self-Occupied)
Plot Area                  : 250 Sq. Yards
Covered Area               : 2200 Sq. Ft.
Calculated Rate per Sq. Ft : Rs. 8.40
Annual Tax Amount          : Rs. 18,500.00
Rebate Applicable (Early)  : Rs. 1,850.00 (10% rebate)
Net Payable Amount         : Rs. 16,650.00
Receipt Number (Advance)   : REC-LDH-2024-00918

Payment must be deposited online through the Ludhiana mSeva portal or at Zone-D Citizen Facilitation Center within 30 days of issuance.

Superintendent (Property Tax)
Municipal Corporation Ludhiana
Zone D Headquarters
"""
page1.insert_textbox(fitz.Rect(50, 50, 545, 792), content1, fontsize=10)
doc1.save(os.path.join(output_dir, "01_Property_Tax_Assessment_Order.pdf"))
doc1.close()
print("Created 01_Property_Tax_Assessment_Order.pdf")

# -----------------------------------------------------------------------------
# Document 2: Mutation Order (Category 3)
# -----------------------------------------------------------------------------
doc2 = fitz.open()
page2 = doc2.new_page(width=595, height=842)

content2 = """MUNICIPAL CORPORATION LUDHIANA
LAND & REVENUE DEPARTMENT
HEAD OFFICE: MATA RANI CHOWK, LUDHIANA

SANCTION ORDER FOR PROPERTY MUTATION
Sanction Case No: MUT-LDH-2024-1049
Date of Sanction: 12-05-2024

In exercise of the powers conferred under the Punjab Municipal Corporation Act, the mutation of ownership rights for the below-mentioned municipal property is hereby formally sanctioned and entered in municipal records:

1. Property Identification:
   - Municipal Property ID : PROP-LDH-2024-55410
   - Property Number       : Plot No. 89, Sector 32-A
   - Ward Number           : Ward 15
   - Zone                  : Zone A
   - Locality              : Chandigarh Road, Sector 32-A

2. Owner Details:
   - Name of New Owner     : Smt. Paramjit Kaur
   - Father/Husband Name   : Late S. Harbhajan Singh
   - Mode of Transfer      : Registered Sale Deed / Inheritance
   - Mutation Number       : MUT-LDH-2024-1049

This sanction is subject to compliance with municipal building bylaws and clear title confirmation.

Municipal Commissioner / Additional Commissioner
Municipal Corporation Ludhiana
"""
page2.insert_textbox(fitz.Rect(50, 50, 545, 792), content2, fontsize=10)
doc2.save(os.path.join(output_dir, "02_Mutation_Sanction_Order.pdf"))
doc2.close()
print("Created 02_Mutation_Sanction_Order.pdf")

# -----------------------------------------------------------------------------
# Document 3: Council Resolution / Official Letter (Category 130)
# -----------------------------------------------------------------------------
doc3 = fitz.open()
page3 = doc3.new_page(width=595, height=842)

content3 = """MUNICIPAL CORPORATION LUDHIANA
SECRETARIAT & GENERAL ADMINISTRATION BRANCH

OFFICIAL COUNCIL RESOLUTION & ADMINISTRATIVE APPROVAL
Resolution File No: MCL/ADMIN/CR-2024-118
Letter Number     : MCL/RES/2024/7742
Date of Resolution: 2024-07-14

To,
The Executive Engineer (Civil),
Operations & Maintenance Cell,
Municipal Corporation Ludhiana.

From:
Office of Joint Commissioner (Admin),
Municipal Corporation Ludhiana.

Subject: Final Pre-Approval and Administrative Sanction for Retrofitting of Leisure Valley - Zone D.

Resolution Summary:
The General House of Municipal Corporation Ludhiana, in its ordinary meeting held on 14th July 2024, has unanimously passed Resolution No. 118 approving the development and civil works for the Retrofitting and Modernization of Leisure Valley in Zone-D.

Key Directives:
1. All tendering procedures must adhere strictly to Punjab PWD Code.
2. Timeline for commencement: Within 21 days from issuance of this letter.
3. Budget allocation under Special Infrastructure Grant Scheme.

By Order of Commissioner,
Joint Commissioner
Municipal Corporation Ludhiana
"""
page3.insert_textbox(fitz.Rect(50, 50, 545, 792), content3, fontsize=10)
doc3.save(os.path.join(output_dir, "03_Council_Resolution_Letter.pdf"))
doc3.close()
print("Created 03_Council_Resolution_Letter.pdf")

# -----------------------------------------------------------------------------
# Document 4: Tender Work Order (Category 130/Tender)
# -----------------------------------------------------------------------------
doc4 = fitz.open()
page4 = doc4.new_page(width=595, height=842)

content4 = """MUNICIPAL CORPORATION LUDHIANA
CIVIL ENGINEERING WING (BRIDGES & ROADS)
ZONE-C CAMPUS, GILL ROAD, LUDHIANA

WORK ALLOTMENT ORDER
Work Order No : MCL/B&R/WO/2024-055
Letter Number : MCL/B&R/2024/9912
Agreement Date: 2024-03-25

To:
M/s Punjab Buildcon Infrastructure Ltd.,
Industrial Area B, Ludhiana.

From:
Superintending Engineer (Civil),
Municipal Corporation Ludhiana.

Subject: Work Order for Construction of Indoor Badminton Court & Renovation of Shastri Hall.

With reference to E-Tender Notice No. 24/MCL/2023-24, the competent authority has accepted your negotiated financial bid for the subject cited work at the contract value of Rs. 3,85,50,000/-.

Contract Summary:
1. Project Title       : Construction of Badminton Court and Renovation of Shastri Hall
2. Allotted Agency     : M/s Punjab Buildcon Infrastructure Ltd.
3. Contract Amount     : Rs. 3,85,50,000.00
4. Completion Period   : 9 Months
5. Zone                : Zone C

Superintending Engineer (Civil)
Municipal Corporation Ludhiana
"""
page4.insert_textbox(fitz.Rect(50, 50, 545, 792), content4, fontsize=10)
doc4.save(os.path.join(output_dir, "04_Badminton_Court_Work_Order.pdf"))
doc4.close()
print("Created 04_Badminton_Court_Work_Order.pdf")

print("\nAll 4 test documents successfully generated in:", output_dir)
