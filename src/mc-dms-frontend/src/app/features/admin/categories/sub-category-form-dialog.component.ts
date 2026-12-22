import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../../shared/directives';
import { VALIDATION_LIMITS } from '../../../shared/constants';
import { CategoryDetail, SubCategoryDetail } from './categories.service';

export interface SubCategoryFormDialogData {
  mode: 'create' | 'edit';
  subCategory?: SubCategoryDetail;
  categories: CategoryDetail[];
  defaultCategoryId?: number | null;
}

export interface SubCategoryFormResult {
  name: string;
  description?: string;
  categoryId: number;
}

@Component({
  selector: 'app-sub-category-form-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h3 class="dialog-title">
            {{ isEditMode ? 'Edit Sub-Category' : 'Add Sub-Category' }}
          </h3>
          <button class="dialog-close" type="button" (click)="onCancel()">&times;</button>
        </div>

        <form (ngSubmit)="onSave()" #subCatForm="ngForm">
          <div class="dialog-body">
            <div class="form-group">
              <label for="subCatCategory" class="form-label">
                Category <span class="required">*</span>
              </label>
              <select
                id="subCatCategory"
                name="categoryId"
                [(ngModel)]="categoryId"
                required
                class="form-control">
                <option [ngValue]="null" disabled>Select a category</option>
                @for (cat of data.categories; track cat.id) {
                  <option [ngValue]="cat.id">
                    {{ cat.departmentName ? cat.departmentName + ' — ' : '' }}{{ cat.name }}
                  </option>
                }
              </select>
            </div>

            <div class="form-group">
              <label for="subCatName" class="form-label">
                Sub-Category Name <span class="required">*</span>
              </label>
              <input
                id="subCatName"
                name="name"
                type="text"
                [(ngModel)]="name"
                required
                appNoWhitespace
                appTrimOnBlur
                maxlength="150"
                class="form-control"
                placeholder="e.g., Title Document" />
            </div>

            <div class="form-group">
              <label for="subCatDescription" class="form-label">
                Description <span class="optional">(optional)</span>
              </label>
              <textarea
                id="subCatDescription"
                name="description"
                [(ngModel)]="description"
                rows="3"
                appTrimOnBlur
                [attr.maxlength]="limits.DESCRIPTION.MAX"
                class="form-control form-textarea"
                placeholder="Brief notes about documents in this sub-category"></textarea>
            </div>
          </div>

          <div class="dialog-footer">
            <button type="button" class="btn btn-cancel" (click)="onCancel()">Cancel</button>
            <button
              type="submit"
              class="btn btn-save"
              [disabled]="!name.trim() || !categoryId || !subCatForm.valid">
              {{ isEditMode ? 'Update Sub-Category' : 'Create Sub-Category' }}
            </button>
          </div>
        </form>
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
      max-width: 500px;
      overflow: hidden;
    }

    .dialog-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: vars.$spacing-lg;
      border-bottom: 1px solid vars.$border-light;
    }

    .dialog-title {
      margin: 0;
      font-size: 18px;
      font-weight: 600;
      color: vars.$text-primary;
    }

    .dialog-close {
      background: none;
      border: none;
      font-size: 22px;
      color: vars.$text-muted;
      cursor: pointer;
      padding: 0 4px;
      line-height: 1;
    }

    .dialog-body {
      padding: vars.$spacing-lg;
      display: flex;
      flex-direction: column;
      gap: vars.$spacing-md;
    }

    .form-group {
      display: flex;
      flex-direction: column;
      gap: 6px;
    }

    .form-label {
      font-size: 13px;
      font-weight: 600;
      color: vars.$text-secondary;

      .required { color: vars.$status-rejected; }
      .optional { font-weight: 400; color: vars.$text-muted; font-size: 12px; }
    }

    .form-control {
      padding: 9px 12px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background-color: vars.$bg-card;
      font-family: inherit;

      &:focus {
        outline: none;
        border-color: vars.$accent-blue;
        box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
      }
    }

    .form-textarea {
      resize: vertical;
      min-height: 76px;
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
      padding: 9px 20px;
      border: none;
      border-radius: vars.$radius-md;
      font-size: 14px;
      font-weight: 500;
      cursor: pointer;
    }

    .btn-cancel {
      background-color: vars.$bg-card;
      border: 1px solid vars.$border-default;
      color: vars.$text-secondary;
    }

    .btn-save {
      background-color: vars.$primary-navy;
      color: vars.$text-inverse;

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }
  `],
})
export class SubCategoryFormDialogComponent {
  readonly limits = VALIDATION_LIMITS;
  readonly isEditMode: boolean;

  name = '';
  description = '';
  categoryId: number | null = null;

  constructor(
    public dialogRef: DialogRef<SubCategoryFormResult>,
    @Inject(DIALOG_DATA) public data: SubCategoryFormDialogData
  ) {
    this.isEditMode = data.mode === 'edit';
    if (data.subCategory) {
      this.name = data.subCategory.name;
      this.description = data.subCategory.description || '';
      this.categoryId = data.subCategory.categoryId;
    } else {
      this.categoryId = data.defaultCategoryId ?? data.categories[0]?.id ?? null;
    }
  }

  onSave(): void {
    const trimmedName = this.name.trim();
    if (!trimmedName || !this.categoryId) return;

    this.dialogRef.close({
      name: trimmedName,
      description: this.description.trim() || undefined,
      categoryId: Number(this.categoryId),
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }
}
