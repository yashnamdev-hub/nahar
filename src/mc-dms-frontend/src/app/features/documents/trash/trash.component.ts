import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Dialog } from '@angular/cdk/dialog';
import { DocumentsService, TrashedDocument } from '../documents.service';
import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components';
import { OtpDialogComponent, OtpDialogData, OtpDialogResult } from './otp-dialog/otp-dialog.component';

@Component({
  selector: 'app-trash',
  standalone: true,
  imports: [CommonModule, DateFormatPipe],
  templateUrl: './trash.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./trash.component.scss'],
})
export class TrashComponent implements OnInit {
  private readonly RETENTION_DAYS = 90;

  documents = signal<TrashedDocument[]>([]);
  loading = signal(true);
  totalRecords = signal(0);
  currentPage = signal(1);
  pageSize = signal(20);
  restoringId = signal<string | null>(null);
  deletingId = signal<string | null>(null);

  totalPages = computed(() => Math.ceil(this.totalRecords() / this.pageSize()) || 1);

  isEmpty = computed(() => !this.loading() && this.documents().length === 0);

  constructor(
    private readonly documentsService: DocumentsService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadTrash();
  }

  getDaysRemaining(deletedAt: string): number {
    const deletedDate = new Date(deletedAt);
    const today = new Date();
    const diffMs = today.getTime() - deletedDate.getTime();
    const diffDays = Math.floor(diffMs / (1000 * 60 * 60 * 24));
    return Math.max(0, this.RETENTION_DAYS - diffDays);
  }

  getRetentionPercentage(deletedAt: string): number {
    const remaining = this.getDaysRemaining(deletedAt);
    return (remaining / this.RETENTION_DAYS) * 100;
  }

  getRetentionClass(deletedAt: string): string {
    const remaining = this.getDaysRemaining(deletedAt);
    if (remaining <= 7) return 'critical';
    if (remaining <= 30) return 'warning';
    return 'safe';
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

  onRestore(doc: TrashedDocument): void {
    this.restoringId.set(doc.id);
    this.documentsService.restoreDocument(doc.id).subscribe({
      next: () => {
        this.restoringId.set(null);
        this.loadTrash();
      },
      error: () => {
        this.restoringId.set(null);
      },
    });
  }

  onPermanentDelete(doc: TrashedDocument): void {
    const dialogRef = this.dialog.open<OtpDialogResult>(OtpDialogComponent, {
      data: {
        title: 'Permanent Deletion',
        message: `You are about to permanently delete "${doc.title}". This action cannot be undone. Enter your OTP code to confirm.`,
      } as OtpDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (result?.confirmed && result.otpCode) {
        this.deletingId.set(doc.id);
        this.documentsService.permanentDeleteDocument(doc.id, result.otpCode).subscribe({
          next: () => {
            this.deletingId.set(null);
            this.loadTrash();
          },
          error: () => {
            this.deletingId.set(null);
          },
        });
      }
    });
  }

  onPageChange(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.currentPage.set(page);
    this.loadTrash();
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

  private loadTrash(): void {
    this.loading.set(true);
    this.documentsService
      .getTrashedDocuments(this.currentPage(), this.pageSize())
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
