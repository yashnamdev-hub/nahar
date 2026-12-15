import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { CommonModule } from '@angular/common';

import { Router, RouterModule } from '@angular/router';

import { FormsModule, ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';

import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';

import { debounceTime, distinctUntilChanged, switchMap, catchError, finalize, of, Subject, firstValueFrom } from 'rxjs';

import { FileUploadZoneComponent, UploadedFile } from '@shared/components';

import { FileSizePipe } from '@shared/pipes/file-size.pipe';

import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';

import { ApiService } from '../../../core/services/api.service';

import { AlertService } from '../../../core/services/alert.service';

import { AuthService } from '../../../core/services/auth.service';

import { DocumentIndexService, DocumentIndexRecord, DocumentIndexSuggestion, ExistingDocumentDetails } from '../../../core/services/document-index.service';

import { DocumentsService, DocumentSummary, DocumentFilter, BulkManifestItem, BulkManifestUploadStatusItem } from '../documents.service';

import { UserRole } from '../../../core/models/user.model';



export interface DropdownItem {

  id: number;

  name: string;

}



export interface BulkQueueItem {

  id: string;

  fileNumber: string;

  fileName?: string;

  file?: File;

  fileSize?: number;

  detectedPages?: number;

  docIndexId?: number;

  departmentId?: number;

  departmentName?: string;

  categoryId?: number;

  categoryName?: string;

  year?: number;

  isValidIndex: boolean;

  hasExistingDocument: boolean;

  existingDocId?: number;

  status: 'PENDING' | 'IN_PROGRESS' | 'SUCCESS' | 'FAILED' | 'UNMATCHED' | 'SKIPPED';

  errorMessage?: string;

  uploadedDocId?: number;

}



@Component({

  selector: 'app-upload-document',

  standalone: true,

  imports: [

    CommonModule,

    FormsModule,

    ReactiveFormsModule,

    RouterModule,

    FileUploadZoneComponent,

    FileSizePipe,

    DateFormatPipe,

  ],

  templateUrl: './upload-document.component.html',

  changeDetection: ChangeDetectionStrategy.Eager,

  styleUrls: ['./upload-document.component.scss'],

})

export class UploadDocumentComponent implements OnInit, OnDestroy {

  uploadForm!: FormGroup;

  selectedFiles = signal<UploadedFile[]>([]);

  submitting = signal(false);

  fileError = signal<string>('');



  // ─── Mode Switcher (Single vs Bulk Option C) ──────────────────

  uploadMode = signal<'single' | 'bulk'>('single');

  bulkSubMode = signal<'manifest' | 'direct'>('manifest');



  // ─── Bulk Batch Upload State ─────────────────────────────────

  manifestFile = signal<File | null>(null);

  manifestParsedItems = signal<BulkManifestItem[]>([]);

  isParsingManifest = signal(false);

  manifestParseError = signal<string | null>(null);



  selectedLocalFiles = signal<File[]>([]);

  isLoadingLocalFiles = signal(false);



  bulkQueue = signal<BulkQueueItem[]>([]);

  isQueueRunning = signal(false);

  isQueuePaused = signal(false);

  currentUploadingIndex = signal<number>(-1);



  // Queue Statistics Computeds

  readonly queueTotal = computed(() => this.bulkQueue().length);

  readonly queuePending = computed(() => this.bulkQueue().filter(i => i.status === 'PENDING').length);

  readonly queueInProgress = computed(() => this.bulkQueue().filter(i => i.status === 'IN_PROGRESS').length);

  readonly queueSuccess = computed(() => this.bulkQueue().filter(i => i.status === 'SUCCESS').length);

  readonly queueFailed = computed(() => this.bulkQueue().filter(i => i.status === 'FAILED').length);

  readonly queueSkipped = computed(() => this.bulkQueue().filter(i => i.status === 'SKIPPED').length);

  readonly queueUnmatched = computed(() => this.bulkQueue().filter(i => i.status === 'UNMATCHED').length);

  readonly queueReadyToUpload = computed(() => 

    this.bulkQueue().filter(i => (i.status === 'PENDING' || i.status === 'FAILED') && !!i.file && i.isValidIndex).length

  );

  readonly overallProgressPercent = computed(() => {

    const total = this.queueTotal();

    if (total === 0) return 0;

    const completed = this.queueSuccess() + this.queueFailed() + this.queueSkipped();

    return Math.round((completed / total) * 100);

  });



  // ─── Physical Document Index Table (Left Pane) Signals ───────────

  indexes = signal<DocumentIndexRecord[]>([]);

  loadingIndexes = signal(false);

  indexSearch = signal('');

  selectedDeptId = signal<number | null>(null);

  selectedCatId = signal<number | null>(null);

  indexPage = signal(1);

  indexPageSize = signal(10);

  indexTotalCount = signal(0);

  pendingUploadOnly = signal<boolean>(true);

  indexFromDate = signal<string>('');

  indexToDate = signal<string>('');

  readonly pageSizeOptions = [10, 20, 50];



  departments = signal<DropdownItem[]>([]);

  categories = signal<DropdownItem[]>([]);

  loadingCategories = signal(false);



  private readonly searchSubject = new Subject<string>();



  // Index table pagination computeds

  readonly indexTotalPages = computed(() => {

    return Math.max(1, Math.ceil(this.indexTotalCount() / this.indexPageSize()));

  });



  readonly indexStartRecord = computed(() => {

    if (this.indexTotalCount() === 0) return 0;

    return (this.indexPage() - 1) * this.indexPageSize() + 1;

  });



  readonly indexEndRecord = computed(() => {

    return Math.min(this.indexPage() * this.indexPageSize(), this.indexTotalCount());

  });



  readonly indexVisiblePages = computed(() => {

    const total = this.indexTotalPages();

    const current = this.indexPage();

    const pages: number[] = [];



    if (total <= 7) {

      for (let i = 1; i <= total; i++) pages.push(i);

    } else {

      let start = Math.max(1, current - 2);

      let end = Math.min(total, current + 2);



      if (current <= 3) {

        start = 1;

        end = 5;

      } else if (current >= total - 2) {

        start = total - 4;

        end = total;

      }



      for (let i = start; i <= end; i++) {

        pages.push(i);

      }

    }

    return pages;

  });



  // ─── Selected Physical Record & Existing Digital Document ────────

  selectedRecord = signal<DocumentIndexRecord | null>(null);

  existingDocument = signal<ExistingDocumentDetails | null>(null);

  checkingExistingDoc = signal(false);

  loadingPreview = signal<boolean>(false);

  previewError = signal<string | null>(null);

  previewType = signal<'pdf' | 'image' | 'unsupported'>('unsupported');

  safePdfUrl = signal<SafeResourceUrl | null>(null);

  safeImageUrl = signal<SafeUrl | null>(null);

  previewFullScreen = signal(false);

  private objectUrlToRevoke: string | null = null;



  // ─── Replacement Safety Workflow Signals ────────────────────────

  isReplaceMode = signal(false);

  showConfirmModal = signal(false);

  replacementNotes = signal('');



  // ─── Autocomplete Suggestions Fallback (Search by File #) ───────

  suggestions = signal<DocumentIndexSuggestion[]>([]);

  isSearchingSuggestions = signal(false);

  selectedSuggestion = signal<DocumentIndexSuggestion | null>(null);

  uploadSuccessInfo = signal<{ docId: number | null; fileNumber: string; isReplacement?: boolean; version?: number } | null>(null);



  // ─── Automatic Page Counting Signals ───────────────────────────

  detectedPageCount = signal<number | null>(null);

  isCountingPages = signal(false);



  // ─── User Role Scoping ──────────────────────────────────────────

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



  // ─── Recent Uploads Grid Signals & Canonical Pagination ─────────

  recentUploads = signal<DocumentSummary[]>([]);

  loadingRecent = signal(false);

  currentPage = signal(1);

  pageSize = signal(10);

  totalRecords = signal(0);



  readonly totalPages = computed(() => {

    return Math.max(1, Math.ceil(this.totalRecords() / this.pageSize()));

  });



  readonly startRecord = computed(() => {

    if (this.totalRecords() === 0) return 0;

    return (this.currentPage() - 1) * this.pageSize() + 1;

  });



  readonly endRecord = computed(() => {

    return Math.min(this.currentPage() * this.pageSize(), this.totalRecords());

  });



  readonly visiblePages = computed(() => {

    const total = this.totalPages();

    const current = this.currentPage();

    const pages: number[] = [];



    if (total <= 7) {

      for (let i = 1; i <= total; i++) pages.push(i);

    } else {

      let start = Math.max(1, current - 2);

      let end = Math.min(total, current + 2);



      if (current <= 3) {

        start = 1;

        end = 5;

      } else if (current >= total - 2) {

        start = total - 4;

        end = total;

      }



      for (let i = start; i <= end; i++) {

        pages.push(i);

      }

    }

    return pages;

  });



  readonly acceptedTypes = '.pdf,.jpg,.jpeg,.tiff,.tif';

  readonly maxFileSize = 2048 * 1024 * 1024; // 2 GB



  constructor(

    private readonly fb: FormBuilder,

    private readonly api: ApiService,

    private readonly alertService: AlertService,

    private readonly authService: AuthService,

    private readonly documentIndexService: DocumentIndexService,

    private readonly documentsService: DocumentsService,

    private readonly sanitizer: DomSanitizer,

    private readonly router: Router

  ) {}



  ngOnInit(): void {

    if (!this.authService.canCreateDocument()) {

      this.alertService.error('Access Denied: Document creation is restricted to Agency Maker and Super Admin roles only.');

      this.router.navigate(['/dashboard']);

      return;

    }

    this.initForm();

    this.initSearchDebounce();

    this.loadDropdowns();

    this.loadIndexes(1);

    this.loadRecentUploads(1);

  }



  ngOnDestroy(): void {

    this.cleanupPreview();

  }



  private initForm(): void {

    this.uploadForm = this.fb.group({

      fileNumber: ['', [Validators.required]],

    });



    this.uploadForm.get('fileNumber')?.valueChanges.pipe(

      debounceTime(300),

      distinctUntilChanged(),

      switchMap((term: string) => {

        if (!term || term.trim().length < 1) {

          this.suggestions.set([]);

          return of([]);

        }

        this.isSearchingSuggestions.set(true);

        return this.documentIndexService.getSuggestions(term.trim()).pipe(

          catchError(() => of([])),

          finalize(() => this.isSearchingSuggestions.set(false))

        );

      })

    ).subscribe((results) => {

      this.suggestions.set(results);

    });

  }



  private initSearchDebounce(): void {

    this.searchSubject.pipe(

      debounceTime(350),

      distinctUntilChanged()

    ).subscribe((term) => {

      this.indexSearch.set(term);

      this.loadIndexes(1);

    });

  }



  loadDropdowns(): void {

    this.api.get<any[]>('/api/v1/master/Department').subscribe({

      next: (data) => {

        if (Array.isArray(data)) {

          this.departments.set(

            data.map((d: any) => ({

              id: Number(d.id ?? d.iDepartmentId ?? d.Id),

              name: String(d.name ?? d.sDepartmentName ?? d.Name ?? ''),

            }))

          );

        }

      },

      error: () => this.departments.set([]),

    });



    this.loadCategories();

  }



  loadCategories(departmentId?: number): void {

    this.loadingCategories.set(true);

    const url = departmentId ? `/api/v1/master/Category?id=${departmentId}` : '/api/v1/master/Category';

    this.api.get<any[]>(url).subscribe({

      next: (data) => {

        if (Array.isArray(data)) {

          this.categories.set(

            data.map((c: any) => ({

              id: Number(c.id ?? c.iCategoryId ?? c.Id),

              name: String(c.name ?? c.sCategoryName ?? c.Name ?? ''),

            }))

          );

        } else {

          this.categories.set([]);

        }

        this.loadingCategories.set(false);

      },

      error: () => {

        this.categories.set([]);

        this.loadingCategories.set(false);

      },

    });

  }



  // ─── Indexes Table Operations ──────────────────────────────────────────────

  loadIndexes(page = this.indexPage()): void {

    this.loadingIndexes.set(true);

    this.indexPage.set(page);



    this.documentIndexService.getPaged({

      page,

      pageSize: this.indexPageSize(),

      search: this.indexSearch().trim() || undefined,

      departmentId: this.selectedDeptId() ?? undefined,

      categoryId: this.selectedCatId() ?? undefined,

      pendingUploadOnly: this.pendingUploadOnly() ? true : undefined,

      fromDate: this.indexFromDate() || undefined,

      toDate: this.indexToDate() || undefined,

    }).subscribe({

      next: (res) => {

        this.indexes.set(res.items || []);

        this.indexTotalCount.set(res.totalCount || (res.items ? res.items.length : 0));

        this.loadingIndexes.set(false);

      },

      error: (err) => {

        console.error('Failed to load document indexes:', err);

        this.indexes.set([]);

        this.indexTotalCount.set(0);

        this.loadingIndexes.set(false);

      },

    });

  }



  onIndexSearchInput(event: Event): void {

    const input = event.target as HTMLInputElement;

    this.searchSubject.next(input.value);

  }



  onClearSearch(): void {

    this.indexSearch.set('');

    this.loadIndexes(1);

  }



  onTogglePendingUploadOnly(event: Event): void {

    const input = event.target as HTMLInputElement;

    this.pendingUploadOnly.set(input.checked);

    this.loadIndexes(1);

  }



  onDeptFilterChange(event: Event): void {

    const target = event.target as HTMLSelectElement;

    const val = target.value ? Number(target.value) : null;

    this.selectedDeptId.set(val);

    this.selectedCatId.set(null);

    if (val) {

      this.loadCategories(val);

    } else {

      this.loadCategories();

    }

    this.loadIndexes(1);

  }



  onCatFilterChange(event: Event): void {

    const target = event.target as HTMLSelectElement;

    const val = target.value ? Number(target.value) : null;

    this.selectedCatId.set(val);

    this.loadIndexes(1);

  }



  onFromDateChange(event: Event): void {

    const input = event.target as HTMLInputElement;

    this.indexFromDate.set(input.value);

    this.loadIndexes(1);

  }



  onToDateChange(event: Event): void {

    const input = event.target as HTMLInputElement;

    this.indexToDate.set(input.value);

    this.loadIndexes(1);

  }



  setDatePreset(preset: 'today' | '7days' | '30days' | 'thisMonth' | 'all'): void {

    const today = new Date();

    const toDateStr = today.toISOString().split('T')[0];



    if (preset === 'today') {

      this.indexFromDate.set(toDateStr);

      this.indexToDate.set(toDateStr);

    } else if (preset === '7days') {

      const d = new Date();

      d.setDate(d.getDate() - 6);

      this.indexFromDate.set(d.toISOString().split('T')[0]);

      this.indexToDate.set(toDateStr);

    } else if (preset === '30days') {

      const d = new Date();

      d.setDate(d.getDate() - 29);

      this.indexFromDate.set(d.toISOString().split('T')[0]);

      this.indexToDate.set(toDateStr);

    } else if (preset === 'thisMonth') {

      const d = new Date(today.getFullYear(), today.getMonth(), 1);

      this.indexFromDate.set(d.toISOString().split('T')[0]);

      this.indexToDate.set(toDateStr);

    } else if (preset === 'all') {

      this.indexFromDate.set('');

      this.indexToDate.set('');

    }

    this.loadIndexes(1);

  }



  onResetFilters(): void {

    this.indexSearch.set('');

    this.selectedDeptId.set(null);

    this.selectedCatId.set(null);

    this.pendingUploadOnly.set(true);

    this.indexFromDate.set('');

    this.indexToDate.set('');

    this.loadCategories();

    this.loadIndexes(1);

  }



  onIndexPageChange(page: number): void {

    if (page >= 1 && page <= this.indexTotalPages() && page !== this.indexPage()) {

      this.loadIndexes(page);

    }

  }



  onIndexPageSizeChange(event: Event): void {

    const target = event.target as HTMLSelectElement;

    const size = Number(target.value) || 10;

    this.indexPageSize.set(size);

    this.loadIndexes(1);

  }



  // ─── Row Selection & Existing Document Detection ──────────────────────────

  selectIndexRecord(record: DocumentIndexRecord): void {

    this.selectedRecord.set(record);

    this.isReplaceMode.set(false);

    this.showConfirmModal.set(false);

    this.fileError.set('');

    this.uploadSuccessInfo.set(null);

    this.selectedFiles.set([]);

    this.detectedPageCount.set(null);



    this.uploadForm.patchValue({ fileNumber: record.fileNumber }, { emitEvent: false });

    this.selectedSuggestion.set({

      docIndexId: record.docIndexId,

      fileNumber: record.fileNumber,

      fileName: record.fileName,

      year: record.year,

      departmentId: record.departmentId,

      departmentName: record.departmentName,

      categoryId: record.categoryId,

      categoryName: record.categoryName,

      docReceivedDate: record.docReceivedDate,

    });

    this.suggestions.set([]);



    // Check if a digital document already exists for this index

    this.checkingExistingDoc.set(true);

    this.documentIndexService.getDocumentByIndexId(record.docIndexId).subscribe({

      next: (res) => {

        this.checkingExistingDoc.set(false);

        if (res.hasDocument && res.document) {

          this.existingDocument.set(res.document);

          this.loadExistingDocPreview(

            res.document.id,

            res.document.filename,

            res.document.fileExtension,

            res.document.mimeType

          );

        } else {

          this.existingDocument.set(null);

          this.cleanupPreview();

        }

        setTimeout(() => {

          const uploadPane = document.getElementById('upload-workspace-pane');

          if (uploadPane) {

            uploadPane.scrollIntoView({ behavior: 'smooth', block: 'start' });

          }

        }, 150);

      },

      error: (err) => {

        console.warn('Could not inspect existing document for index:', err);

        this.checkingExistingDoc.set(false);

        this.existingDocument.set(null);

        this.cleanupPreview();

      },

    });

  }



  clearSelectedRecord(): void {

    this.selectedRecord.set(null);

    this.existingDocument.set(null);

    this.cleanupPreview();

    this.isReplaceMode.set(false);

    this.showConfirmModal.set(false);

    this.resetUploadState();

  }



  selectSuggestion(item: DocumentIndexSuggestion): void {

    // If the suggestion matches an index in the table, select that record

    const match = this.indexes().find((idx) => idx.docIndexId === item.docIndexId || idx.fileNumber === item.fileNumber);

    if (match) {

      this.selectIndexRecord(match);

    } else {

      this.selectedSuggestion.set(item);

      this.uploadForm.patchValue({ fileNumber: item.fileNumber }, { emitEvent: false });

      this.suggestions.set([]);

      this.selectedRecord.set({

        docIndexId: item.docIndexId,

        fileNumber: item.fileNumber,

        fileName: item.fileName,

        year: item.year,

        docReceivedDate: item.docReceivedDate,

        docReturnDate: null,

        departmentId: item.departmentId,

        departmentName: item.departmentName,

        categoryId: item.categoryId,

        categoryName: item.categoryName,

        isActive: true,

        createdBy: 0,

        createdByName: null,

        createdDate: item.docReceivedDate,

        updatedDate: item.docReceivedDate,

        totalCount: 0,

      });



      this.checkingExistingDoc.set(true);

      this.documentIndexService.getDocumentByIndexId(item.docIndexId).subscribe({

        next: (res) => {

          this.checkingExistingDoc.set(false);

          if (res.hasDocument && res.document) {

            this.existingDocument.set(res.document);

            this.loadExistingDocPreview(

              res.document.id,

              res.document.filename,

              res.document.fileExtension,

              res.document.mimeType

            );

          } else {

            this.existingDocument.set(null);

            this.cleanupPreview();

          }

        },

        error: () => {

          this.checkingExistingDoc.set(false);

          this.existingDocument.set(null);

          this.cleanupPreview();

        },

      });

    }

  }



  // ─── Replacement Flow Methods ──────────────────────────────────────────────

  onStartReplace(): void {

    this.isReplaceMode.set(true);

    this.selectedFiles.set([]);

    this.detectedPageCount.set(null);

    this.fileError.set('');

  }



  onCancelReplace(): void {

    this.isReplaceMode.set(false);

    this.selectedFiles.set([]);

    this.detectedPageCount.set(null);

    this.fileError.set('');

  }



  openConfirmModal(): void {

    if (this.selectedFiles().length === 0) {

      this.fileError.set('Please select a replacement file before proceeding.');

      return;

    }

    this.showConfirmModal.set(true);

  }



  closeConfirmModal(): void {

    this.showConfirmModal.set(false);

  }



  onConfirmReplacement(): void {

    const sel = this.selectedRecord();

    const files = this.selectedFiles();

    if (!sel || files.length === 0) return;



    this.submitting.set(true);

    this.showConfirmModal.set(false);



    const formData = new FormData();

    formData.append('file', files[0].file, files[0].name);

    formData.append('fileNumber', sel.fileNumber);

    const pageCount = this.detectedPageCount() ?? 1;

    formData.append('totalPages', pageCount.toString());

    formData.append('processedPages', pageCount.toString());

    if (sel.fileName) formData.append('title', sel.fileName);

    if (sel.categoryId) formData.append('categoryId', sel.categoryId.toString());

    if (sel.departmentId) formData.append('departmentId', sel.departmentId.toString());

    if (this.replacementNotes()) formData.append('changeNotes', this.replacementNotes().trim());



    this.documentIndexService.replaceDocumentByIndexId(sel.docIndexId, formData).subscribe({

      next: (res) => {

        this.submitting.set(false);

        const docId = res?.documentId || (res?.id ? parseInt(res.id, 10) : null);

        const prevVer = this.existingDocument()?.version ?? 1;

        const newVer = prevVer + 1;



        this.uploadSuccessInfo.set({

          docId,

          fileNumber: sel.fileNumber,

          isReplacement: true,

          version: newVer,

        });



        this.alertService.success(

          'Document Replaced',

          `File #${sel.fileNumber} successfully upgraded to Version ${newVer}! Previous scan is preserved in history.`

        );



        this.isReplaceMode.set(false);

        this.selectedFiles.set([]);

        this.detectedPageCount.set(null);

        this.replacementNotes.set('');



        // Re-fetch existing document details to show updated version and preview

        this.selectIndexRecord(sel);

        this.loadRecentUploads();

      },

      error: (err) => {

        this.submitting.set(false);

        const detail = err?.error?.detail || err?.error?.title || 'Replacement upload failed.';

        this.fileError.set(detail);

        this.alertService.error('Replacement Failed', detail);

      },

    });

  }



  // ─── Preview Fullscreen & Format Helpers ────────────────────────────────────

  toggleFullScreenPreview(): void {

    this.previewFullScreen.update((v) => !v);

  }



  private cleanupPreview(): void {

    if (this.objectUrlToRevoke) {

      window.URL.revokeObjectURL(this.objectUrlToRevoke);

      this.objectUrlToRevoke = null;

    }

    this.safePdfUrl.set(null);

    this.safeImageUrl.set(null);

    this.previewType.set('unsupported');

    this.previewError.set(null);

    this.loadingPreview.set(false);

  }



  private loadExistingDocPreview(

    docId: number,

    filename?: string,

    fileExtension?: string,

    mimeType?: string

  ): void {

    this.cleanupPreview();

    this.loadingPreview.set(true);

    this.previewError.set(null);



    this.documentsService.getDocumentBlob(docId.toString(), 'view').subscribe({

      next: (blob) => {

        const mime = (blob.type || mimeType || '').toLowerCase();

        const ext = (fileExtension || filename || '')

          .replace(/^\./, '')

          .split('.')

          .pop()

          ?.toLowerCase() || '';



        this.objectUrlToRevoke = window.URL.createObjectURL(blob);



        if (mime.includes('pdf') || ext === 'pdf') {

          this.previewType.set('pdf');

          this.safePdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(this.objectUrlToRevoke));

        } else if (

          mime.startsWith('image/') ||

          ['png', 'jpg', 'jpeg', 'webp', 'bmp', 'tif', 'tiff'].includes(ext)

        ) {

          this.previewType.set('image');

          this.safeImageUrl.set(this.sanitizer.bypassSecurityTrustUrl(this.objectUrlToRevoke));

        } else {

          this.previewType.set('unsupported');

        }

        this.loadingPreview.set(false);

      },

      error: async (err) => {

        this.loadingPreview.set(false);

        let detail = 'Physical file not found on storage server or access denied.';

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



  downloadExistingDoc(docId: number, filename?: string, fileExtension?: string): void {

    let name = filename || 'document';

    if (fileExtension && !name.toLowerCase().endsWith(fileExtension.toLowerCase())) {

      name += fileExtension.startsWith('.') ? fileExtension : `.${fileExtension}`;

    }

    this.documentsService.downloadDocument(docId.toString(), name);

  }



  isPdf(filename: string): boolean {

    return filename?.toLowerCase().endsWith('.pdf');

  }



  isTiff(filename: string): boolean {

    const f = filename?.toLowerCase() ?? '';

    return f.endsWith('.tif') || f.endsWith('.tiff');

  }



  isImage(filename: string): boolean {

    const f = filename?.toLowerCase() ?? '';

    return f.endsWith('.jpg') || f.endsWith('.jpeg') || f.endsWith('.png');

  }



  // ─── File Upload & Standard Submission Flow ────────────────────────────────

  async onFilesSelected(files: UploadedFile[]): Promise<void> {

    this.fileError.set('');

    this.detectedPageCount.set(null);



    const allowedExtensions = ['pdf', 'jpg', 'jpeg', 'tiff', 'tif'];

    const validFiles: UploadedFile[] = [];



    for (const f of files) {

      const ext = this.getExtension(f.name);

      if (!allowedExtensions.includes(ext)) {

        const msg = `File "${f.name}" format is not allowed. Only PDF, JPG, JPEG, and TIFF files are accepted.`;

        this.fileError.set(msg);

        this.alertService.error('Format Not Allowed', msg);

        continue;

      }

      if (f.size > this.maxFileSize) {

        const msg = `File "${f.name}" exceeds maximum size of 2 GB.`;

        this.fileError.set(msg);

        this.alertService.error('File Exceeds Size Limit', msg);

        continue;

      }

      validFiles.push(f);

    }



    this.selectedFiles.set(validFiles);



    if (validFiles.length > 0) {

      this.isCountingPages.set(true);

      try {

        const pages = await this.countPages(validFiles[0].file);

        this.detectedPageCount.set(pages);

      } catch (err) {

        console.warn('Page counting error:', err);

        this.detectedPageCount.set(1);

      } finally {

        this.isCountingPages.set(false);

      }

    }

  }



  onFileRemoved(index?: number): void {

    this.fileError.set('');

    this.detectedPageCount.set(null);

    this.isCountingPages.set(false);



    if (typeof index === 'number' && index >= 0) {

      const current = [...this.selectedFiles()];

      current.splice(index, 1);

      this.selectedFiles.set(current);

      if (current.length > 0) {

        this.countPages(current[0].file).then((p) => this.detectedPageCount.set(p));

      }

    } else {

      this.selectedFiles.set([]);

    }

  }



  private async countPages(file: File): Promise<number> {
    const ext = this.getExtension(file.name);
    if (ext === 'jpg' || ext === 'jpeg' || ext === 'png') {
      return 1;
    }

    if (ext === 'pdf') {
      try {
        // Fast path 1: Slice last 256 KB (standard PDF trailer / catalog /Count N)
        // file.slice() reads only 256KB chunk without loading the entire file into RAM.
        const tailSize = Math.min(file.size, 262144);
        const tailBlob = file.slice(file.size - tailSize, file.size);
        const tailBuf = await tailBlob.arrayBuffer();
        const tailText = new TextDecoder('latin1').decode(tailBuf);

        const tailCount = tailText.match(/\/Type\s*\/Pages\b[\s\S]*?\/Count\s+(\d+)/) ||
                          tailText.match(/\/Count\s+(\d+)/);
        if (tailCount && tailCount[1]) {
          const count = parseInt(tailCount[1], 10);
          if (count > 0 && count < 50000) return count;
        }

        // Fast path 2: Slice first 256 KB (linearized / fast web view PDF)
        const headSize = Math.min(file.size, 262144);
        const headBlob = file.slice(0, headSize);
        const headBuf = await headBlob.arrayBuffer();
        const headText = new TextDecoder('latin1').decode(headBuf);

        const headCount = headText.match(/\/Type\s*\/Pages\b[\s\S]*?\/Count\s+(\d+)/) ||
                          headText.match(/\/Count\s+(\d+)/);
        if (headCount && headCount[1]) {
          const count = parseInt(headCount[1], 10);
          if (count > 0 && count < 50000) return count;
        }

        // Fast path 3: Small files (<= 4 MB) only, safe to scan full buffer
        if (file.size <= 4 * 1024 * 1024) {
          const fullBuf = await file.arrayBuffer();
          const fullText = new TextDecoder('latin1').decode(fullBuf);
          const pageMatches = fullText.match(/\/Type\s*\/Page\b/g);
          if (pageMatches && pageMatches.length > 0) return pageMatches.length;
        }

        // Large scanned files (> 4 MB) fallback to 1 client-side.
        // Server-side UglyToad.PdfPig in DocumentsController DetectPageCountAsync
        // streams & persists the authoritative page count on upload without consuming browser RAM.
        return 1;
      } catch (e) {
        console.warn('Could not determine PDF page count client-side:', e);
        return 1;
      }
    }

    return 1;
  }



  onSubmit(): void {

    if (this.uploadForm.invalid) {

      this.uploadForm.markAllAsTouched();

      return;

    }



    const files = this.selectedFiles();

    if (files.length === 0) {

      this.fileError.set('Please select at least one PDF, JPG, or TIFF file to upload.');

      return;

    }



    const fileNum = this.uploadForm.get('fileNumber')?.value?.trim();

    if (!fileNum) {

      this.alertService.error('Missing File Number', 'Please select or enter a physical File Number from the index before uploading.');

      return;

    }



    this.submitting.set(true);



    const formData = new FormData();

    formData.append('file', files[0].file, files[0].name);

    formData.append('fileNumber', fileNum);



    const pageCount = this.detectedPageCount() ?? 1;

    formData.append('totalPages', pageCount.toString());

    formData.append('processedPages', pageCount.toString());



    if (this.selectedSuggestion()) {

      const s = this.selectedSuggestion()!;

      if (s.fileName) formData.append('title', s.fileName);

      if (s.categoryId) formData.append('categoryId', s.categoryId.toString());

      if (s.departmentId) formData.append('departmentId', s.departmentId.toString());

    }



    this.api.postFormData<{ id?: string; documentId?: number }>('/api/v1/documents', formData).subscribe({

      next: (res) => {

        this.submitting.set(false);

        const docId = res?.documentId || (res?.id ? parseInt(res.id, 10) : null);

        this.uploadSuccessInfo.set({ docId, fileNumber: fileNum, isReplacement: false });

        this.alertService.success('Document Uploaded', `Physical File #${fileNum} uploaded (${pageCount} pages)! Status set to 'Pending Metadata'.`, 3500);



        const currentRec = this.selectedRecord();

        this.resetUploadState();

        if (currentRec) {

          this.selectIndexRecord(currentRec);

        }

        this.loadRecentUploads();

      },

      error: (err) => {

        this.submitting.set(false);

        const detail = err?.error?.detail || err?.error?.title || 'Document upload failed.';

        this.fileError.set(detail);

        this.alertService.error('Upload Failed', detail);

      },

    });

  }



  resetUploadState(): void {

    this.selectedFiles.set([]);

    this.selectedSuggestion.set(null);

    this.uploadForm.patchValue({ fileNumber: '' });

    this.detectedPageCount.set(null);

    this.isCountingPages.set(false);

    this.isReplaceMode.set(false);

    this.showConfirmModal.set(false);

  }



  // ─── Recent Uploads Grid ──────────────────────────────────────────────────

  loadRecentUploads(page = this.currentPage()): void {

    this.loadingRecent.set(true);

    this.currentPage.set(page);

    const user = this.currentUser();

    const isMaker = this.isMaker();

    const filter: DocumentFilter = {

      page,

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

        this.recentUploads.set(items);

        this.totalRecords.set(res.totalCount || items.length);

        this.loadingRecent.set(false);

      },

      error: () => {

        this.recentUploads.set([]);

        this.totalRecords.set(0);

        this.loadingRecent.set(false);

      },

    });

  }



  onPageChange(page: number): void {

    if (page >= 1 && page <= this.totalPages() && page !== this.currentPage()) {

      this.loadRecentUploads(page);

    }

  }



  onCancel(): void {

    this.router.navigate(['/documents']);

  }



  private getExtension(filename: string): string {

    return filename.split('.').pop()?.toLowerCase() ?? '';

  }



  // ─── Bulk Upload (Option C) Methods ──────────────────────────────────────────



  setUploadMode(mode: 'single' | 'bulk'): void {

    this.uploadMode.set(mode);

  }



  setBulkSubMode(subMode: 'manifest' | 'direct'): void {

    this.bulkSubMode.set(subMode);

    this.clearBulkState();

  }



  clearBulkState(): void {

    if (this.isQueueRunning()) return;

    this.manifestFile.set(null);

    this.manifestParsedItems.set([]);

    this.manifestParseError.set(null);

    this.selectedLocalFiles.set([]);

    this.bulkQueue.set([]);

    this.isQueuePaused.set(false);

    this.currentUploadingIndex.set(-1);

  }



  downloadManifestTemplate(): void {

    this.documentIndexService.downloadTemplate().subscribe({

      next: (blob) => {

        const url = window.URL.createObjectURL(blob);

        const a = document.createElement('a');

        a.href = url;

        a.download = 'Document_Upload_Manifest_Template.xlsx';

        document.body.appendChild(a);

        a.click();

        document.body.removeChild(a);

        window.URL.revokeObjectURL(url);

      },

      error: () => {

        this.alertService.error('Download Failed', 'Could not download template.');

      },

    });

  }



  onManifestFileSelected(event: Event): void {

    const input = event.target as HTMLInputElement;

    if (!input.files || input.files.length === 0) return;

    const file = input.files[0];

    this.manifestFile.set(file);

    this.isParsingManifest.set(true);

    this.manifestParseError.set(null);



    this.documentsService.parseBulkManifest(file).subscribe({

      next: (items) => {

        this.isParsingManifest.set(false);

        this.manifestParsedItems.set(items);

        if (this.selectedLocalFiles().length > 0) {

          this.reconcileWithManifest();

        } else {

          const initialQueue: BulkQueueItem[] = items.map((m) => ({

            id: `queue-${m.fileNumber}-${Date.now()}-${Math.random()}`,

            fileNumber: m.fileNumber,

            fileName: m.fileName,

            file: undefined,

            docIndexId: m.docIndexId,

            departmentId: m.departmentId,

            departmentName: m.departmentName,

            categoryId: m.categoryId,

            categoryName: m.categoryName,

            year: m.year,

            isValidIndex: m.isValidIndex,

            hasExistingDocument: m.hasExistingDocument,

            existingDocId: m.existingDocId,

            status: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'SKIPPED' : (m.isValidIndex ? 'PENDING' : 'UNMATCHED'),

            errorMessage: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'Already uploaded (Skipped)' : (m.isValidIndex ? 'Scanned file not selected yet' : m.statusMessage || 'Invalid physical index'),

          }));

          this.bulkQueue.set(initialQueue);

        }

        this.alertService.success('Manifest Loaded', `Parsed ${items.length} records from Excel manifest.`);

      },

      error: (err) => {

        this.isParsingManifest.set(false);

        const detail = err?.error?.detail || err?.message || 'Failed to parse Excel manifest.';

        this.manifestParseError.set(detail);

        this.alertService.error('Manifest Error', detail);

      },

    });

    input.value = '';

  }



  async onFolderSelected(event: Event): Promise<void> {

    const input = event.target as HTMLInputElement;

    if (!input.files || input.files.length === 0) return;

    await this.processSelectedLocalFiles(Array.from(input.files));

    input.value = '';

  }



  async onMultiFilesSelected(event: Event): Promise<void> {

    const input = event.target as HTMLInputElement;

    if (!input.files || input.files.length === 0) return;

    await this.processSelectedLocalFiles(Array.from(input.files));

    input.value = '';

  }



  async processSelectedLocalFiles(files: File[]): Promise<void> {

    const allowed = ['pdf', 'jpg', 'jpeg', 'tiff', 'tif'];

    const valid = files.filter((f) => allowed.includes(this.getExtension(f.name)));



    if (valid.length === 0) {

      this.alertService.warning('No Supported Files', 'No PDF, JPG, or TIFF files were found in your selection.');

      return;

    }



    this.selectedLocalFiles.set(valid);



    if (this.bulkSubMode() === 'manifest') {

      if (this.manifestParsedItems().length > 0) {

        this.reconcileWithManifest();

      } else {

        this.alertService.info('Files Staged', `${valid.length} scans staged. Please upload an Excel manifest to reconcile records.`);

      }

    } else {

      this.validateDirectFolderFiles(valid);

    }

  }



  private reconcileWithManifest(): void {

    const manifest = this.manifestParsedItems();

    if (manifest.length === 0) return;



    const matchedQueue: BulkQueueItem[] = [];

    const usedFileNames = new Set<string>();



    for (const m of manifest) {

      const match = this.findMatchingFile(m.fileNumber, m.fileName);

      if (match) {

        usedFileNames.add(match.name);

        matchedQueue.push({

          id: `queue-${m.fileNumber}-${Date.now()}-${Math.random()}`,

          fileNumber: m.fileNumber,

          fileName: m.fileName,

          file: match,

          fileSize: match.size,

          detectedPages: 1,

          docIndexId: m.docIndexId,

          departmentId: m.departmentId,

          departmentName: m.departmentName,

          categoryId: m.categoryId,

          categoryName: m.categoryName,

          year: m.year,

          isValidIndex: m.isValidIndex,

          hasExistingDocument: m.hasExistingDocument,

          existingDocId: m.existingDocId,

          status: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'SKIPPED' : (m.isValidIndex ? 'PENDING' : 'UNMATCHED'),

          errorMessage: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'Already uploaded (Skipped)' : (m.isValidIndex ? undefined : m.statusMessage || 'Invalid physical index'),

        });

      } else {

        matchedQueue.push({

          id: `queue-${m.fileNumber}-${Date.now()}-${Math.random()}`,

          fileNumber: m.fileNumber,

          fileName: m.fileName,

          file: undefined,

          docIndexId: m.docIndexId,

          departmentId: m.departmentId,

          departmentName: m.departmentName,

          categoryId: m.categoryId,

          categoryName: m.categoryName,

          year: m.year,

          isValidIndex: m.isValidIndex,

          hasExistingDocument: m.hasExistingDocument,

          existingDocId: m.existingDocId,

          status: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'SKIPPED' : 'UNMATCHED',

          errorMessage: (m.isAlreadyUploaded || (m.hasExistingDocument && m.isValidIndex)) ? 'Already uploaded (Skipped)' : (m.isValidIndex ? 'Scan file not found in selected folder' : m.statusMessage || 'Invalid physical index'),

        });

      }

    }



    // Add unmanifested local files as informational orphan rows

    for (const f of this.selectedLocalFiles()) {

      if (!usedFileNames.has(f.name)) {

        const base = f.name.replace(/\.[^/.]+$/, '').trim();

        matchedQueue.push({

          id: `unmatched-${f.name}-${Date.now()}-${Math.random()}`,

          fileNumber: base,

          fileName: f.name,

          file: f,

          fileSize: f.size,

          detectedPages: 1,

          isValidIndex: false,

          hasExistingDocument: false,

          status: 'UNMATCHED',

          errorMessage: 'File not listed in uploaded Excel manifest',

        });

      }

    }



    this.bulkQueue.set(matchedQueue);

    this.enrichPageCounts(matchedQueue);

  }



  private validateDirectFolderFiles(files: File[]): void {

    if (files.length === 0) return;



    this.isLoadingLocalFiles.set(true);



    const candidateMap = new Map<string, File>();

    const candidateList: string[] = [];



    for (const f of files) {

      const base = f.name.replace(/\.[^/.]+$/, '').trim();

      if (!base) continue;



      candidateMap.set(base.toLowerCase(), f);

      candidateList.push(base);



      if (base.includes('_')) {

        const slashVariant = base.replace(/_/g, '/');

        candidateMap.set(slashVariant.toLowerCase(), f);

        candidateList.push(slashVariant);

      }

      if (base.includes('-')) {

        const slashVariant = base.replace(/-/g, '/');

        candidateMap.set(slashVariant.toLowerCase(), f);

        candidateList.push(slashVariant);

      }

    }



    this.documentsService.validateManifestNumbers(candidateList).subscribe({

      next: (validated) => {

        this.isLoadingLocalFiles.set(false);



        const newQueue: BulkQueueItem[] = [];

        const matchedFileNames = new Set<string>();



        for (const v of validated) {

          if (!v.isValidIndex) continue;



          let matchedFile = candidateMap.get(v.fileNumber.toLowerCase());

          if (!matchedFile) {

            matchedFile = this.findMatchingFile(v.fileNumber, v.fileName);

          }



          if (matchedFile && !matchedFileNames.has(matchedFile.name)) {

            matchedFileNames.add(matchedFile.name);

            newQueue.push({

              id: `queue-${v.fileNumber}-${Date.now()}-${Math.random()}`,

              fileNumber: v.fileNumber,

              fileName: v.fileName || matchedFile.name,

              file: matchedFile,

              fileSize: matchedFile.size,

              detectedPages: 1,

              docIndexId: v.docIndexId,

              departmentId: v.departmentId,

              departmentName: v.departmentName,

              categoryId: v.categoryId,

              categoryName: v.categoryName,

              year: v.year,

              isValidIndex: true,

              hasExistingDocument: v.hasExistingDocument,

              existingDocId: v.existingDocId,

              status: v.hasExistingDocument ? 'SKIPPED' : 'PENDING',

              errorMessage: v.hasExistingDocument ? 'Already uploaded (Skipped)' : v.statusMessage,

            });

          }

        }



        // Add unmatched files

        for (const f of files) {

          if (!matchedFileNames.has(f.name)) {

            const base = f.name.replace(/\.[^/.]+$/, '').trim();

            newQueue.push({

              id: `unmatched-${f.name}-${Date.now()}-${Math.random()}`,

              fileNumber: base,

              fileName: f.name,

              file: f,

              fileSize: f.size,

              detectedPages: 1,

              isValidIndex: false,

              hasExistingDocument: false,

              status: 'UNMATCHED',

              errorMessage: 'File Number not found in Physical Intake Registry',

            });

          }

        }



        this.bulkQueue.set(newQueue);

        this.enrichPageCounts(newQueue);

      },

      error: (err) => {

        this.isLoadingLocalFiles.set(false);

        const detail = err?.error?.detail || err?.message || 'Failed to validate folder files.';

        this.alertService.error('Validation Error', detail);

      },

    });

  }



  private findMatchingFile(fileNumber: string, fileName?: string): File | undefined {

    const numNorm = this.normalizeKey(fileNumber);

    const files = this.selectedLocalFiles();



    for (const f of files) {

      const fBase = f.name.replace(/\.[^/.]+$/, '').trim();

      if (this.normalizeKey(fBase) === numNorm) {

        return f;

      }

    }



    if (fileName) {

      const nameNorm = this.normalizeKey(fileName);

      for (const f of files) {

        const fBase = f.name.replace(/\.[^/.]+$/, '').trim();

        if (this.normalizeKey(fBase) === nameNorm) {

          return f;

        }

      }

    }



    for (const f of files) {

      const fNorm = this.normalizeKey(f.name.replace(/\.[^/.]+$/, ''));

      if (fNorm.includes(numNorm) || numNorm.includes(fNorm)) {

        return f;

      }

    }



    return undefined;

  }



  private normalizeKey(val: string): string {

    return (val || '').toLowerCase().replace(/[^a-z0-9]/g, '');

  }



  private async enrichPageCounts(items: BulkQueueItem[]): Promise<void> {
    const queueCopy = [...this.bulkQueue()];
    let hasChanges = false;

    for (let i = 0; i < queueCopy.length; i++) {
      const item = queueCopy[i];
      if (item.file && (!item.detectedPages || item.detectedPages === 1)) {
        try {
          const pages = await this.countPages(item.file);
          if (pages > 1) {
            queueCopy[i] = { ...queueCopy[i], detectedPages: pages };
            hasChanges = true;
          }
        } catch {
          // fallback to 1
        }
      }
    }

    if (hasChanges) {
      this.bulkQueue.set(queueCopy);
    }
  }

  async startSequentialUpload(): Promise<void> {
    if (this.isQueueRunning()) return;

    const queueSnapshot = this.bulkQueue();
    const pendingIndices: number[] = [];
    for (let i = 0; i < queueSnapshot.length; i++) {
      const it = queueSnapshot[i];
      if ((it.status === 'PENDING' || it.status === 'FAILED') && it.file && it.isValidIndex) {
        pendingIndices.push(i);
      }
    }

    if (pendingIndices.length === 0) {
      return;
    }

    this.isQueueRunning.set(true);
    this.isQueuePaused.set(false);

    // Parallel upload with concurrency of 3 workers (3x faster ingestion)
    const CONCURRENCY = 3;
    let nextPointer = 0;

    const uploadWorker = async (): Promise<void> => {
      while (nextPointer < pendingIndices.length) {
        if (this.isQueuePaused()) {
          break;
        }

        const i = pendingIndices[nextPointer++];
        const item = this.bulkQueue()[i];
        if (!item || (item.status !== 'PENDING' && item.status !== 'FAILED') || !item.file || !item.isValidIndex) {
          continue;
        }

        this.currentUploadingIndex.set(i);
        this.updateItemStatus(i, 'IN_PROGRESS');

        try {
          const formData = new FormData();
          formData.append('file', item.file, item.file.name);
          formData.append('fileNumber', item.fileNumber);

          // If client could not determine authoritative count, omit so server-side PdfPig detects it
          if (item.detectedPages && item.detectedPages > 1) {
            formData.append('totalPages', item.detectedPages.toString());
            formData.append('processedPages', item.detectedPages.toString());
          }

          if (item.fileName) {
            formData.append('title', item.fileName);
          } else {
            formData.append('title', item.file.name.replace(/\.[^/.]+$/, ''));
          }

          if (item.categoryId) {
            formData.append('categoryId', item.categoryId.toString());
          }
          if (item.departmentId) {
            formData.append('departmentId', item.departmentId.toString());
          }

          const res = await firstValueFrom(this.documentsService.uploadSingleDocument(formData));
          const docId = res?.documentId || (res?.id ? parseInt(res.id, 10) : undefined);
          this.updateItemSuccess(i, docId);
        } catch (err: any) {
          const errMsg = err?.error?.detail || err?.error?.title || err?.message || 'Upload failed';
          this.updateItemFailure(i, errMsg);
        }
      }
    };

    const workerCount = Math.min(CONCURRENCY, pendingIndices.length);
    const workers = Array.from({ length: workerCount }, () => uploadWorker());
    await Promise.all(workers);

    this.isQueueRunning.set(false);
    this.currentUploadingIndex.set(-1);

    const successCount = this.queueSuccess();
    const failCount = this.queueFailed();
    if (successCount > 0 && failCount === 0) {
      this.alertService.success('Batch Upload Completed', `All ${successCount} files uploaded successfully!`);
    } else if (failCount > 0) {
      this.alertService.warning('Batch Upload Completed with Errors', `${successCount} uploaded successfully, ${failCount} failed. Click 'Retry All Failed' or retry individual items.`);
    }

    this.loadRecentUploads();
  }



  pauseUpload(): void {

    this.isQueuePaused.set(true);

  }



  resumeUpload(): void {

    this.isQueuePaused.set(false);

    this.startSequentialUpload();

  }



  async retryItem(index: number): Promise<void> {

    if (this.isQueueRunning()) return;

    const item = this.bulkQueue()[index];

    if (!item || !item.file || !item.isValidIndex) return;



    this.currentUploadingIndex.set(index);

    this.updateItemStatus(index, 'IN_PROGRESS');



    try {

      const formData = new FormData();

      formData.append('file', item.file, item.file.name);

      formData.append('fileNumber', item.fileNumber);



      if (item.detectedPages && item.detectedPages > 1) {
        formData.append('totalPages', item.detectedPages.toString());
        formData.append('processedPages', item.detectedPages.toString());
      }



      if (item.fileName) {

        formData.append('title', item.fileName);

      } else {

        formData.append('title', item.file.name.replace(/\.[^/.]+$/, ''));

      }



      if (item.categoryId) {

        formData.append('categoryId', item.categoryId.toString());

      }

      if (item.departmentId) {

        formData.append('departmentId', item.departmentId.toString());

      }



      const res = await firstValueFrom(this.documentsService.uploadSingleDocument(formData));

      const docId = res?.documentId || (res?.id ? parseInt(res.id, 10) : undefined);

      this.updateItemSuccess(index, docId);

      this.alertService.success('File Uploaded', `File #${item.fileNumber} uploaded successfully.`);

      this.loadRecentUploads();

    } catch (err: any) {

      const errMsg = err?.error?.detail || err?.error?.title || err?.message || 'Upload failed';

      this.updateItemFailure(index, errMsg);

      this.alertService.error('Retry Failed', errMsg);

    } finally {

      this.currentUploadingIndex.set(-1);

    }

  }



  retryAllFailed(): void {

    if (this.isQueueRunning()) return;

    const updated = this.bulkQueue().map((item) => {

      if (item.status === 'FAILED' && item.file && item.isValidIndex) {

        return { ...item, status: 'PENDING' as const, errorMessage: undefined };

      }

      return item;

    });

    this.bulkQueue.set(updated);

    this.startSequentialUpload();

  }



  removeQueueItem(index: number): void {

    if (this.isQueueRunning()) return;

    const current = [...this.bulkQueue()];

    current.splice(index, 1);

    this.bulkQueue.set(current);

  }



  private updateItemStatus(index: number, status: BulkQueueItem['status']): void {
    this.bulkQueue.update((current) => {
      if (!current[index]) return current;
      const next = [...current];
      next[index] = { ...next[index], status };
      return next;
    });
  }

  private updateItemSuccess(index: number, docId?: number): void {
    this.bulkQueue.update((current) => {
      if (!current[index]) return current;
      const next = [...current];
      next[index] = {
        ...next[index],
        status: 'SUCCESS',
        uploadedDocId: docId,
        errorMessage: undefined,
      };
      return next;
    });
  }

  private updateItemFailure(index: number, error: string): void {
    this.bulkQueue.update((current) => {
      if (!current[index]) return current;
      const next = [...current];
      next[index] = {
        ...next[index],
        status: 'FAILED',
        errorMessage: error,
      };
      return next;
    });
  }


  downloadStatusExcel(isAuto: boolean = false): void {
    const queue = this.bulkQueue();
    if (queue.length === 0) return;

    const statusItems: BulkManifestUploadStatusItem[] = queue.map((item) => {
      let statusStr = "PENDING";
      if (item.status === "SUCCESS") statusStr = "SUCCESS";
      else if (item.status === "SKIPPED") statusStr = "SKIPPED";
      else if (item.status === "FAILED") statusStr = "FAILED";
      else if (item.status === "UNMATCHED") statusStr = "FAILED";

      const details = item.errorMessage || (item.status === "SUCCESS" ? ("Uploaded as Doc ID #" + (item.uploadedDocId || "-")) : undefined);

      return {
        fileNumber: item.fileNumber,
        fileName: item.fileName,
        departmentName: item.departmentName,
        categoryName: item.categoryName,
        year: item.year,
        status: statusStr,
        errorDetails: details,
      };
    });

    this.documentsService.generateUploadStatusExcel(statusItems).subscribe({
      next: (blob: Blob) => {
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement("a");
        a.href = url;
        const now = new Date();
        const y = now.getFullYear();
        const m = String(now.getMonth() + 1).padStart(2, "0");
        const d = String(now.getDate()).padStart(2, "0");
        const h = String(now.getHours()).padStart(2, "0");
        const min = String(now.getMinutes()).padStart(2, "0");
        a.download = "Document_Upload_Status_" + y + m + d + "_" + h + min + ".xlsx";
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        window.URL.revokeObjectURL(url);
        if (!isAuto) {
          this.alertService.success("Status Excel Downloaded", "Spreadsheet with upload status for all rows downloaded.");
        }
      },
      error: (err: any) => {
        console.error("Failed to generate upload status Excel:", err);
        if (!isAuto) {
          this.alertService.error("Export Failed", "Failed to generate status spreadsheet.");
        }
      },
    });
  }
}
