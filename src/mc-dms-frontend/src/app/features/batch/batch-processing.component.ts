import { Component, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';

import { FileUploadZoneComponent, UploadedFile } from '@shared/components';
import { BatchService, BatchProcessResponse, BatchProcessItem } from './batch.service';

export type FileStatus = 'queued' | 'processing' | 'completed' | 'failed';

export interface BatchFileEntry {
  name: string;
  size: number;
  status: FileStatus;
}

@Component({
  selector: 'app-batch-processing',
  standalone: true,
  imports: [FormsModule, FileUploadZoneComponent],
  templateUrl: './batch-processing.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./batch-processing.component.scss'],
})
export class BatchProcessingComponent {
  // State signals
  language = signal<'english' | 'punjabi' | 'mixed'>('english');
  files = signal<File[]>([]);
  fileEntries = signal<BatchFileEntry[]>([]);
  isProcessing = signal(false);
  batchResult = signal<BatchProcessResponse | null>(null);
  errorMessage = signal('');

  // Computed
  hasFiles = computed(() => this.files().length > 0);
  canProcess = computed(() => this.hasFiles() && !this.isProcessing());

  processedCount = computed(() => {
    const entries = this.fileEntries();
    return entries.filter(
      (e) => e.status === 'completed' || e.status === 'failed'
    ).length;
  });

  totalCount = computed(() => this.fileEntries().length);

  progressPercent = computed(() => {
    const total = this.totalCount();
    if (total === 0) return 0;
    return Math.round((this.processedCount() / total) * 100);
  });

  constructor(private readonly batchService: BatchService) {}

  onFilesSelected(uploaded: UploadedFile[]): void {
    const tiffFiles = uploaded
      .filter((u) => {
        const ext = u.name.split('.').pop()?.toLowerCase();
        return ext === 'tiff' || ext === 'tif';
      });

    if (tiffFiles.length < uploaded.length) {
      this.errorMessage.set('Only TIFF files are accepted for batch processing.');
    } else {
      this.errorMessage.set('');
    }

    this.files.set(tiffFiles.map((u) => u.file));
    this.fileEntries.set(
      tiffFiles.map((u) => ({ name: u.name, size: u.size, status: 'queued' as FileStatus }))
    );
    this.batchResult.set(null);
  }

  onFileRemoved(_index: number): void {
    // FileUploadZoneComponent emits updated list via filesSelected on removal
  }

  onLanguageChange(value: string): void {
    this.language.set(value as 'english' | 'punjabi' | 'mixed');
  }

  startProcessing(): void {
    if (!this.canProcess()) return;

    this.isProcessing.set(true);
    this.errorMessage.set('');
    this.batchResult.set(null);

    // Mark all files as processing
    this.fileEntries.set(
      this.fileEntries().map((entry) => ({ ...entry, status: 'processing' as FileStatus }))
    );

    this.batchService.processBatch(this.files(), this.language()).subscribe({
      next: (response) => {
        this.batchResult.set(response);
        this.updateFileStatuses(response.items);
        this.isProcessing.set(false);
      },
      error: (err) => {
        this.errorMessage.set(err.detail || err.message || 'Batch processing failed');
        this.fileEntries.set(
          this.fileEntries().map((entry) => ({ ...entry, status: 'failed' as FileStatus }))
        );
        this.isProcessing.set(false);
      },
    });
  }

  reset(): void {
    this.files.set([]);
    this.fileEntries.set([]);
    this.batchResult.set(null);
    this.errorMessage.set('');
    this.isProcessing.set(false);
  }

  getStatusClass(status: FileStatus): string {
    switch (status) {
      case 'queued':
        return 'status-queued';
      case 'processing':
        return 'status-processing';
      case 'completed':
        return 'status-completed';
      case 'failed':
        return 'status-failed';
    }
  }

  getStatusLabel(status: FileStatus): string {
    switch (status) {
      case 'queued':
        return 'Queued';
      case 'processing':
        return 'Processing';
      case 'completed':
        return 'Completed';
      case 'failed':
        return 'Failed';
    }
  }

  formatConfidence(confidence: number): string {
    return `${(confidence * 100).toFixed(1)}%`;
  }

  getConfidenceClass(confidence: number): string {
    if (confidence >= 0.9) return 'confidence-high';
    if (confidence >= 0.7) return 'confidence-medium';
    return 'confidence-low';
  }

  formatDuration(ms: number): string {
    if (ms < 1000) return `${ms}ms`;
    const seconds = (ms / 1000).toFixed(1);
    return `${seconds}s`;
  }

  private updateFileStatuses(items: BatchProcessItem[]): void {
    const updated = this.fileEntries().map((entry) => {
      const match = items.find((i) => i.filename === entry.name);
      if (match) {
        return {
          ...entry,
          status: (match.isSuccess ? 'completed' : 'failed') as FileStatus,
        };
      }
      return entry;
    });
    this.fileEntries.set(updated);
  }
}
