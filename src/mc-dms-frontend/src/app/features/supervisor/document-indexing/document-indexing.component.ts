import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import {
  FormsModule,
  ReactiveFormsModule,
  FormBuilder,
  FormGroup,
  Validators,
  AbstractControl,
  ValidationErrors,
} from '@angular/forms';
import { RouterModule } from '@angular/router';
import {
  DocumentIndexService,
  DocumentIndexRecord,
  DocumentIndexKpis,
  CreateDocumentIndexRequest,
  DocumentIndexBulkImportResult,
  DocumentIndexBulkImportRowError,
} from '../../../core/services/document-index.service';
import { ApiService } from '../../../core/services/api.service';
import { AlertService } from '../../../core/services/alert.service';
import { AuthService } from '../../../core/services/auth.service';
import { UserRole } from '../../../core/models/user.model';
import { ExportService, ExportColumn, ExportKpi } from '../../../core/services';

interface DropdownItem {
  id: number;
  name: string;
}

interface WardDropdownItem {
  id: number;
  name: string;
  zoneId?: number | null;
}

@Component({
  selector: 'app-document-indexing',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, RouterModule],
  templateUrl: './document-indexing.component.html',
  styleUrls: ['./document-indexing.component.scss'],
  changeDetection: ChangeDetectionStrategy.Default,
})
export class DocumentIndexingComponent implements OnInit {
  indexForm!: FormGroup;

  readonly currentYear = new Date().getFullYear();

