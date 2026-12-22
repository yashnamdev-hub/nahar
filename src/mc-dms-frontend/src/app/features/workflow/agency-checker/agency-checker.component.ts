import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule, ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';
import { Dialog } from '@angular/cdk/dialog';
import { ApiService } from '../../../core/services/api.service';
import { AlertService } from '../../../core/services/alert.service';
import { DocumentsService, DocumentMetadataField, DocumentSummary } from '../../documents/documents.service';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../../documents/viewer/document-viewer-dialog.component';
import { FileSizePipe } from '@shared/pipes/file-size.pipe';
import { environment } from '../../../../environments/environment';

export interface AgencyCheckerItem {
  documentId: number;
  title: string;
  filename: string;
  fileSizeBytes: number;
  mimeType: string;
  storagePath: string;
  batchId?: number;
  batchNumber?: string;
  departmentId: number;
  departmentName?: string;
  expectedPageCount: number;
  scannedPageCount: number;
  digitizationStatus: string;
  assignedCheckerId?: number;
  claimedAt?: string;
  scannedByUserId: number;
  scannedByUserName?: string;
  scannedAt: string;
  qcSubmittedAt?: string;
  qcSlaDeadline?: string;
  agingHours: number;
  isSlaBreached: boolean;
}

export interface PagedQueueResult {
  items: AgencyCheckerItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface AgencyMetrics {
  availableQueueCount: number;
  myBucketCount: number;
  approvedTodayCount: number;
  rejectedTodayCount: number;
}

@Component({
  selector: 'app-agency-checker',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, RouterModule, FileSizePipe],
  templateUrl: './agency-checker.component.html',
  styleUrls: ['./agency-checker.component.scss'],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class AgencyCheckerComponent implements OnInit, OnDestroy {
  readonly apiUrl = environment.apiUrl;
  activeTab = signal<'available' | 'bucket'>('available');
  loading = signal(false);
  claimingId = signal<number | null>(null);

  // Available Queue
  availableItems = signal<AgencyCheckerItem[]>([]);
  availableTotal = signal(0);
  availablePage = signal(1);
  availableSearch = signal('');
  pageSize = signal(15);
  readonly pageSizeOptions = [10, 15, 25, 50];
  readonly availableTotalPages = computed(() => Math.max(1, Math.ceil(this.availableTotal() / this.pageSize())));

  // Personal Bucket
  bucketItems = signal<AgencyCheckerItem[]>([]);
  bucketTotal = signal(0);
  bucketPage = signal(1);
  bucketSearch = signal('');
  readonly bucketTotalPages = computed(() => Math.max(1, Math.ceil(this.bucketTotal() / this.pageSize())));

  // Metrics KPI
  metrics = signal<AgencyMetrics>({
    availableQueueCount: 0,
    myBucketCount: 0,
    approvedTodayCount: 0,
    rejectedTodayCount: 0,
  });

  // Modal & Review state
  selectedDocument = signal<AgencyCheckerItem | null>(null);
  selectedDocSummary = signal<DocumentSummary | null>(null);
  showReviewModal = signal(false);
  reviewing = signal(false);

  // Live Inspection / Document Preview signals
  loadingPreview = signal(false);
  previewError = signal<string | null>(null);
  previewType = signal<'pdf' | 'image' | 'text' | 'unsupported'>('unsupported');
  safePdfUrl = signal<SafeResourceUrl | null>(null);
  safeImageUrl = signal<SafeUrl | null>(null);
  textContent = signal<string | null>(null);
  zoomLevel = signal<number>(100);
  rotationAngle = signal<number>(0);
  private objectUrlToRevoke: string | null = null;

  // Dynamic Metadata inspection signals
  loadingMetadata = signal(false);
  metadataFields = signal<DocumentMetadataField[]>([]);

  reviewForm!: FormGroup;

  rejectionCategories = [
    { value: 'blurry_image', label: 'Blurry / Unreadable Image' },
    { value: 'missing_pages', label: 'Missing Pages' },
    { value: 'cropped_content', label: 'Cropped Text / Margin Cut' },
    { value: 'incorrect_doc_type', label: 'Incorrect Document Type' },
    { value: 'metadata_mismatch', label: 'Metadata Mismatch / Incomplete' },
    { value: 'duplicate_scan', label: 'Duplicate Scan' },
    { value: 'other', label: 'Other Remark' },
  ];

  constructor(
    private readonly api: ApiService,
    private readonly documentsService: DocumentsService,
    private readonly sanitizer: DomSanitizer,
    private readonly alert: AlertService,
    private readonly fb: FormBuilder,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.initReviewForm();
    this.loadMetrics();
    this.loadAvailableQueue();
    this.loadMyBucket();
  }

  ngOnDestroy(): void {
    this.cleanupPreview();
  }

  initReviewForm(): void {
    this.reviewForm = this.fb.group({
      decision: ['approve', Validators.required],
      isLegible: [true],
      isPageCountMatched: [true],
      isMarginAligned: [true],
      isComplete: [true],
      rejectionCategory: [''],
      remarks: [''],
    });

    this.reviewForm.get('decision')?.valueChanges.subscribe((dec) => {
      const catControl = this.reviewForm.get('rejectionCategory');
      if (dec === 'reject') {
        catControl?.setValidators([Validators.required]);
      } else {
        catControl?.clearValidators();
      }
      catControl?.updateValueAndValidity();
    });
  }

  setTab(tab: 'available' | 'bucket'): void {
    this.activeTab.set(tab);
    if (tab === 'available') {
      this.loadAvailableQueue();
    } else {
      this.loadMyBucket();
    }
  }

  loadMetrics(): void {
    this.api.get<AgencyMetrics>('/api/v1/documents/agency-checker/metrics').subscribe({
      next: (m) => this.metrics.set(m),
      error: () => {},
    });
  }

  loadAvailableQueue(): void {
    this.loading.set(true);
    const params: Record<string, string | number> = {
      page: this.availablePage(),
      pageSize: this.pageSize(),
    };
    if (this.availableSearch()) {
      params['search'] = this.availableSearch();
    }

    this.api.get<PagedQueueResult>('/api/v1/documents/agency-checker/available', params).subscribe({
      next: (res) => {
        this.availableItems.set(res.items || []);
        this.availableTotal.set(res.totalCount || 0);
        this.loading.set(false);
      },
      error: (err) => {
        this.alert.error('Failed to load available queue: ' + (err.error?.detail || err.message));
        this.loading.set(false);
      },
    });
  }

  loadMyBucket(): void {
    this.loading.set(true);
    const params: Record<string, string | number> = {
      page: this.bucketPage(),
      pageSize: this.pageSize(),
    };
    if (this.bucketSearch()) {
      params['search'] = this.bucketSearch();
    }

    this.api.get<PagedQueueResult>('/api/v1/documents/agency-checker/my-bucket', params).subscribe({
      next: (res) => {
        this.bucketItems.set(res.items || []);
        this.bucketTotal.set(res.totalCount || 0);
        this.loading.set(false);
      },
      error: (err) => {
        this.alert.error('Failed to load personal bucket: ' + (err.error?.detail || err.message));
        this.loading.set(false);
      },
    });
  }

  goToAvailablePage(page: number): void {
    if (page < 1 || page > this.availableTotalPages() || page === this.availablePage()) return;
    this.availablePage.set(page);
    this.loadAvailableQueue();
  }

  goToBucketPage(page: number): void {
    if (page < 1 || page > this.bucketTotalPages() || page === this.bucketPage()) return;
    this.bucketPage.set(page);
    this.loadMyBucket();
  }

  onPageSizeChange(newSize: number, tab: 'available' | 'bucket'): void {
    const size = Number(newSize);
    if (!size || size === this.pageSize()) return;
    this.pageSize.set(size);
    if (tab === 'available') {
      this.availablePage.set(1);
      this.loadAvailableQueue();
    } else {
      this.bucketPage.set(1);
      this.loadMyBucket();
    }
  }

  // Atomic Pick/Claim Operation
  claimDocument(doc: AgencyCheckerItem): void {
    this.claimingId.set(doc.documentId);
    this.api.post(`/api/v1/documents/${doc.documentId}/claim`, {}).subscribe({
      next: () => {
        this.alert.success(`Document #${doc.documentId} claimed successfully into your bucket!`);
        this.claimingId.set(null);
        this.loadMetrics();
        this.loadAvailableQueue();
        this.loadMyBucket();
      },
      error: (err) => {
        this.claimingId.set(null);
        if (err.status === 409) {
          this.alert.error('This document has already been claimed by another checker.');
        } else {
          this.alert.error('Claim failed: ' + (err.error?.detail || 'Unable to pick document'));
        }
        this.loadAvailableQueue();
      },
    });
  }

  // Open Full-Featured Inspection Workspace
  openReviewModal(doc: AgencyCheckerItem): void {
    this.selectedDocument.set(doc);
    this.reviewForm.reset({
      decision: 'approve',
      isLegible: true,
      isPageCountMatched: doc.expectedPageCount === doc.scannedPageCount,
      isMarginAligned: true,
      isComplete: true,
      rejectionCategory: '',
      remarks: '',
    });

    this.showReviewModal.set(true);
    this.loadInspectionPreview(doc.documentId, doc.filename);
    this.loadInspectionMetadata(doc.documentId);
  }

  closeReviewModal(): void {
    this.showReviewModal.set(false);
    this.selectedDocument.set(null);
    this.selectedDocSummary.set(null);
    this.cleanupPreview();
    this.metadataFields.set([]);
  }

  private loadInspectionPreview(docId: number, filename?: string): void {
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
            // use fallback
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

  private loadInspectionMetadata(docId: number): void {
    this.loadingMetadata.set(true);
    this.metadataFields.set([]);

    // Fetch full document record for file number and category info
    this.documentsService.getDocument(docId.toString()).subscribe({
      next: (summary) => {
        this.selectedDocSummary.set(summary);
      },
      error: () => {},
    });

    // Fetch dynamic metadata definitions and values saved by Maker
    this.documentsService.getMetadataDefinition(docId).subscribe({
      next: (fields) => {
        this.metadataFields.set(fields || []);
        this.loadingMetadata.set(false);
      },
      error: () => {
        this.loadingMetadata.set(false);
      },
    });
  }

  // Zoom and Rotation controls for Image Inspection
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
    const doc = this.selectedDocument();
    if (doc) {
      this.documentsService.downloadDocument(doc.documentId.toString(), doc.filename);
    }
  }

  openStandaloneViewer(doc: AgencyCheckerItem): void {
    this.dialog.open<unknown, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: doc.documentId.toString(),
        documentTitle: doc.title || doc.filename,
        filename: doc.filename,
        categoryName: this.selectedDocSummary()?.categoryName || doc.departmentName,
        status: doc.digitizationStatus,
      },
      width: '95vw',
      maxWidth: '1300px',
      height: '92vh',
      panelClass: 'dms-dialog-panel',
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
    this.zoomLevel.set(100);
    this.rotationAngle.set(0);
  }

  submitReview(): void {
    if (this.reviewForm.invalid || !this.selectedDocument()) {
      this.reviewForm.markAllAsTouched();
      return;
    }

    const doc = this.selectedDocument()!;
    const val = this.reviewForm.value;

    this.reviewing.set(true);
    this.api.post(`/api/v1/documents/${doc.documentId}/agency-review`, val).subscribe({
      next: () => {
        const actionText = val.decision === 'reject' ? 'REVERTED' : val.decision.toUpperCase();
        this.alert.success(`Document #${doc.documentId} marked as ${actionText} successfully!`);
        this.reviewing.set(false);
        this.closeReviewModal();
        this.loadMetrics();
        this.loadMyBucket();
      },
      error: (err) => {
        this.alert.error('Review failed: ' + (err.error?.detail || err.message));
        this.reviewing.set(false);
      },
    });
  }
}
