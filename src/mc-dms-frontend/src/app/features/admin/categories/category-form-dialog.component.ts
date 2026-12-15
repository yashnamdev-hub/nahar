import { Component, Inject, signal, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../../shared/directives';
import { VALIDATION_LIMITS } from '../../../shared/constants';

export interface CategoryFormDialogData {
  mode: 'add' | 'edit';
  category?: {
    id: string;
    name: string;
    description?: string;
  };
}

export interface CategoryFormResult {
  name: string;
  description: string;
}

@Component({
  selector: 'app-category-form-dialog',
  standalone: true,
  imports: [FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h3 class="dialog-title">{{ data.mode === 'add' ? 'Add Category' : 'Edit Category' }}</h3>
        </div>
        <div class="dialog-body">
          <div class="form-group">
            <label class="form-label" for="categoryName">Category Name <span class="required">*</span></label>
            <input
              id="categoryName"
              type="text"
              class="form-input"
              [class.input-error]="nameError()"
              [(ngModel)]="name"
              (ngModelChange)="clearNameError()"
              placeholder="Enter category name"
              appNoWhitespace
              appTrimOnBlur
              [attr.maxlength]="limits.NAME.MAX"
              aria-required="true"
              [attr.aria-invalid]="nameError() ? 'true' : null"
              [attr.aria-describedby]="nameError() ? 'name-error' : null"
            />
            @if (nameError()) {
              <span id="name-error" class="error-text" role="alert">{{ nameError() }}</span>
            }
          </div>
          <div class="form-group">
            <label class="form-label" for="categoryDescription">Description</label>
            <textarea
              id="categoryDescription"
              class="form-input form-textarea"
              [(ngModel)]="description"
              placeholder="Enter category description"
              maxlength="500"
              rows="3"
            ></textarea>
          </div>
        </div>
        <div class="dialog-footer">
          <button class="btn btn-cancel" (click)="onCancel()">Cancel</button>
          <button class="btn btn-confirm" (click)="onSubmit()" [disabled]="submitting()">
            {{ data.mode === 'add' ? 'Add Category' : 'Save Changes' }}
          </button>
        </div>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .dialog-overlay {
      position: fixed;
      inset: 0;
      display: flex;
      align-items: center;
      justify-content: center;
      background-color: rgba(0, 0, 0, 0.5);
      z-index: vars.$z-modal;
      padding: vars.$spacing-md;
    }

    .dialog-container {
      background-color: vars.$bg-card;
      border-radius: vars.$radius-lg;
      box-shadow: vars.$shadow-lg;
      width: 100%;
      max-width: 480px;
      overflow: hidden;
    }

    .dialog-header {
      padding: vars.$spacing-lg vars.$spacing-lg vars.$spacing-sm;
    }

    .dialog-title {
      margin: 0;
      font-size: 18px;
      font-weight: 600;
      color: vars.$text-primary;
    }

    .dialog-body {
      padding: vars.$spacing-sm vars.$spacing-lg vars.$spacing-lg;
    }

    .form-group {
      margin-bottom: vars.$spacing-md;

      &:last-child {
        margin-bottom: 0;
      }
    }

    .form-label {
      display: block;
      font-size: 13px;
      font-weight: 500;
      color: vars.$text-secondary;
      margin-bottom: 6px;
    }

    .required {
      color: vars.$status-rejected;
    }

    .form-input {
      width: 100%;
      padding: 10px 12px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background-color: vars.$bg-card;
      transition: border-color 0.15s ease;
      box-sizing: border-box;

      &:focus {
        outline: none;
        border-color: vars.$accent-blue;
        box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
      }

      &::placeholder {
        color: vars.$text-muted;
      }

      &.input-error {
        border-color: vars.$status-rejected;

        &:focus {
          box-shadow: 0 0 0 3px rgba(239, 68, 68, 0.1);
        }
      }
    }

    .form-textarea {
      resize: vertical;
      min-height: 80px;
    }

    .error-text {
      display: block;
      font-size: 12px;
      color: vars.$status-rejected;
      margin-top: 4px;
    }

    .dialog-footer {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: vars.$spacing-sm;
      padding: vars.$spacing-md vars.$spacing-lg;
      border-top: 1px solid vars.$border-light;
      background-color: vars.$bg-page;
    }

    .btn {
      padding: 8px 20px;
      border: none;
      border-radius: vars.$radius-md;
      font-size: 14px;
      font-weight: 500;
      cursor: pointer;
      transition: all 0.15s ease;
    }

    .btn-cancel {
      background-color: vars.$bg-card;
      border: 1px solid vars.$border-default;
      color: vars.$text-secondary;

      &:hover {
        background-color: vars.$bg-page;
        color: vars.$text-primary;
      }
    }

    .btn-confirm {
      background-color: vars.$accent-blue;
      color: vars.$text-inverse;

      &:hover {
        background-color: vars.$accent-blue-hover;
      }

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }
  `],
})
export class CategoryFormDialogComponent {
  limits = VALIDATION_LIMITS;
  name = '';
  description = '';
  nameError = signal<string>('');
  submitting = signal(false);

  constructor(
    public dialogRef: DialogRef<CategoryFormResult | null>,
    @Inject(DIALOG_DATA) public data: CategoryFormDialogData
  ) {
    if (data.category) {
      this.name = data.category.name;
      this.description = data.category.description ?? '';
    }
  }

  clearNameError(): void {
    this.nameError.set('');
  }

  onSubmit(): void {
    const trimmedName = this.name.trim();

    if (!trimmedName) {
      this.nameError.set('Category name is required.');
      return;
    }

    this.submitting.set(true);
    this.dialogRef.close({
      name: trimmedName,
      description: this.description.trim(),
    });
  }

  onCancel(): void {
    this.dialogRef.close(null);
  }
}
