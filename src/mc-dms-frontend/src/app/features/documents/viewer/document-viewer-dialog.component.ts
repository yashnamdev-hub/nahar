import { Component, Inject, OnInit, OnDestroy, signal, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { DIALOG_DATA, DialogRef, Dialog } from '@angular/cdk/dialog';
import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';
import { DocumentsService, DocumentSummary, DocumentAuditRecord } from '../documents.service';
import { StatusBadgeComponent, CategoryBadgeComponent, DocumentStatus } from '../../../shared/components';
import { ShareDocumentDialogComponent, ShareDocumentDialogData } from '../share/share-document-dialog.component';

export interface DocumentViewerDialogData {
  documentId: string;
  documentTitle?: string;
  filename?: string;
  fileExtension?: string;
  categoryName?: string;
  status?: string;
}

@Component({
  selector: 'app-document-viewer-dialog',
  standalone: true,
  imports: [CommonModule, StatusBadgeComponent, CategoryBadgeComponent],
  templateUrl: './document-viewer-dialog.component.html',
  styleUrls: ['./document-viewer-dialog.component.scss'],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class DocumentViewerDialogComponent implements OnInit, OnDestroy {
  loading = signal(true);
  error = signal<string | null>(null);

  docMetadata = signal<DocumentSummary | null>(null);
  previewType = signal<'pdf' | 'image' | 'text' | 'office' | 'unsupported'>('unsupported');

  safePdfUrl = signal<SafeResourceUrl | null>(null);
  safeImageUrl = signal<SafeUrl | null>(null);
  textContent = signal<string | null>(null);

  // Document Audit Trail
  showAuditTrail = signal(false);
  auditRecords = signal<DocumentAuditRecord[]>([]);
  loadingAudit = signal(false);

  private objectUrlToRevoke: string | null = null;

  constructor(
    @Inject(DIALOG_DATA) public data: DocumentViewerDialogData,
    private readonly dialogRef: DialogRef<void>,
    private readonly documentsService: DocumentsService,
    private readonly sanitizer: DomSanitizer,
    private readonly dialog: Dialog
  ) {}

  toggleAuditTrail(): void {
    const nextState = !this.showAuditTrail();
    this.showAuditTrail.set(nextState);
    if (nextState && this.auditRecords().length === 0) {
      this.loadAuditTrail();
    }
  }

  loadAuditTrail(): void {
    this.loadingAudit.set(true);
    this.documentsService.getDocumentAuditTrail(this.data.documentId, 1, 50).subscribe({
      next: (res) => {
        this.auditRecords.set(res.items);
        this.loadingAudit.set(false);
      },
      error: () => {
        this.loadingAudit.set(false);
      }
    });
  }

  ngOnInit(): void {
    this.loadDocumentData();
  }

  ngOnDestroy(): void {
    if (this.objectUrlToRevoke) {
      window.URL.revokeObjectURL(this.objectUrlToRevoke);
    }
  }

  private loadDocumentData(): void {
    this.loading.set(true);
    this.error.set(null);

    // Fetch document details and stream blob concurrently
    this.documentsService.getDocument(this.data.documentId).subscribe({
      next: (doc) => {
        this.docMetadata.set(doc);
      },
      error: () => {
        // Fallback to passed dialog data if getDocument metadata fails
      },
    });

    this.documentsService.getDocumentBlob(this.data.documentId, 'view').subscribe({
      next: (blob) => {
        this.processBlob(blob);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to fetch document blob:', err);
        this.error.set('Unable to load document stream. Please check your permissions or try again.');
        this.loading.set(false);
      },
    });
  }

  private processBlob(blob: Blob): void {
    const ext = this.effectiveExtension.toLowerCase().replace('.', '');
    const mime = blob.type.toLowerCase();

    if (ext === 'pdf' || mime.includes('pdf')) {
      this.previewType.set('pdf');
      const url = window.URL.createObjectURL(blob);
      this.objectUrlToRevoke = url;
      this.safePdfUrl.set(this.sanitizer.bypassSecurityTrustResourceUrl(url));
    } else if (['jpg', 'jpeg', 'png', 'gif', 'webp', 'bmp', 'tiff', 'tif'].includes(ext) || mime.includes('image')) {
      this.previewType.set('image');
      const url = window.URL.createObjectURL(blob);
      this.objectUrlToRevoke = url;
      this.safeImageUrl.set(this.sanitizer.bypassSecurityTrustUrl(url));
    } else if (['txt', 'log', 'json', 'csv', 'xml', 'md'].includes(ext) || mime.includes('text')) {
      this.previewType.set('text');
      blob.text().then((text) => this.textContent.set(text));
    } else if (['doc', 'docx', 'xls', 'xlsx', 'ppt', 'pptx'].includes(ext) || mime.includes('word') || mime.includes('sheet') || mime.includes('officedocument')) {
      this.previewType.set('office');
    } else {
      this.previewType.set('unsupported');
    }
  }

  get effectiveTitle(): string {
    return this.docMetadata()?.title || this.data.documentTitle || 'Document Preview';
  }

  get effectiveFilename(): string {
    return this.docMetadata()?.filename || this.data.filename || `document_${this.data.documentId}`;
  }

  get effectiveExtension(): string {
    if (this.docMetadata()?.fileExtension) return this.docMetadata()!.fileExtension;
    if (this.data.fileExtension) return this.data.fileExtension;
    if (this.effectiveFilename.includes('.')) {
      return this.effectiveFilename.split('.').pop() || '';
    }
    return '';
  }

  get categoryName(): string {
    return this.docMetadata()?.categoryName || this.data.categoryName || 'General';
  }

  get categoryColor(): string {
    return this.docMetadata()?.categoryColor || '#3B82F6';
  }

  get documentStatus(): DocumentStatus {
    const rawStatus = this.docMetadata()?.status || this.data.status || 'Active';
    const statusMap: Record<string, DocumentStatus> = {
      active: 'Active',
      pending_review: 'Pending',
      pending: 'Pending',
      archived: 'Archived',
      rejected: 'Rejected',
    };
    return statusMap[rawStatus.toLowerCase()] || 'Active';
  }

  onDownload(): void {
    this.documentsService.downloadDocument(this.data.documentId, this.effectiveFilename);
  }

  onShare(): void {
    this.dialog.open<unknown, ShareDocumentDialogData>(ShareDocumentDialogComponent, {
      data: {
        documentId: this.data.documentId,
        documentTitle: this.effectiveTitle,
      },
    });
  }

  onClose(): void {
    this.dialogRef.close();
  }
}
