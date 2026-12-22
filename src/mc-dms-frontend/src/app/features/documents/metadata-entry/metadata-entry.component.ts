import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule, ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterModule } from '@angular/router';
import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';
import { of, switchMap } from 'rxjs';
import { DocumentsService, DocumentSummary, DocumentMetadataField, DocumentMetadataValuePayload, MasterLookupOption, DocumentFilter } from '../documents.service';
import { AuthService } from '../../../core/services/auth.service';
import { UserRole } from '../../../core/models/user.model';
import { AlertService } from '../../../core/services/alert.service';
import { ExportService } from '../../../core/services/export.service';
import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';
import { FileSizePipe } from '../../../shared/pipes/file-size.pipe';
import { AppValidators } from '../../../shared/validators';
import { NoWhitespaceDirective, TrimOnBlurDirective, DisallowSpacesDirective } from '../../../shared/directives';

import { Dialog } from '@angular/cdk/dialog';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../viewer/document-viewer-dialog.component';

@Component({
  selector: 'app-metadata-entry',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, RouterModule, DateFormatPipe, FileSizePipe, NoWhitespaceDirective, TrimOnBlurDirective, DisallowSpacesDirective],
  templateUrl: './metadata-entry.component.html',
  styleUrls: ['./metadata-entry.component.scss'],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class MetadataEntryComponent implements OnInit, OnDestroy {
  // Queue signals
  pendingDocuments = signal<DocumentSummary[]>([]);
  loadingQueue = signal(false);
  searchTerm = signal('');

  // Pagination signals
  currentPage = signal<number>(1);
  pageSize = signal<number>(50);
  totalRecords = signal<number>(0);
  readonly totalPages = computed(() => {
    const total = this.totalRecords();
    const size = this.pageSize();
    return Math.max(1, Math.ceil(total / size));
  });
  readonly paginationStart = computed(() => {
    if (this.totalRecords() === 0) return 0;
    return (this.currentPage() - 1) * this.pageSize() + 1;
  });
  readonly paginationEnd = computed(() => {
    return Math.min(this.currentPage() * this.pageSize(), this.totalRecords());
  });

  // Current user & role scoping
  readonly currentUser = this.authService.currentUser;
  readonly isMaker = computed(() => {
    const role = this.currentUser()?.role;
    const roleLevel = this.currentUser()?.roleLevel;
    return (
      role === UserRole.AgencyMaker ||
      role === UserRole.DepartmentMaker ||
      role === UserRole.Operator ||
      roleLevel === 7 ||
      roleLevel === 4
    );
  });

  // Selected Document & Dynamic Fields signals
  selectedDoc = signal<DocumentSummary | null>(null);
  showWorkspaceModal = signal(false);
  loadingMetadata = signal(false);
  metadataFields = signal<DocumentMetadataField[]>([]);
  saving = signal(false);
  submittingQc = signal(false);
  extractingAi = signal(false);
  extractionConfidence = signal<number | null>(null);

  // Live Inspection / Document Preview signals (Side-by-side like Checker)
  loadingPreview = signal(false);
  previewError = signal<string | null>(null);
  previewType = signal<'pdf' | 'image' | 'text' | 'unsupported'>('unsupported');
  safePdfUrl = signal<SafeResourceUrl | null>(null);
  safeImageUrl = signal<SafeUrl | null>(null);
  textContent = signal<string | null>(null);
  zoomLevel = signal<number>(100);
  rotationAngle = signal<number>(0);
  private objectUrlToRevoke: string | null = null;

  // Master lookup signals (from master.SP_Form_Data)
  zones = signal<MasterLookupOption[]>([]);
  wards = signal<MasterLookupOption[]>([]);
  selectedZoneId = signal<number | null>(null);
  categories = signal<MasterLookupOption[]>([]);
  loadingCategories = signal(false);
  selectedCategoryId = signal<number | null>(null);
  isCategoryPreAssigned = signal<boolean>(false);
  subCategories = signal<MasterLookupOption[]>([]);
  loadingSubCategories = signal(false);
  selectedSubCategoryId = signal<number | null>(null);

  // Mandatory Classification Dropdowns (irrespective of Category/Sub-Category)
  readonly sectorOptions: string[] = Array.from({ length: 24 }, (_, i) => `R-${i + 1}`);
  readonly fileTypeOptions: string[] = [
    'Valuation Report',
    'Deed',
    'Conveyance',
    'Mortgage',
    'Letter of Administrator',
    'Certificates',
    'Agreement for Sale',
    'Possession Receipt',
    'Lease',
    'Probate Certificate',
    'Partition File',
    'Agreements',
    'Power of Attorney',
    'Letters',
  ];
  selectedSectorNo = signal<string>('');
  selectedDocumentFileType = signal<string>('');

  // Form
  metadataForm!: FormGroup;

  // Filtered queue
  readonly filteredDocuments = computed(() => {
    const term = this.searchTerm().toLowerCase().trim();
    const docs = this.pendingDocuments();
    if (!term) return docs;
    return docs.filter(
      (d) =>
        (d.fileNumber && d.fileNumber.toLowerCase().includes(term)) ||
        (d.title && d.title.toLowerCase().includes(term)) ||
        (d.categoryName && d.categoryName.toLowerCase().includes(term)) ||
        (d.filename && d.filename.toLowerCase().includes(term))
    );
  });

  readonly filteredWards = computed(() => this.wards());

  constructor(
    private readonly documentsService: DocumentsService,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly route: ActivatedRoute,
    private readonly router: Router,
    private readonly fb: FormBuilder,
    private readonly dialog: Dialog,
    private readonly sanitizer: DomSanitizer,
    private readonly exportService: ExportService
  ) {}

  ngOnInit(): void {
    this.initBaseForm();
    this.loadMasters();
    this.loadPendingQueue();

    // Check if a docId was passed in query params
    this.route.queryParams.subscribe((params) => {
      const docId = params['docId'];
      if (docId) {
        this.loadDocumentForEntry(docId);
      }
    });
  }

  ngOnDestroy(): void {
    this.cleanupPreview();
  }

  private initBaseForm(): void {
    this.metadataForm = this.fb.group({
      docTitle: ['', [AppValidators.requiredNoWhitespace(), Validators.maxLength(100)]],
      docTitlePa: ['', [Validators.maxLength(100)]],
      description: ['', [Validators.maxLength(500)]],
      tags: ['', [Validators.maxLength(200)]],
    });
  }

  loadPendingQueue(page?: number): void {
    if (page !== undefined && page > 0) {
      this.currentPage.set(page);
    }
    this.loadingQueue.set(true);
    const user = this.currentUser();
    const isMaker = this.isMaker();
    const filter: DocumentFilter = {
      page: this.currentPage(),
      pageSize: this.pageSize(),
      status: 'Pending Metadata',
    };
    if (isMaker && user?.id) {
      filter.uploadedBy = user.id;
    }

    this.documentsService.getDocuments(filter).subscribe({
      next: (res) => {
        const items = (res.items || []).filter(
          (d) =>
            (!d.digitizationStatus ||
              d.digitizationStatus === 'Pending Metadata' ||
              d.digitizationStatus === 'Pending' ||
              d.status?.toLowerCase().includes('pending')) &&
            (!isMaker || !user?.id || !d.uploadedBy || +d.uploadedBy === +user.id)
        );
        this.pendingDocuments.set(items);
        this.totalRecords.set(res.totalCount ?? items.length);
        this.loadingQueue.set(false);
      },
      error: () => {
        this.pendingDocuments.set([]);
        this.totalRecords.set(0);
        this.loadingQueue.set(false);
      },
    });
  }

  goToPage(page: number): void {
    if (page >= 1 && page <= this.totalPages() && page !== this.currentPage()) {
      this.loadPendingQueue(page);
    }
  }

  onPageSizeChange(newSize: number): void {
    const size = Number(newSize);
    if (size > 0 && size !== this.pageSize()) {
      this.pageSize.set(size);
      this.loadPendingQueue(1);
    }
  }

  loadDocumentForEntry(docId: string | number): void {
    this.loadingMetadata.set(true);
    this.documentsService.getDocument(docId.toString()).subscribe({
      next: (doc) => {
        const user = this.currentUser();
        const isMaker = this.isMaker();
        if (isMaker && user?.id && doc.uploadedBy && +doc.uploadedBy !== +user.id) {
          this.loadingMetadata.set(false);
          this.alertService.error('Access Denied', 'You can only enter or update metadata for documents uploaded by you.');
          return;
        }
        this.selectDocument(doc);
      },
      error: () => {
        this.loadingMetadata.set(false);
        this.alertService.error('Error', 'Failed to load document details.');
      },
    });
  }

  selectDocument(doc: DocumentSummary): void {
    const user = this.currentUser();
    const isMaker = this.isMaker();
    if (isMaker && user?.id && doc.uploadedBy && +doc.uploadedBy !== +user.id) {
      this.alertService.error('Access Denied', 'You can only enter or update metadata for documents uploaded by you.');
      return;
    }
    this.selectedDoc.set(doc);
    this.showWorkspaceModal.set(true);
    this.initBaseForm();
    this.metadataForm.patchValue({
      docTitle: doc.title || '',
      docTitlePa: '',
      description: '',
      tags: '',
    });

    const initialCatId = doc.categoryId ? Number(doc.categoryId) : null;
    this.selectedCategoryId.set(initialCatId);
    this.isCategoryPreAssigned.set(!!initialCatId);
    this.selectedSubCategoryId.set(null);
    this.selectedSectorNo.set('');
    this.selectedDocumentFileType.set('');

    // Load saved Sub-Category, Sector No., and File Type
    this.documentsService.getDocumentClassification(doc.id).subscribe({
      next: (cls) => {
        if (cls?.subCategoryId) this.selectedSubCategoryId.set(Number(cls.subCategoryId));
        if (cls?.sectorNo) this.selectedSectorNo.set(cls.sectorNo);
        if (cls?.documentFileType) this.selectedDocumentFileType.set(cls.documentFileType);
      },
      error: () => {},
    });

    // Fetch full document record for accurate DepartmentId and CategoryId
    this.documentsService.getDocument(doc.id).subscribe({
      next: (fullDoc: any) => {
        const deptId = fullDoc.departmentId || (doc as any).departmentId || undefined;
        const catId = fullDoc.categoryId ? Number(fullDoc.categoryId) : initialCatId;
        this.selectedCategoryId.set(catId);
        this.isCategoryPreAssigned.set(!!catId);
        if (fullDoc.title) this.metadataForm.patchValue({ docTitle: fullDoc.title });
        if (fullDoc.titlePa) this.metadataForm.patchValue({ docTitlePa: fullDoc.titlePa });
        if (fullDoc.description) this.metadataForm.patchValue({ description: fullDoc.description });
        if (fullDoc.tags) this.metadataForm.patchValue({ tags: fullDoc.tags });
        this.loadDepartmentCategories(deptId);
        if (catId) this.loadSubCategories(catId);
        this.loadDynamicMetadataDefinition(doc.id, catId);
      },
      error: () => {
        this.loadDepartmentCategories((doc as any).departmentId);
        if (initialCatId) this.loadSubCategories(initialCatId);
        this.loadDynamicMetadataDefinition(doc.id, initialCatId ?? undefined);
      },
    });

    this.loadInspectionPreview(doc.id, doc.filename);
  }

  closeWorkspace(): void {
    this.cleanupPreview();
    this.showWorkspaceModal.set(false);
    this.selectedDoc.set(null);
    this.metadataFields.set([]);
    this.selectedZoneId.set(null);
    this.selectedCategoryId.set(null);
    this.isCategoryPreAssigned.set(false);
    this.categories.set([]);
    this.subCategories.set([]);
    this.selectedSubCategoryId.set(null);
    this.selectedSectorNo.set('');
    this.selectedDocumentFileType.set('');
    this.initBaseForm();
    this.router.navigate([], { relativeTo: this.route, queryParams: {} });
  }

  clearSelection(): void {
    this.closeWorkspace();
  }

  private loadInspectionPreview(docId: string | number, filename?: string): void {
    this.cleanupPreview();
    this.loadingPreview.set(true);
    this.previewError.set(null);

    this.documentsService.getDocumentBlob(docId.toString()).subscribe({
      next: (blob) => {
        const mime = (blob.type || '').toLowerCase();
        const ext = (filename || '').split('.').pop()?.toLowerCase() || '';

        this.objectUrlToRevoke = window.URL.createObjectURL(blob);

        if (mime.includes('pdf') || ext === 'pdf') {
          this.previewType.set('pdf');
          this.safePdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrlToRevoke));
        } else if (mime.startsWith('image/') || ['png', 'jpg', 'jpeg', 'webp', 'bmp', 'tif', 'tiff'].includes(ext)) {
          this.previewType.set('image');
          this.safeImageUrl.set(this.sanitizer.bypassSecurityTrustUrl(this.objectUrlToRevoke));
        } else if (mime.startsWith('text/') || ext === 'txt') {
          this.previewType.set('text');
          blob.text().then((t) => this.textContent.set(t));
        } else {
          this.previewType.set('unsupported');
        }
        this.loadingPreview.set(false);
      },
      error: async (err) => {
        this.loadingPreview.set(false);
        let detail = 'Physical file not found on storage server for this document.';
        if (err?.error instanceof Blob) {
          try {
            const txt = await err.error.text();
            const parsed = JSON.parse(txt);
            detail = parsed.detail || parsed.title || detail;
          } catch {
            // fallback
          }
        } else if (err?.error?.detail) {
          detail = err.error.detail;
        } else if (err?.message) {
          detail = err.message;
        }
        this.previewError.set(detail);
      },
    });
  }

  private cleanupPreview(): void {
    if (this.objectUrlToRevoke) {
      window.URL.revokeObjectURL(this.objectUrlToRevoke);
      this.objectUrlToRevoke = null;
    }
    this.safePdfUrl.set(null);
    this.safeImageUrl.set(null);
    this.textContent.set(null);
    this.previewError.set(null);
    this.previewType.set('unsupported');
    this.zoomLevel.set(100);
    this.rotationAngle.set(0);
  }

  zoomIn(): void {
    this.zoomLevel.update((z) => Math.min(z + 25, 300));
  }

  zoomOut(): void {
    this.zoomLevel.update((z) => Math.max(z - 25, 50));
  }

  resetZoom(): void {
    this.zoomLevel.set(100);
    this.rotationAngle.set(0);
  }

  rotateRight(): void {
    this.rotationAngle.update((a) => (a + 90) % 360);
  }

  downloadCurrentDocument(): void {
    const doc = this.selectedDoc();
    if (!doc) return;
    this.documentsService.downloadDocument(doc.id, doc.filename);
  }

  private loadMasters(): void {
    this.documentsService.getZones().subscribe({
      next: (data) => this.zones.set(data || []),
      error: (err) => console.error('Failed to load zones from SP_Form_Data:', err),
    });

    this.documentsService.getWards().subscribe({
      next: (data) =>
        this.wards.set(
          (data || []).map((w) => ({
            ...w,
            name: this.exportService.normalizeBlockLabel(w.name),
          }))
        ),
      error: (err) => console.error('Failed to load wards from SP_Form_Data:', err),
    });
  }

  loadDepartmentCategories(departmentId?: number): void {
    this.loadingCategories.set(true);
    this.documentsService.getMasterCategories(departmentId).subscribe({
      next: (data) => {
        this.categories.set(data || []);
        this.loadingCategories.set(false);
      },
      error: (err) => {
        console.error('Failed to load categories:', err);
        this.categories.set([]);
        this.loadingCategories.set(false);
      },
    });
  }

  loadSubCategories(categoryId?: number | null): void {
    if (!categoryId) {
      this.subCategories.set([]);
      return;
    }
    this.loadingSubCategories.set(true);
    this.documentsService.getSubCategories(categoryId).subscribe({
      next: (data) => {
        this.subCategories.set(data || []);
        this.loadingSubCategories.set(false);
      },
      error: () => {
        this.subCategories.set([]);
        this.loadingSubCategories.set(false);
      },
    });
  }

  onSubCategoryChange(subCategoryIdVal: any): void {
    this.selectedSubCategoryId.set(subCategoryIdVal ? Number(subCategoryIdVal) : null);
  }

  onCategoryChange(categoryIdVal: any): void {
    const catId = categoryIdVal ? Number(categoryIdVal) : null;
    this.selectedCategoryId.set(catId);
    this.selectedSubCategoryId.set(null);
    this.loadSubCategories(catId);

    if (!this.selectedDoc()) return;
    const doc = this.selectedDoc()!;

    if (catId) {
      const chosenCat = this.categories().find((c) => c.id === catId);
      if (chosenCat) {
        doc.categoryName = chosenCat.name;
        doc.categoryId = chosenCat.id;
      }

      // Persist chosen category to document and document index
      const title = this.metadataForm.get('docTitle')?.value?.trim() || doc.title;
      const titlePa = this.metadataForm.get('docTitlePa')?.value?.trim();
      const description = this.metadataForm.get('description')?.value?.trim();
      const tags = this.metadataForm.get('tags')?.value?.trim();

      this.documentsService
        .updateMetadata(doc.id, {
          title,
          titlePa,
          description,
          categoryId: catId,
          tags,
        })
        .subscribe({
          error: (e) => console.warn('Category update notice:', e),
        });

      // Load dynamic fields for the newly selected category
      this.loadDynamicMetadataDefinition(doc.id, catId);
    } else {
      this.metadataFields.set([]);
      this.buildDynamicFormControls([]);
    }
  }

  private loadDynamicMetadataDefinition(docId: string | number, categoryId?: number | string | null): void {
    this.loadingMetadata.set(true);
    const catIdToUse = (categoryId !== null && categoryId !== undefined) ? categoryId : (this.selectedCategoryId() ?? undefined);
    this.documentsService.getMetadataDefinition(docId, catIdToUse ?? undefined).subscribe({
      next: (fields) => {
        const normalizedFields = (fields || []).map((f) => ({
          ...f,
          fieldLabel: this.exportService.normalizeBlockLabel(f.fieldLabel || '') || f.fieldLabel,
          placeholder: f.placeholder ? this.exportService.normalizeBlockLabel(f.placeholder) : f.placeholder,
        }));
        this.metadataFields.set(normalizedFields);
        this.buildDynamicFormControls(normalizedFields);
        this.loadingMetadata.set(false);
      },
      error: () => {
        this.metadataFields.set([]);
        this.loadingMetadata.set(false);
      },
    });
  }

  private buildDynamicFormControls(fields: DocumentMetadataField[]): void {
    this.selectedZoneId.set(null);

    // Remove any existing dynamic controls so no stale/invisible fields linger from previous documents
    const currentControlNames = Object.keys(this.metadataForm.controls);
    for (const name of currentControlNames) {
      if (name.startsWith('field_')) {
        this.metadataForm.removeControl(name);
      }
    }

    for (const field of fields) {
      const controlName = `field_${field.metadataFieldId}`;
      const validators = field.isRequired ? [AppValidators.requiredNoWhitespace()] : [];
      const maxLen = this.getFieldMaxLength(field);
      validators.push(Validators.maxLength(maxLen));

      if (this.isNoSpaceField(field)) {
        validators.push(AppValidators.noSpaces());
      }

      // Do not apply validation regex to dropdowns (Zone/Ward)
      if (field.validationRegex && !this.isZoneField(field) && !this.isWardField(field)) {
        try {
          validators.push(Validators.pattern(new RegExp(field.validationRegex)));
        } catch {}
      }

      let initialValue = field.currentValue || '';

      // Auto-match Zone value if existing
      if (this.isZoneField(field) && initialValue) {
        const matched = this.zones().find(
          (z) =>
            z.name.toLowerCase() === initialValue.toLowerCase() ||
            z.name.toLowerCase().endsWith(' ' + initialValue.toLowerCase()) ||
            z.id.toString() === initialValue
        );
        if (matched) {
          initialValue = matched.name;
          this.selectedZoneId.set(matched.id);
        }
      }

      // Auto-match Block value if existing (supports legacy "Ward" or new "Block")
      if (this.isWardField(field) && initialValue) {
        const normalizedInitial = this.exportService.normalizeBlockLabel(initialValue);
        const matched = this.wards().find(
          (w) =>
            w.name.toLowerCase() === initialValue.toLowerCase() ||
            w.name.toLowerCase() === normalizedInitial.toLowerCase() ||
            w.name.toLowerCase().endsWith(' ' + normalizedInitial.toLowerCase()) ||
            w.id.toString() === initialValue
        );
        if (matched) {
          initialValue = matched.name;
          if (matched.zoneId && !this.selectedZoneId()) {
            this.selectedZoneId.set(matched.zoneId);
          }
        } else {
          initialValue = normalizedInitial;
        }
      }

      if (this.metadataForm.contains(controlName)) {
        this.metadataForm.removeControl(controlName);
      }
      this.metadataForm.addControl(controlName, this.fb.control(initialValue, validators));
    }
  }

  getFieldMaxLength(field: DocumentMetadataField): number {
    if (field.maxLength && field.maxLength > 0) {
      return field.maxLength;
    }
    const name = ((field.fieldName || '') + ' ' + (field.fieldLabel || '')).toLowerCase();
    if (name.includes('name') || name.includes('owner')) return 50;
    if (name.includes('id') || name.includes('number') || name.includes('no') || name.includes('code') || name.includes('khata')) return 30;
    if (name.includes('locality') || name.includes('address') || name.includes('street') || name.includes('area')) return 100;
    if (field.dataType?.toLowerCase() === 'textarea') return 500;
    return 100;
  }

  isNoSpaceField(field: DocumentMetadataField): boolean {
    if (this.isZoneField(field) || this.isWardField(field)) {
      return false;
    }
    if (field.dataType?.toLowerCase() === 'select' || field.dataType?.toLowerCase() === 'textarea') {
      return false;
    }
    const name = ((field.fieldName || '') + ' ' + (field.fieldLabel || '')).toLowerCase();
    return (
      name.includes('phone') ||
      name.includes('mobile') ||
      name.includes('pin') ||
      name.includes('pincode') ||
      name.includes('pan') ||
      name.includes('aadhaar') ||
      name.includes('uid')
    );
  }

  isZoneField(field: DocumentMetadataField): boolean {
    const n = ((field.fieldName || '') + ' ' + (field.fieldLabel || '')).toLowerCase();
    return n.includes('zone');
  }

  isWardField(field: DocumentMetadataField): boolean {
    const n = ((field.fieldName || '') + ' ' + (field.fieldLabel || '')).toLowerCase();
    return n.includes('ward') || n.includes('block');
  }

  onZoneChange(field: DocumentMetadataField): void {
    const val = this.metadataForm.get(`field_${field.metadataFieldId}`)?.value;
    if (val) {
      const matchedZone = this.zones().find(
        (z) => z.name === val || z.name.toLowerCase() === val.toLowerCase() || z.id.toString() === val
      );
      this.selectedZoneId.set(matchedZone ? matchedZone.id : null);
    } else {
      this.selectedZoneId.set(null);
    }
  }

  onWardChange(field: DocumentMetadataField): void {
    const val = this.metadataForm.get(`field_${field.metadataFieldId}`)?.value;
    if (!val) return;
    const matchedWard = this.wards().find(
      (w) => w.name === val || w.name.toLowerCase() === val.toLowerCase() || w.id.toString() === val
    );
    if (matchedWard && matchedWard.zoneId) {
      this.selectedZoneId.set(matchedWard.zoneId);
      const zoneField = this.metadataFields().find((f) => this.isZoneField(f));
      if (zoneField) {
        const zoneControl = this.metadataForm.get(`field_${zoneField.metadataFieldId}`);
        const targetZone = this.zones().find((z) => z.id === matchedWard.zoneId);
        if (targetZone && zoneControl?.value !== targetZone.name) {
          zoneControl?.setValue(targetZone.name);
        }
      }
    }
  }

  getDynamicControl(fieldId: number) {
    return this.metadataForm.get(`field_${fieldId}`);
  }

  isDynamicFieldInvalid(fieldId: number): boolean {
    const control = this.getDynamicControl(fieldId);
    return !!(control && control.invalid && (control.touched || control.dirty));
  }

  autoExtractWithAi(): void {
    const doc = this.selectedDoc();
    if (!doc) return;

    this.extractingAi.set(true);
    const catId = this.selectedCategoryId() || (doc.categoryId ? Number(doc.categoryId) : undefined);
    this.documentsService.extractMetadataWithAi(doc.id, catId, false).subscribe({
      next: (res) => {
        this.extractingAi.set(false);
        this.extractionConfidence.set(res.overallConfidence);

        let populatedCount = 0;
        for (const field of res.fields || []) {
          const controlName = `field_${field.fieldId}`;
          const control = this.metadataForm.get(controlName);
          if (control && field.value) {
            control.setValue(field.value);
            control.markAsDirty();
            populatedCount++;
          }
        }

        if (populatedCount > 0) {
          this.alertService.success(
            'AI Extraction Complete',
            `Auto-extracted ${populatedCount} metadata fields from document (${Math.round(res.overallConfidence)}% confidence).`
          );
        } else {
          this.alertService.info(
            'Extraction Completed',
            'No matching field values could be extracted from the document.'
          );
        }
      },
      error: (err) => {
        this.extractingAi.set(false);
        this.alertService.error(
          'Extraction Failed',
          err?.error?.detail || err?.message || 'Failed to extract metadata with AI.'
        );
      },
    });
  }

  saveDraft(): void {
    if (!this.selectedDoc()) return;
    if (!this.selectedSectorNo() || !this.selectedDocumentFileType()) {
      this.alertService.error(
        'Mandatory Fields Required',
        'Please select both Sector No. and File Type before saving.'
      );
      return;
    }
    const docId = this.selectedDoc()!.id;
    this.saving.set(true);

    const values = this.extractDynamicValues();
    const title = this.metadataForm.get('docTitle')?.value?.trim() || this.selectedDoc()!.title;
    const titlePa = this.metadataForm.get('docTitlePa')?.value?.trim();
    const description = this.metadataForm.get('description')?.value?.trim();
    const tags = this.metadataForm.get('tags')?.value?.trim();

    const catId = this.selectedCategoryId() || (this.selectedDoc()?.categoryId ? Number(this.selectedDoc()!.categoryId) : undefined);

    this.documentsService.saveDynamicMetadata(docId, values).pipe(
      switchMap(() =>
        this.documentsService.saveDocumentClassification(docId, {
          subCategoryId: this.selectedSubCategoryId(),
          sectorNo: this.selectedSectorNo(),
          documentFileType: this.selectedDocumentFileType(),
        })
      ),
      switchMap(() =>
        (title || titlePa || description || tags || catId)
          ? this.documentsService.updateMetadata(docId, { title, titlePa, description, tags, categoryId: catId })
          : of(undefined)
      )
    ).subscribe({
      next: () => {
        this.saving.set(false);
        this.alertService.success('Draft Saved', 'Classification and metadata values saved successfully.');
      },
      error: (err) => {
        this.saving.set(false);
        const msg = err?.error?.detail || 'Failed to save metadata values.';
        this.alertService.error('Save Failed', msg);
      },
    });
  }

  submitToQc(): void {
    if (!this.selectedDoc()) return;

    const catId = this.selectedCategoryId() || (this.selectedDoc()?.categoryId ? Number(this.selectedDoc()!.categoryId) : null);
    if (!catId) {
      this.alertService.error('Category Required', 'Please select a Category before submitting this document to Agency Checker QC.');
      return;
    }

    if (!this.selectedSectorNo() || !this.selectedDocumentFileType()) {
      this.alertService.error(
        'Mandatory Fields Required',
        'Please select both Sector No. and File Type before submitting to QC.'
      );
      return;
    }

    if (this.metadataForm.invalid) {
      this.metadataForm.markAllAsTouched();

      const invalidFieldNames: string[] = [];
      if (this.metadataForm.get('docTitle')?.invalid) {
        invalidFieldNames.push('Document Title');
      }
      for (const field of this.metadataFields()) {
        const ctrl = this.getDynamicControl(field.metadataFieldId);
        if (ctrl && ctrl.invalid) {
          invalidFieldNames.push(field.fieldLabel || field.fieldName);
        }
      }

      const msg = invalidFieldNames.length > 0
        ? `Please check required or invalid fields: ${invalidFieldNames.join(', ')}.`
        : 'Please complete all mandatory metadata fields before submitting to QC.';

      this.alertService.error('Validation Error', msg);
      return;
    }

    const docId = this.selectedDoc()!.id;
    this.submittingQc.set(true);

    const values = this.extractDynamicValues();
    const title = this.metadataForm.get('docTitle')?.value?.trim() || this.selectedDoc()!.title;
    const titlePa = this.metadataForm.get('docTitlePa')?.value?.trim();
    const description = this.metadataForm.get('description')?.value?.trim();
    const tags = this.metadataForm.get('tags')?.value?.trim();

    // 1. Save dynamic category metadata values, 2. Save SubCategory/SectorNo/FileType, 3. Persist categoryId, 4. Submit to QC
    this.documentsService.saveDynamicMetadata(docId, values).pipe(
      switchMap(() =>
        this.documentsService.saveDocumentClassification(docId, {
          subCategoryId: this.selectedSubCategoryId(),
          sectorNo: this.selectedSectorNo(),
          documentFileType: this.selectedDocumentFileType(),
        })
      ),
      switchMap(() =>
        this.documentsService.updateMetadata(docId, { title, titlePa, description, tags, categoryId: catId })
      ),
      switchMap(() =>
        this.documentsService.submitToQc(docId, 'Metadata completed and submitted by Agency Maker')
      )
    ).subscribe({
      next: () => {
        this.submittingQc.set(false);
        this.alertService.success(
          'Submitted to QC',
          `Document #${this.selectedDoc()!.fileNumber || docId} has been submitted to Agency Checker QC!`
        );
        this.closeWorkspace();
        this.loadPendingQueue();
      },
      error: (err) => {
        this.submittingQc.set(false);
        const msg = err?.error?.detail || err?.error?.title || 'Failed to save metadata or submit to QC.';
        this.alertService.error('Submission Failed', msg);
      },
    });
  }

  private extractDynamicValues(): DocumentMetadataValuePayload[] {
    const values: DocumentMetadataValuePayload[] = [];
    for (const field of this.metadataFields()) {
      const val = this.metadataForm.get(`field_${field.metadataFieldId}`)?.value;
      values.push({
        fieldId: field.metadataFieldId,
        value: val !== undefined && val !== null ? val.toString().trim() : null,
      });
    }
    return values;
  }

  openPreview(doc: DocumentSummary): void {
    this.dialog.open<unknown, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: doc.id,
        documentTitle: doc.title,
        filename: doc.filename,
        fileExtension: doc.fileExtension,
        categoryName: doc.categoryName,
        status: doc.status || doc.digitizationStatus,
      },
      width: '90vw',
      maxWidth: '1200px',
      height: '90vh',
      panelClass: 'dms-dialog-panel',
    });
  }
}
