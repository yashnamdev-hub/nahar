import { Component, signal, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DialogRef } from '@angular/cdk/dialog';
import { DeedsService, CreateDeedRequest } from '../deeds.service';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../../shared/directives';

@Component({
  selector: 'app-new-deed-dialog',
  standalone: true,
  imports: [FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  templateUrl: './new-deed-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./new-deed-dialog.component.scss'],
})
export class NewDeedDialogComponent {
  // Form fields
  deedNumber = signal('');
  grantorName = signal('');
  granteeName = signal('');
  recordedDate = signal('');
  bookNumber = signal('');
  pageNumber = signal('');
  documentIds = signal<string[]>([]);

  // UI state
  submitting = signal(false);
  error = signal<string | null>(null);
  validationErrors = signal<Record<string, string>>({});

  constructor(
    private readonly dialogRef: DialogRef<boolean>,
    private readonly deedsService: DeedsService
  ) {}

  onSubmit(): void {
    this.validationErrors.set({});
    this.error.set(null);

    // Validate required fields
    const errors: Record<string, string> = {};
    if (!this.deedNumber().trim()) {
      errors['deedNumber'] = 'Deed number is required.';
    }
    if (!this.grantorName().trim()) {
      errors['grantorName'] = 'Grantor name is required.';
    }
    if (!this.granteeName().trim()) {
      errors['granteeName'] = 'Grantee name is required.';
    }
    if (!this.recordedDate()) {
      errors['recordedDate'] = 'Recorded date is required.';
    }

    if (Object.keys(errors).length > 0) {
      this.validationErrors.set(errors);
      return;
    }

    this.submitting.set(true);

    const request: CreateDeedRequest = {
      deedNumber: this.deedNumber().trim(),
      grantorName: this.grantorName().trim(),
      granteeName: this.granteeName().trim(),
      recordedDate: this.recordedDate(),
    };

    if (this.bookNumber().trim()) {
      request.bookNumber = this.bookNumber().trim();
    }
    if (this.pageNumber().trim()) {
      request.pageNumber = this.pageNumber().trim();
    }
    if (this.documentIds().length > 0) {
      request.documentIds = this.documentIds();
    }

    this.deedsService.createDeed(request).subscribe({
      next: () => {
        this.submitting.set(false);
        this.dialogRef.close(true);
      },
      error: (err) => {
        this.error.set(err?.detail || 'Failed to create deed record. Please try again.');
        this.submitting.set(false);
      },
    });
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }

  onFieldChange(field: string): void {
    // Clear specific field error on change
    const current = this.validationErrors();
    if (current[field]) {
      const updated = { ...current };
      delete updated[field];
      this.validationErrors.set(updated);
    }
  }
}
