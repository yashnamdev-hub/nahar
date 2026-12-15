import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Router } from '@angular/router';
import { Dialog } from '@angular/cdk/dialog';
import {
  SearchBarComponent,
  FilterDropdown,
  SearchEvent,
  CategoryBadgeComponent,
} from '../../../shared/components';
import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';
import { AuthService } from '../../../core/services/auth.service';
import { ExportService, ExportColumn } from '../../../core/services/export.service';
import { DocumentsService, DocumentSummary, Category } from '../documents.service';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../viewer/document-viewer-dialog.component';
import { ShareDocumentDialogComponent, ShareDocumentDialogData } from '../share/share-document-dialog.component';

export interface DigitizationStatusBadge {
  label: string;
  cssClass: string;
  icon: string;
}

@Component({
  selector: 'app-document-register',
  standalone: true,
  imports: [
    CommonModule,
    SearchBarComponent,
    CategoryBadgeComponent,
    DateFormatPipe,
  ],
  templateUrl: './document-register.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./document-register.component.scss'],
})
export class DocumentRegisterComponent implements OnInit {
  documents = signal<DocumentSummary[]>([]);
  categories = signal<Category[]>([]);
  loading = signal(true);

  totalRecords = signal(0);
  currentPage = signal(1);
  pageSize = signal(20);

  searchQuery = signal('');
  categoryFilter = signal('');
  statusFilter = signal('Approved');

  totalPages = computed(() => Math.ceil(this.totalRecords() / this.pageSize()) || 1);

  filterDropdowns = computed<FilterDropdown[]>(() => {
    const cats = this.categories();
    const currentStatus = this.statusFilter();
    const currentCategory = this.categoryFilter();
    return [
      {
        key: 'category',
        label: 'All Categories',
        value: currentCategory,
        options: cats.map(c => ({ label: c.name, value: c.id })),
      },
      {
        key: 'status',
        label: 'All Statuses',
        value: currentStatus,
        options: [
          { label: 'Pending Metadata', value: 'Pending Metadata' },
          { label: 'Pending Agency Check', value: 'Pending Agency Check' },
          { label: 'Under Agency Review', value: 'Under Agency Review' },
          { label: 'Pending Dept Check', value: 'Pending Department Check' },
          { label: 'Under Dept Review', value: 'Under Department Review' },
          { label: 'Approved', value: 'Approved' },
          { label: 'Reverted', value: 'Rejected' },
        ],
      },
    ];
  });

  canCreate = computed(() => this.authService.canCreateDocument());

  constructor(
    private readonly documentsService: DocumentsService,
    private readonly authService: AuthService,
    private readonly exportService: ExportService,
    private readonly router: Router,
    private readonly dialog: Dialog
  ) {}

  onExportXml(): void {
    const docs = this.documents();
    if (!docs || docs.length === 0) {
      alert('No document records available to export.');
      return;
    }

    const columns: ExportColumn[] = [
      { key: 'id', label: 'Document_ID' },
      { key: 'title', label: 'Title' },
      { key: 'filename', label: 'Filename' },
      { key: 'fileNumber', label: 'File_Number' },
      { key: 'categoryName', label: 'Category' },
      { key: 'digitizationStatus', label: 'Digitization_Status' },
      { key: 'status', label: 'Status' },
      { key: 'fileSizeBytes', label: 'File_Size_Bytes' },
      { key: 'createdAt', label: 'Created_At' },
      { key: 'uploaderName', label: 'Uploaded_By' }
    ];

    this.exportService.exportToXml(
      docs,
      'Nahar_DocumentRegister_Export',
      'DocumentRegisterExport',
      'Document',
      columns
    );
  }

  ngOnInit(): void {
    this.loadCategories();
    this.loadDocuments();
  }

  onSearch(event: SearchEvent): void {
    this.searchQuery.set(event.query);
    this.categoryFilter.set(event.filters['category'] || '');
    this.statusFilter.set(event.filters['status'] || '');
    this.currentPage.set(1);
    this.loadDocuments();
  }

  onPageChange(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.currentPage.set(page);
    this.loadDocuments();
  }

  onRefresh(): void {
    this.loadDocuments();
  }

  onUploadDocument(): void {
    this.router.navigate(['/documents/upload']);
  }

