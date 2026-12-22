import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../shared/directives';
import { ZoneDetail } from './settings.service';

export interface ZoneFormDialogData {
  mode: 'add' | 'edit';
  zone?: ZoneDetail;
}

export interface ZoneFormResult {
  name: string;
  code?: string | null;
}

@Component({
  selector: 'app-zone-form-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h2 class="dialog-title">{{ isEditMode ? 'Edit Company' : 'Add Company' }}</h2>
          <button class="dialog-close" type="button" (click)="onCancel()" aria-label="Close dialog">&times;</button>
        </div>

        <form (ngSubmit)="onSubmit()" #zoneForm="ngForm">
          <div class="dialog-body">
            <div class="form-group">
              <label for="zoneName" class="form-label">
                Company Name <span class="required">*</span>
              </label>
              <input
                id="zoneName"
                name="name"
                type="text"
                class="form-control"
                [(ngModel)]="name"
                placeholder="e.g., Nahar Builders Ltd"
                appNoWhitespace
                appTrimOnBlur
                maxlength="100"
                required />
            </div>

            <div class="form-group">
              <label for="zoneCode" class="form-label">
                Company Code <span class="optional">(optional, auto-generated if empty)</span>
              </label>
              <input
                id="zoneCode"
                name="code"
                type="text"
                class="form-control code-input"
                [(ngModel)]="code"
                placeholder="e.g., CMP-01"
                appTrimOnBlur
                maxlength="10" />
            </div>
          </div>

          <div class="dialog-footer">
            <button type="button" class="btn btn-cancel" (click)="onCancel()">Cancel</button>
            <button
              type="submit"
              class="btn btn-save"
              [disabled]="!name.trim() || !zoneForm.valid">
              {{ isEditMode ? 'Update Company' : 'Create Company' }}
            </button>
          </div>
        </form>
      </div>
    </div>
  `,
  styles: [`
    @use '../../../styles/variables' as vars;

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
      max-width: 460px;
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

      &:hover {
        color: vars.$text-primary;
      }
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

      .required {
        color: vars.$status-rejected;
      }

      .optional {
        font-weight: 400;
        color: vars.$text-muted;
        font-size: 12px;
      }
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

    .code-input {
      text-transform: uppercase;
      font-family: monospace;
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
export class ZoneFormDialogComponent {
  readonly isEditMode: boolean;
  name = '';
  code = '';

  constructor(
    public dialogRef: DialogRef<ZoneFormResult>,
    @Inject(DIALOG_DATA) public data: ZoneFormDialogData
  ) {
    this.isEditMode = data.mode === 'edit';
    if (data.zone) {
      this.name = data.zone.name;
      this.code = data.zone.code || '';
    }
  }

  onSubmit(): void {
    const trimmedName = this.name.trim();
    if (!trimmedName) return;

    const trimmedCode = this.code.trim().toUpperCase();
    this.dialogRef.close({
      name: trimmedName,
      code: trimmedCode ? trimmedCode : null,
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }
}