  /**
   * Returns current calendar date in local timezone YYYY-MM-DD
   */
  get todayDate(): string {
    const d = new Date();
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${y}-${m}-${day}`;
  }

  // User Claims
  readonly currentUserId = computed(() => {
    const user = this.authService.currentUser();
    return user ? Number(user.id) : null;
  });
  readonly isSuperAdmin = computed(() => this.authService.hasRole(UserRole.SuperAdmin));

  // State Signals
  readonly loading = signal(false);
  readonly submitting = signal(false);
  readonly isFormOpen = signal(true);
  readonly formError = signal('');
  readonly formSuccess = signal('');

  // Dashboard KPIs
  readonly kpis = signal<DocumentIndexKpis>({
    totalIndexCount: 0,
    todayIndexCount: 0,
    returnedCount: 0,
    pendingReturnCount: 0,
  });

  // Registry Data Grid (Default 10 rows per page for clear pagination)
  readonly records = signal<DocumentIndexRecord[]>([]);
  readonly totalCount = signal(0);
  readonly currentPage = signal(1);
  readonly pageSize = signal(10);
  readonly searchTerm = signal('');
  readonly selectedDepartmentId = signal<number | null>(null);

  // Dropdown options
  readonly departments = signal<DropdownItem[]>([]);
  readonly categories = signal<DropdownItem[]>([]);
  readonly loadingCategories = signal(false);
  readonly subCategories = signal<DropdownItem[]>([]);
  readonly loadingSubCategories = signal(false);

  readonly zones = signal<DropdownItem[]>([]);
  readonly wards = signal<WardDropdownItem[]>([]);
  readonly filteredWards = signal<WardDropdownItem[]>([]);
  readonly loadingZones = signal(false);
  readonly loadingWards = signal(false);

  // Return Date Modal
  readonly modalRecord = signal<DocumentIndexRecord | null>(null);
  readonly modalSaving = signal(false);
  readonly modalError = signal('');
  modalReturnDateInput = '';

  // Bulk Excel Import Modal State
  readonly isBulkImportModalOpen = signal(false);
  readonly downloadingTemplate = signal(false);
  readonly selectedImportFile = signal<File | null>(null);
  readonly isUploadingImport = signal(false);
  readonly importResult = signal<DocumentIndexBulkImportResult | null>(null);
  readonly importError = signal('');
  readonly isDraggingFile = signal(false);

  private searchDebounceTimer?: any;

  // Pagination Computeds
  readonly pageSizeOptions = [10, 20, 50, 100];

  readonly totalPages = computed(() => {
    const total = this.totalCount();
    const size = this.pageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  readonly paginationStart = computed(() => {
    if (this.totalCount() === 0) return 0;
    return (this.currentPage() - 1) * this.pageSize() + 1;
  });

  readonly paginationEnd = computed(() => {
    return Math.min(this.currentPage() * this.pageSize(), this.totalCount());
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

      for (let i = start; i <= end; i++) pages.push(i);
    }
    return pages;
  });

  constructor(
    private readonly fb: FormBuilder,
    private readonly indexService: DocumentIndexService,
    private readonly api: ApiService,
    private readonly alertService: AlertService,
    private readonly authService: AuthService,
    private readonly exportService: ExportService
  ) {}

  downloadExcel(): void {
    const userId = this.currentUserId();
    const createdByFilter = !this.isSuperAdmin() && userId ? userId : undefined;
    const now = new Date();
    const dd = String(now.getDate()).padStart(2, '0');
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const yyyy = now.getFullYear();

    this.indexService
      .exportExcel({
        search: this.searchTerm() || undefined,
        departmentId: this.selectedDepartmentId() ?? undefined,
        createdBy: createdByFilter,
      })
      .subscribe({
        next: (blob) => {
          this.triggerBlobDownload(blob, `Physical_Document_Receiving_Registry_${dd}-${mm}-${yyyy}.xlsx`);
        },
        error: (err) => {
          const msg = err?.detail || err?.message || 'Failed to export Excel report.';
          this.alertService.error('Export Failed', msg);
        },
      });
  }

  downloadPdf(): void {
    const list = this.records();
    const k = this.kpis();
    const columns: ExportColumn[] = [
      { key: 'sNo', label: 'S.No' },
      { key: 'fileNumber', label: 'File #' },
      { key: 'fileName', label: 'File Name / Subject' },
      { key: 'zoneName', label: 'Zone' },
      { key: 'wardName', label: 'Block' },
      { key: 'departmentName', label: 'Department' },
      { key: 'categoryName', label: 'Category' },
      { key: 'docReceivedDate', label: 'Received Date' },
      { key: 'scanBy', label: 'Scan By' },
      { key: 'scanDate', label: 'Scan Date' },
      { key: 'docReturnDate', label: 'Return Date' },
      { key: 'returnStatus', label: 'Status' },
      { key: 'indexedBy', label: 'Received By' },
    ];

    const data = list.map((r, idx) => ({
      sNo: idx + 1,
      fileNumber: r.fileNumber,
      fileName: r.fileName,
      zoneName: r.zoneName || (r.zoneId ? `Zone #${r.zoneId}` : '-'),
      wardName: this.getBlockDisplay(r),
      departmentName: r.departmentName || `Dept #${r.departmentId}`,
      categoryName: r.categoryName || '—',
      docReceivedDate: this.exportService.formatDateDdMmYyyy(r.docReceivedDate),
      scanBy: r.scanBy || '-',
      scanDate: this.exportService.formatDateDdMmYyyy(r.scanDate),
      docReturnDate: r.docReturnDate ? this.exportService.formatDateDdMmYyyy(r.docReturnDate) : 'Pending Return',
      returnStatus: r.docReturnDate ? (this.isFutureDate(r.docReturnDate) ? 'Return on' : 'Returned') : 'Pending',
      indexedBy: this.getSupervisorName(r),
    }));

    const kpis: ExportKpi[] = [
      { label: 'Total File Received', value: k.totalIndexCount },
      { label: 'Today\'s Intake', value: k.todayIndexCount },
      { label: 'Returned to Dept', value: k.returnedCount },
      { label: 'Pending Return', value: k.pendingReturnCount },
    ];

    this.exportService.exportToPdf(
      'Physical Document Intake & Receiving Registry',
      'Nahar Developers - Official Document Receiving Registry',
      data,
      columns,
      kpis
    );
  }

  getBlockDisplay(record: DocumentIndexRecord): string {
    const normalized = this.exportService.normalizeBlockLabel(record.wardName);
    if (normalized) return normalized;
    return record.wardId ? `Block #${record.wardId}` : '-';
  }

  private triggerBlobDownload(blob: Blob, fileName: string): void {
    const url = window.URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    window.URL.revokeObjectURL(url);
  }

  /**
   * Resolves the supervisor's name to display in the Indexed By column.
   */
  getSupervisorName(record: DocumentIndexRecord): string {
    if (record.createdByName && record.createdByName.trim()) {
      return record.createdByName.trim();
    }
    const current = this.authService.currentUser();
    if (current && (String(record.createdBy) === String(current.id) || !record.createdBy)) {
      return current.fullName || current.username || 'Supervisor';
    }
    return 'Supervisor';
  }

  ngOnInit(): void {
    this.initForm();
    this.loadDropdowns();
    this.loadKpis();
    this.loadRecords();
  }

  get f() {
    return this.indexForm.controls;
  }

  private maxDateValidator(maxDateStr: string) {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) return null;
      return control.value > maxDateStr ? { maxDate: { max: maxDateStr, actual: control.value } } : null;
    };
  }

  private minDateValidator(minDateStr: string) {
    return (control: AbstractControl): ValidationErrors | null => {
      if (!control.value) return null;
      return control.value < minDateStr ? { minDate: { min: minDateStr, actual: control.value } } : null;
    };
  }

  private initForm(): void {
    const today = this.todayDate;
    const currentYear = this.currentYear;
    this.indexForm = this.fb.group({
      fileNumber: ['', [Validators.required, Validators.maxLength(100)]],
      fileName: ['', [Validators.maxLength(500)]],
      year: [currentYear, [Validators.min(1800), Validators.max(currentYear)]],
      zoneId: ['', [Validators.required]],
      wardId: ['', [Validators.required]],
      departmentId: ['', [Validators.required]],
      categoryId: ['', [Validators.required]],
      subCategoryId: ['', [Validators.required]],
      docReceivedDate: [today, [Validators.required, this.maxDateValidator(today)]],
      docReturnDate: ['', [this.minDateValidator(today)]],
    });

    // Locations are independent of Company Name; load all locations once on dropdown init.

    // Reactive category binding: when department changes, update category list
    this.indexForm.get('departmentId')?.valueChanges.subscribe((deptVal) => {
      const deptId = deptVal ? Number(deptVal) : undefined;
      this.indexForm.get('categoryId')?.setValue('', { emitEvent: false });
      this.indexForm.get('subCategoryId')?.setValue('', { emitEvent: false });
      this.subCategories.set([]);
      this.loadCategories(deptId);
    });

    // Reactive sub-category binding: when category changes, update sub-category list
    this.indexForm.get('categoryId')?.valueChanges.subscribe((catVal) => {
      const catId = catVal ? Number(catVal) : undefined;
      this.indexForm.get('subCategoryId')?.setValue('', { emitEvent: false });
      this.loadSubCategories(catId);
    });
  }

  loadDropdowns(): void {
    // 1. Fetch Zones from master API (SP_Form_Data @sMode = 'getZones')
    this.loadZones();

    // 2. Fetch Departments from live API via MasterController (SP_Form_Data @sMode = 'getDepartments')
    this.api.get<any[]>('/api/v1/master/getDepartments').subscribe({
      next: (data) => {
        if (Array.isArray(data)) {
          const depts = data.map((d: any) => ({
            id: Number(d.id ?? d.iDepartmentId ?? d.Id),
            name: String(d.name ?? d.sDepartmentName ?? d.Name ?? ''),
          }));
          this.departments.set(depts);

          // If supervisor has an assigned department, bind it initially
          const userDeptId = this.authService.currentUser()?.departmentId;
          const currentFormDept = this.indexForm.get('departmentId')?.value;
          if (!currentFormDept && userDeptId && depts.some((d) => d.id === Number(userDeptId))) {
            const initialDeptId = Number(userDeptId);
            this.indexForm.patchValue({ departmentId: initialDeptId });
            this.loadCategories(initialDeptId);
          } else if (currentFormDept) {
            this.loadCategories(Number(currentFormDept));
          } else {
            // Initial load of categories via SP_Form_Data @sMode = 'Category' (@iId = null)
            this.loadCategories();
          }
        }
      },
      error: (err) => {
        console.error('Failed to load departments from API /api/v1/master/getDepartments:', err);
        this.departments.set([]);
      },
    });
  }

  loadZones(): void {
    this.loadingZones.set(true);
    this.api.get<any[]>('/api/v1/master/getZones').subscribe({
      next: (data) => {
        if (Array.isArray(data)) {
          const zList = data.map((z: any) => ({
            id: Number(z.id ?? z.iZoneId ?? z.Id),
            name: String(z.name ?? z.sZoneName ?? z.Name ?? ''),
          }));
          this.zones.set(zList);

          // If supervisor has an assigned zone, pre-populate it
          const userZoneId = this.authService.currentUser()?.zoneId;
          const currentFormZone = this.indexForm.get('zoneId')?.value;
          if (!currentFormZone && userZoneId && zList.some((z) => z.id === Number(userZoneId))) {
            const initialZoneId = Number(userZoneId);
            this.indexForm.patchValue({ zoneId: initialZoneId });
          }
          this.loadWards();
        } else {
          this.zones.set([]);
        }
        this.loadingZones.set(false);
      },
      error: (err) => {
        console.error('Failed to load zones from API /api/v1/master/getZones:', err);
        this.zones.set([]);
        this.loadingZones.set(false);
      },
    });
  }

  loadWards(_zoneId?: number): void {
    this.loadingWards.set(true);
    const url = '/api/v1/master/getWards';
    this.api.get<any[]>(url).subscribe({
      next: (data) => {
        if (Array.isArray(data)) {
          const wardList = data.map((w: any) => ({
            id: Number(w.id ?? w.iWardId ?? w.Id),
            name: this.exportService.normalizeBlockLabel(String(w.name ?? w.sWardName ?? w.Name ?? '')),
            zoneId: w.zoneId != null ? Number(w.zoneId) : (w.iZoneId != null ? Number(w.iZoneId) : null),
          }));
          this.wards.set(wardList);
          this.filteredWards.set(wardList);
        } else {
          this.wards.set([]);
          this.filteredWards.set([]);
        }
        this.loadingWards.set(false);
      },
      error: (err) => {
        console.error(`Failed to load wards from API ${url}:`, err);
        this.wards.set([]);
        this.filteredWards.set([]);
        this.loadingWards.set(false);
      },
    });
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
      error: (err) => {
        console.error(`Failed to load categories from API ${url}:`, err);
        this.categories.set([]);
        this.loadingCategories.set(false);
      },
    });
  }

  loadSubCategories(categoryId?: number): void {
    if (!categoryId) {
      this.subCategories.set([]);
      return;
    }

    this.loadingSubCategories.set(true);
    const url = `/api/v1/master/SubCategory?id=${categoryId}`;
    this.api.get<any[]>(url).subscribe({
      next: (data) => {
        if (Array.isArray(data)) {
          this.subCategories.set(
            data.map((sc: any) => ({
              id: Number(sc.id ?? sc.iSubCategoryId ?? sc.Id),
              name: String(sc.name ?? sc.sSubCategoryName ?? sc.Name ?? ''),
            }))
          );
        } else {
          this.subCategories.set([]);
        }
        this.loadingSubCategories.set(false);
      },
      error: (err) => {
        console.error(`Failed to load sub-categories from API ${url}:`, err);
        this.subCategories.set([]);
        this.loadingSubCategories.set(false);
      },
    });
  }

  loadKpis(): void {
    this.indexService.getKpis().subscribe({
      next: (kpis) => this.kpis.set(kpis),
      error: (err) => console.error('Failed to load KPIs:', err),
    });
  }

  isFutureDate(dateStr: string | null | undefined): boolean {
    if (!dateStr) return false;
    const d = new Date(dateStr);
    if (isNaN(d.getTime())) return false;
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    const target = new Date(d);
    target.setHours(0, 0, 0, 0);
    return target.getTime() > today.getTime();
  }

  canReturnDocument(record: DocumentIndexRecord): boolean {
    if (record.docReturnDate) return false;
    if (this.isSuperAdmin()) return true;
    const userId = this.currentUserId();
    return userId !== null && record.createdBy === userId;
  }

  loadRecords(): void {
    this.loading.set(true);
    const userId = this.currentUserId();
    // Non-superadmin supervisors only see documents indexed by them
    const createdByFilter = !this.isSuperAdmin() && userId ? userId : undefined;

    this.indexService
      .getPaged({
        page: this.currentPage(),
        pageSize: this.pageSize(),
        search: this.searchTerm() || undefined,
        departmentId: this.selectedDepartmentId() ?? undefined,
        createdBy: createdByFilter,
      })
      .subscribe({
        next: (resp: any) => {
          let items: DocumentIndexRecord[] = [];
          let total = 0;

          if (Array.isArray(resp)) {
            items = resp;
            total = resp.length;
          } else if (resp && typeof resp === 'object') {
            items = resp.items || resp.data || [];
            total = typeof resp.totalCount === 'number' && resp.totalCount > 0
              ? resp.totalCount
              : (typeof resp.total === 'number' ? resp.total : items.length);
          }

          const normalizedItems = items.map((r) => ({
            ...r,
            wardName: r.wardName ? this.exportService.normalizeBlockLabel(r.wardName) : r.wardName,
          }));
          this.records.set(normalizedItems);
          this.totalCount.set(Math.max(total, normalizedItems.length));
          this.loading.set(false);
        },
        error: (err) => {
          console.error('Failed to load document indexes:', err);
          this.records.set([]);
          this.totalCount.set(0);
          this.loading.set(false);
        },
      });
  }

  refreshAll(): void {
    this.loadKpis();
    this.loadRecords();
  }

  toggleForm(): void {
    this.isFormOpen.update((prev) => !prev);
  }

  resetForm(keepStickyValues: boolean = true): void {
    const today = this.todayDate;
    const currentYear = this.currentYear;
    const userDeptId = this.authService.currentUser()?.departmentId;
    const defaultDept = userDeptId && this.departments().some((d) => d.id === Number(userDeptId))
      ? Number(userDeptId)
      : '';

    // Zone and Ward are preserved as sticky values across consecutive entries until manually changed
    const currentZone = keepStickyValues ? (this.indexForm.get('zoneId')?.value || '') : '';
    const currentWard = keepStickyValues ? (this.indexForm.get('wardId')?.value || '') : '';

    this.indexForm.reset({
      fileNumber: '',
      fileName: '',
      year: currentYear,
      zoneId: currentZone,
      wardId: currentWard,
      departmentId: defaultDept,
      categoryId: '',
      subCategoryId: '',
      docReceivedDate: today,
      docReturnDate: '',
    });
    this.formError.set('');
    this.formSuccess.set('');
    this.subCategories.set([]);
    this.loadCategories(defaultDept ? Number(defaultDept) : undefined);
  }

  onSubmit(): void {
    if (this.indexForm.invalid) {
      this.indexForm.markAllAsTouched();
      return;
    }

    const formVal = this.indexForm.value;

    if (formVal.year && Number(formVal.year) > this.currentYear) {
      this.formError.set(`Document Year cannot be greater than current year (${this.currentYear}).`);
      return;
    }

    if (formVal.year && Number(formVal.year) < 1800) {
      this.formError.set('Document Year must be 1800 or later.');
      return;
    }

    if (formVal.docReceivedDate && formVal.docReceivedDate > this.todayDate) {
      this.formError.set('Physical Received Date cannot be greater than calendar date (today).');
      return;
    }

    if (formVal.docReturnDate && formVal.docReturnDate < this.todayDate) {
      this.formError.set('Expected / Actual Return Date cannot be less than calendar date (today).');
      return;
    }

    this.submitting.set(true);
    this.formError.set('');
    this.formSuccess.set('');

    const req: CreateDocumentIndexRequest = {
      fileNumber: String(formVal.fileNumber).trim(),
      fileName: formVal.fileName ? String(formVal.fileName).trim() : '',
      departmentId: Number(formVal.departmentId),
      categoryId: formVal.categoryId ? Number(formVal.categoryId) : undefined,
      subCategoryId: formVal.subCategoryId ? Number(formVal.subCategoryId) : undefined,
      year: formVal.year ? Number(formVal.year) : undefined,
      zoneId: formVal.zoneId ? Number(formVal.zoneId) : undefined,
      wardId: formVal.wardId ? Number(formVal.wardId) : undefined,
      docReceivedDate: formVal.docReceivedDate ? `${formVal.docReceivedDate}T12:00:00.000Z` : undefined,
      docReturnDate: formVal.docReturnDate ? `${formVal.docReturnDate}T12:00:00.000Z` : null,
    };

    this.indexService.createIndex(req).subscribe({
      next: (res) => {
        this.submitting.set(false);
        const successMsg = `Document Index for File #${res.fileNumber} created and mapped successfully.`;
        this.formSuccess.set(successMsg);

        // Display confirmation popup modal with document details
        const zoneName = this.zones().find((z) => z.id === req.zoneId)?.name || 'General';
        const wardName = this.filteredWards().find((w) => w.id === req.wardId)?.name || 'General';
        const deptName = this.departments().find((d) => d.id === req.departmentId)?.name || 'General';
        const catName = req.categoryId ? (this.categories().find((c) => c.id === req.categoryId)?.name || 'Assigned') : null;
        const subCatName = req.subCategoryId ? (this.subCategories().find((sc) => sc.id === req.subCategoryId)?.name || 'Assigned') : null;

        this.alertService.confirmSuccessHtml(
          'Document Index Created Successfully',
          `
            <div style="text-align: left; padding: 4px 6px; font-size: 0.9rem; color: #334155; line-height: 1.6;">
              <p style="margin: 0 0 8px 0;">
                <strong>File / Record Number:</strong><br/>
                <span style="color: #1e3a8a; font-weight: 700; font-family: monospace; font-size: 1.1rem;">${res.fileNumber}</span>
              </p>
              <p style="margin: 0 0 8px 0;">
                <strong>File Title:</strong> ${req.fileName || '<em style="color: #94a3b8;">(Not specified)</em>'}
              </p>
              <p style="margin: 0 0 8px 0;">
                <strong>Company Name:</strong> ${zoneName} &nbsp;|&nbsp; <strong>Location:</strong> ${wardName}
              </p>
              <p style="margin: 0 0 8px 0;">
                <strong>Department:</strong> ${deptName} &nbsp;|&nbsp; <strong>Category:</strong> ${catName || '—'} &nbsp;|&nbsp; <strong>Sub-Category:</strong> ${subCatName || '—'}
              </p>
              <p style="margin: 0 0 8px 0;">
                <strong>Document Year:</strong> ${req.year || new Date().getFullYear()}
              </p>
              <div style="background: #f0fdf4; border: 1px solid #bbf7d0; border-radius: 6px; padding: 10px 12px; margin-top: 10px; color: #166534; font-size: 0.85rem;">
                <i class="fa-solid fa-circle-check" style="margin-right: 4px;"></i>
                Document index record has been registered in the DMS registry. Scanners and Makers can now select this file during upload.
              </div>
            </div>
          `,
          'Done'
        );

        // Preserves Zone and Ward for subsequent entries without reset
        this.resetForm(true);
        this.refreshAll();
      },
      error: (err) => {
        this.submitting.set(false);
        const errorDetail =
          err?.detail ||
          err?.error?.detail ||
          err?.title ||
          err?.error?.title ||
          err?.message ||
          'Failed to create document index.';
        this.formError.set(errorDetail);
        this.alertService.error('Index Creation Failed', errorDetail);
      },
    });
  }

  onSearchInput(event: Event): void {
    const val = (event.target as HTMLInputElement).value;
    this.searchTerm.set(val);

    clearTimeout(this.searchDebounceTimer);
    this.searchDebounceTimer = setTimeout(() => {
      this.currentPage.set(1);
      this.loadRecords();
    }, 350);
  }

  clearSearch(): void {
    this.searchTerm.set('');
    this.currentPage.set(1);
    this.loadRecords();
  }

  onDepartmentFilterChange(event: Event): void {
    const val = (event.target as HTMLSelectElement).value;
    this.selectedDepartmentId.set(val ? Number(val) : null);
    this.currentPage.set(1);
    this.loadRecords();
  }

  onPageSizeChange(event: Event): void {
    const newSize = Number((event.target as HTMLSelectElement).value);
    if (newSize > 0 && newSize !== this.pageSize()) {
      this.pageSize.set(newSize);
      this.currentPage.set(1);
      this.loadRecords();
    }
  }

  goToPage(page: number): void {
    if (page >= 1 && page <= this.totalPages() && page !== this.currentPage()) {
      this.currentPage.set(page);
      this.loadRecords();
    }
  }

  // Return Date Modal Methods
  openReturnModal(record: DocumentIndexRecord): void {
    if (record.docReturnDate) {
      this.alertService.info(
        'Return Date Finalized',
        `Physical return for File #${record.fileNumber} has already been recorded and cannot be changed.`
      );
      return;
    }
    if (!this.canReturnDocument(record)) {
      this.alertService.error(
        'Return Restricted',
        `You cannot return File #${record.fileNumber} because it was indexed by another supervisor (${this.getSupervisorName(record)}). Only the receiving supervisor or an administrator can record its return.`
      );
      return;
    }
    this.modalRecord.set(record);
    this.modalError.set('');
    this.modalReturnDateInput = this.todayDate;
  }

  closeReturnModal(): void {
    if (!this.modalSaving()) {
      this.modalRecord.set(null);
      this.modalReturnDateInput = '';
      this.modalError.set('');
    }
  }

  async saveReturnDate(): Promise<void> {
    const rec = this.modalRecord();
    if (!rec || !this.modalReturnDateInput) return;

    if (rec.docReturnDate) {
      this.modalError.set('Return date has already been recorded and cannot be changed.');
      return;
    }

    if (this.modalReturnDateInput < this.todayDate) {
      this.modalError.set('Return Date cannot be less than calendar date (today).');
      return;
    }

    // Explicit "Are you sure?" confirmation
    const confirmed = await this.alertService.confirm(
      'Confirm Document Return?',
      `Are you sure you want to mark File #${rec.fileNumber} as returned on ${this.modalReturnDateInput}? Once confirmed, the return date cannot be modified.`,
      'Yes, Confirm Return',
      'No, Cancel',
      false
    );

    if (!confirmed) {
      return;
    }

    this.modalSaving.set(true);
    this.modalError.set('');

    const isoDate = `${this.modalReturnDateInput}T12:00:00.000Z`;
    this.indexService.updateReturnDate(rec.docIndexId, isoDate).subscribe({
      next: () => {
        this.modalSaving.set(false);
        this.closeReturnModal();
        this.alertService.success(
          'Return Date Finalized',
          `Physical return for File #${rec.fileNumber} has been permanently saved.`
        );
        this.refreshAll();
      },
      error: (err) => {
        this.modalSaving.set(false);
        const detail = err?.detail || err?.error?.detail || err?.title || err?.message || 'Failed to update return date.';
        this.modalError.set(detail);
        this.alertService.error('Update Failed', detail);
      },
    });
  }

  canDeleteIndex(record: DocumentIndexRecord): boolean {
    if (this.isSuperAdmin()) return true;
    const userId = this.currentUserId();
    return userId !== null && (record.createdBy === userId || !record.createdBy);
  }

  async confirmDeleteIndex(record: DocumentIndexRecord): Promise<void> {
    if (record.hasDocument) {
      this.alertService.error(
        'Cannot Delete Index',
        `A digitized document file has already been uploaded for File #${record.fileNumber}. Please remove or unlink the document before deleting this index.`
      );
      return;
    }

    const confirmed = await this.alertService.confirm(
      'Delete Index Entry?',
      `Are you sure you want to delete the index record for File #${record.fileNumber} (${record.fileName})? This allows you to correct any mistakes and re-index if needed.`,
      'Yes, Delete Index',
      'No, Keep It',
      true
    );

    if (!confirmed) {
      return;
    }

    this.loading.set(true);
    this.indexService.deleteIndex(record.docIndexId).subscribe({
      next: () => {
        this.loading.set(false);
        this.alertService.success(
          'Index Deleted',
          `Index entry for File #${record.fileNumber} was successfully deleted.`
        );
        this.loadKpis();
        this.loadRecords();
      },
      error: (err) => {
        this.loading.set(false);
        const detail = err?.detail || err?.error?.detail || err?.title || err?.message || 'Failed to delete document index.';
        this.alertService.error('Delete Failed', detail);
      },
    });
  }

  openBulkImportModal(): void {
    this.selectedImportFile.set(null);
    this.importResult.set(null);
    this.importError.set('');
    this.isDraggingFile.set(false);
    this.isBulkImportModalOpen.set(true);
  }

  closeBulkImportModal(): void {
    if (this.isUploadingImport()) return;
    this.isBulkImportModalOpen.set(false);
  }

  downloadImportTemplate(): void {
    this.downloadingTemplate.set(true);
    this.indexService.downloadTemplate().subscribe({
      next: (blob) => {
        this.downloadingTemplate.set(false);
        const now = new Date();
        const dd = String(now.getDate()).padStart(2, '0');
        const mm = String(now.getMonth() + 1).padStart(2, '0');
        const yyyy = now.getFullYear();
        this.triggerBlobDownload(blob, `Document_Index_Bulk_Import_Template_${dd}-${mm}-${yyyy}.xlsx`);
      },
      error: (err) => {
        this.downloadingTemplate.set(false);
        const msg = err?.detail || err?.message || 'Failed to download Excel template.';
        this.alertService.error('Template Download Failed', msg);
      },
    });
  }

  onImportFileChange(event: Event): void {
    const input = event.target as HTMLInputElement;
    if (input.files && input.files.length > 0) {
      this.validateAndSetImportFile(input.files[0]);
    }
  }

  onFileDragOver(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDraggingFile.set(true);
  }

  onFileDragLeave(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDraggingFile.set(false);
  }

  onFileDrop(event: DragEvent): void {
    event.preventDefault();
    event.stopPropagation();
    this.isDraggingFile.set(false);
    if (event.dataTransfer?.files && event.dataTransfer.files.length > 0) {
      this.validateAndSetImportFile(event.dataTransfer.files[0]);
    }
  }

  private validateAndSetImportFile(file: File): void {
    const ext = file.name.substring(file.name.lastIndexOf('.')).toLowerCase();
    if (ext !== '.xlsx' && ext !== '.xls') {
      this.importError.set('Please select a valid Excel spreadsheet file (.xlsx or .xls).');
      this.selectedImportFile.set(null);
      return;
    }
    this.importError.set('');
    this.selectedImportFile.set(file);
  }

  removeSelectedImportFile(): void {
    this.selectedImportFile.set(null);
    this.importError.set('');
  }

  submitBulkImport(): void {
    const file = this.selectedImportFile();
    if (!file) {
      this.importError.set('Please select an Excel file to upload.');
      return;
    }

    this.isUploadingImport.set(true);
    this.importError.set('');
    this.importResult.set(null);

    this.indexService.bulkImport(file).subscribe({
      next: (result) => {
        this.isUploadingImport.set(false);
        this.importResult.set(result);

        // Auto-download updated status spreadsheet with row-by-row status column
        if (result.updatedExcelBase64) {
          this.downloadExcelFromBase64(
            result.updatedExcelBase64,
            result.updatedExcelFileName || 'Document_Index_Status.xlsx'
          );
        }

        const skippedPart = result.skippedCount ? `, ${result.skippedCount} skipped (already exists)` : '';
        if (result.successCount > 0 || (result.skippedCount && result.skippedCount > 0)) {
          this.alertService.success(
            'Import Processed',
            `${result.successCount} created${skippedPart}. Updated status spreadsheet downloaded.`
          );
          this.loadKpis();
          this.loadRecords();
        }

        if (result.failureCount > 0 && result.successCount === 0 && (!result.skippedCount || result.skippedCount === 0)) {
          this.alertService.error(
            'Import Failed',
            `All ${result.failureCount} rows failed validation. Check downloaded status spreadsheet for details.`
          );
        } else if (result.failureCount > 0) {
          this.alertService.warning(
            'Partial Import',
            `${result.successCount} succeeded${skippedPart}, but ${result.failureCount} rows had validation errors.`
          );
        }
      },
      error: (err) => {
        this.isUploadingImport.set(false);
        const detail = err?.detail || err?.error?.detail || err?.title || err?.message || 'Failed to upload and import Excel file.';
        this.importError.set(detail);
        this.alertService.error('Import Failed', detail);
      },
    });
  }

  downloadExcelFromBase64(base64Data: string, filename: string): void {
    try {
      const byteCharacters = atob(base64Data);
      const byteNumbers = new Array(byteCharacters.length);
      for (let i = 0; i < byteCharacters.length; i++) {
        byteNumbers[i] = byteCharacters.charCodeAt(i);
      }
      const byteArray = new Uint8Array(byteNumbers);
      const blob = new Blob([byteArray], {
        type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
      });
      const url = window.URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = filename;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      window.URL.revokeObjectURL(url);
    } catch (e) {
      console.error('Failed to download Base64 Excel:', e);
    }
  }

  downloadUpdatedExcel(): void {
    const res = this.importResult();
    if (res?.updatedExcelBase64) {
      this.downloadExcelFromBase64(
        res.updatedExcelBase64,
        res.updatedExcelFileName || 'Document_Index_Status.xlsx'
      );
    }
  }
}