  getDigitizationStatusBadge(doc: DocumentSummary): DigitizationStatusBadge {
    const raw = (doc.digitizationStatus || doc.status || 'Pending').trim();
    const lower = raw.toLowerCase();

    if (lower.includes('pending metadata')) {
      return { label: 'Pending Metadata', cssClass: 'status-pending-metadata', icon: 'fa-solid fa-file-pen' };
    }
    if (lower.includes('pending agency') || lower === 'pending_agency_check') {
      return { label: 'Pending Agency Check', cssClass: 'status-pending-agency', icon: 'fa-solid fa-clipboard-check' };
    }
    if (lower.includes('under agency') || lower === 'under_agency_review') {
      return { label: 'Under Agency Review', cssClass: 'status-under-agency', icon: 'fa-solid fa-magnifying-glass' };
    }
    if (lower.includes('agency approved') || lower.includes('pending dept') || lower.includes('pending department')) {
      return { label: 'Pending Dept Check', cssClass: 'status-pending-dept', icon: 'fa-solid fa-building-circle-check' };
    }
    if (lower.includes('under dept') || lower.includes('under department')) {
      return { label: 'Under Dept Review', cssClass: 'status-under-dept', icon: 'fa-solid fa-user-check' };
    }
    if (lower.includes('approved') || lower === 'active') {
      return { label: 'Approved', cssClass: 'status-approved', icon: 'fa-solid fa-circle-check' };
    }
    if (lower.includes('reject') || lower.includes('revert')) {
      const label = raw.includes('Agency')
        ? 'Agency Reverted'
        : (raw.includes('Dept') || raw.includes('Department') ? 'Dept Reverted' : 'Reverted');
      return { label, cssClass: 'status-rejected', icon: 'fa-solid fa-rotate-left' };
    }
    return { label: raw, cssClass: 'status-default', icon: 'fa-solid fa-circle-info' };
  }

  formatFileSize(bytes?: number): string {
    if (!bytes || bytes <= 0) return '';
    const units = ['B', 'KB', 'MB', 'GB'];
    let size = bytes;
    let unitIdx = 0;
    while (size >= 1024 && unitIdx < units.length - 1) {
      size /= 1024;
      unitIdx++;
    }
    return `${size.toFixed(unitIdx === 0 ? 0 : 1)} ${units[unitIdx]}`;
  }

  onAction(action: string, doc: DocumentSummary): void {
    if (action === 'view') {
      this.openViewerDialog(doc);
    } else if (action === 'share') {
      this.openShareDialog(doc);
    }
  }

  private openShareDialog(doc: DocumentSummary): void {
    this.dialog.open<unknown, ShareDocumentDialogData>(ShareDocumentDialogComponent, {
      data: {
        documentId: doc.id,
        documentTitle: doc.title || doc.filename,
      },
    });
  }

  private openViewerDialog(doc: DocumentSummary): void {
    this.dialog.open<unknown, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: doc.id,
        documentTitle: doc.title,
        filename: doc.filename,
        fileExtension: doc.fileExtension,
        categoryName: doc.categoryName,
        status: doc.digitizationStatus || doc.status,
      },
    });
  }

  getFileIcon(extension: string): string {
    const ext = (extension || '').toLowerCase().replace('.', '');
    switch (ext) {
      case 'pdf':
        return '📄';
      case 'doc':
      case 'docx':
        return '📝';
      case 'jpg':
      case 'jpeg':
      case 'png':
      case 'tiff':
      case 'tif':
        return '🖼️';
      case 'xls':
      case 'xlsx':
        return '📊';
      default:
        return '📎';
    }
  }

  get visiblePages(): number[] {
    const pages: number[] = [];
    const maxVisible = 5;
    const total = this.totalPages();
    const current = this.currentPage();
    let start = Math.max(1, current - Math.floor(maxVisible / 2));
    const end = Math.min(total, start + maxVisible - 1);

    if (end - start < maxVisible - 1) {
      start = Math.max(1, end - maxVisible + 1);
    }

    for (let i = start; i <= end; i++) {
      pages.push(i);
    }
    return pages;
  }

  get startRecord(): number {
    return (this.currentPage() - 1) * this.pageSize() + 1;
  }

  get endRecord(): number {
    return Math.min(this.currentPage() * this.pageSize(), this.totalRecords());
  }

  private loadCategories(): void {
    this.documentsService.getCategories().subscribe({
      next: (cats) => this.categories.set(cats),
      error: () => this.categories.set([]),
    });
  }

  private loadDocuments(): void {
    this.loading.set(true);
    this.documentsService
      .getDocuments({
        page: this.currentPage(),
        pageSize: this.pageSize(),
        search: this.searchQuery() || undefined,
        categoryId: this.categoryFilter() || undefined,
        status: this.statusFilter() || undefined,
      })
      .subscribe({
        next: (result) => {
          this.documents.set(result.items);
          this.totalRecords.set(result.totalCount);
          this.loading.set(false);
        },
        error: () => {
          this.documents.set([]);
          this.totalRecords.set(0);
          this.loading.set(false);
        },
      });
  }
}
