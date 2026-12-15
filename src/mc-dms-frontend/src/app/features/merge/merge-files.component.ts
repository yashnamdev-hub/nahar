import { Component, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { TrimOnBlurDirective } from '../../shared/directives';

import { MergeService, MergeResponse } from './merge.service';

type MergeStatus = 'idle' | 'loading' | 'success' | 'error';

@Component({
  selector: 'app-merge-files',
  standalone: true,
  imports: [FormsModule, TrimOnBlurDirective],
  templateUrl: './merge-files.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./merge-files.component.scss'],
})
export class MergeFilesComponent {
  // Input state
  documentIdsInput = signal('');
  outputTitle = signal('');

  // Processing state
  mergeStatus = signal<MergeStatus>('idle');
  mergeResult = signal<MergeResponse | null>(null);
  mergeError = signal('');

  // Parsed document IDs as ordered list
  documentIds = computed(() => {
    const raw = this.documentIdsInput();
    if (!raw.trim()) return [];
    return raw
      .split(/[\n,]+/)
      .map((id) => id.trim())
      .filter((id) => id.length > 0);
  });

  hasDocumentIds = computed(() => this.documentIds().length >= 2);
  documentCount = computed(() => this.documentIds().length);

  constructor(private readonly mergeService: MergeService) {}

  onDocumentIdsChange(value: string): void {
    this.documentIdsInput.set(value);
  }

  onOutputTitleChange(value: string): void {
    this.outputTitle.set(value);
  }

  moveUp(index: number): void {
    if (index <= 0) return;
    const ids = this.documentIds();
    const lines = [...ids];
    [lines[index - 1], lines[index]] = [lines[index], lines[index - 1]];
    this.documentIdsInput.set(lines.join('\n'));
  }

  moveDown(index: number): void {
    const ids = this.documentIds();
    if (index >= ids.length - 1) return;
    const lines = [...ids];
    [lines[index], lines[index + 1]] = [lines[index + 1], lines[index]];
    this.documentIdsInput.set(lines.join('\n'));
  }

  removeItem(index: number): void {
    const ids = this.documentIds();
    const lines = ids.filter((_, i) => i !== index);
    this.documentIdsInput.set(lines.join('\n'));
  }

  merge(): void {
    if (!this.hasDocumentIds()) return;

    this.mergeStatus.set('loading');
    this.mergeError.set('');
    this.mergeResult.set(null);

    const request = {
      documentIds: this.documentIds(),
      outputTitle: this.outputTitle().trim() || undefined,
    };

    this.mergeService.mergeDocuments(request).subscribe({
      next: (response) => {
        this.mergeResult.set(response);
        this.mergeStatus.set('success');
      },
      error: (err) => {
        this.mergeError.set(err.detail || 'Merge operation failed');
        this.mergeStatus.set('error');
      },
    });
  }

  reset(): void {
    this.documentIdsInput.set('');
    this.outputTitle.set('');
    this.mergeStatus.set('idle');
    this.mergeResult.set(null);
    this.mergeError.set('');
  }

  formatFileSize(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
  }
}
