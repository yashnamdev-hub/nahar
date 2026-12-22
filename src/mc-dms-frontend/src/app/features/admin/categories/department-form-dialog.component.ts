import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { DepartmentDetail, ZoneLookupOption } from './categories.service';

export interface DepartmentFormDialogData {
  mode: 'create' | 'edit';
  department?: DepartmentDetail;
  zones?: ZoneLookupOption[];
}

export interface DepartmentFormResult {
  name: string;
  code?: string | null;
  zoneId?: number | null;
}

@Component({
  selector: 'app-department-form-dialog',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h3 class="dialog-title">
            {{ isEditMode ? 'Edit Department (Main Category)' : 'Add Department (Main Category)' }}
          </h3>
          <button class="dialog-close" type="button" (click)="onCancel()">&times;</button>
        </div>

        <form [formGroup]="form" (ngSubmit)="onSubmit()">
          <div class="dialog-body">
            <div class="form-group">
              <label for="departmentName" class="form-label">
                Department Name <span class="required">*</span>
              </label>
              <input
                id="departmentName"
                type="text"
                formControlName="name"
                class="form-control"
                maxlength="100"
                placeholder="e.g., Land Acquisition & Legal Title"
                autofocus />
              @if (form.get('name')?.touched && form.get('name')?.errors?.['required']) {
                <span class="field-error">Department name is required.</span>
              } @else if (form.get('name')?.touched && form.get('name')?.errors?.['maxlength']) {
                <span class="field-error">Department name cannot exceed 100 characters.</span>
              }
            </div>

            <div class="form-group">
              <label for="departmentCode" class="form-label">
                Department Code <span class="optional">(optional, auto-generated if empty)</span>
              </label>
              <input
                id="departmentCode"
                type="text"
                formControlName="code"
                class="form-control code-input"
                maxlength="10"
                placeholder="e.g., CAT-11" />
              @if (form.get('code')?.touched && form.get('code')?.errors?.['maxlength']) {
                <span class="field-error">Department code cannot exceed 10 characters.</span>
              }
            </div>

            @if (zones.length > 1) {
              <div class="form-group">
                <label for="departmentZone" class="form-label">
                  Company Name <span class="optional">(optional)</span>
                </label>
                <select id="departmentZone" formControlName="zoneId" class="form-control">
                  <option [ngValue]="null">Default Company</option>
                  @for (zone of zones; track zone.id) {
                    <option [ngValue]="toNumber(zone.id)">{{ zone.name }}</option>
                  }
                </select>
              </div>
            }
          </div>

          <div class="dialog-footer">
            <button type="button" class="btn btn-cancel" (click)="onCancel()">Cancel</button>
            <button
              type="submit"
              class="btn btn-save"
              [disabled]="form.invalid || !form.get('name')?.value?.trim()">
              {{ isEditMode ? 'Update Department' : 'Create Department' }}
            </button>
          </div>
        </form>
      </div>
    </div>
  `,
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
      transition: border-color 0.15s ease;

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

    .field-error {
      font-size: 12px;
      color: vars.$status-rejected;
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

    .btn-save {
      background-color: vars.$primary-navy;
      color: vars.$text-inverse;

      &:hover:not(:disabled) {
        background-color: vars.$primary-navy-light;
      }

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }
  `],
})
export class DepartmentFormDialogComponent {
  form: FormGroup;
  readonly isEditMode: boolean;
  readonly zones: ZoneLookupOption[];

  constructor(
    public dialogRef: DialogRef<DepartmentFormResult>,
    @Inject(DIALOG_DATA) public data: DepartmentFormDialogData,
    private readonly fb: FormBuilder
  ) {
    this.isEditMode = data.mode === 'edit';
    this.zones = data.zones ?? [];
    const dept = data.department;

    this.form = this.fb.group({
      name: [dept?.name || '', [Validators.required, Validators.maxLength(100)]],
      code: [dept?.code || '', [Validators.maxLength(10)]],
      zoneId: [dept?.zoneId ?? null],
    });
  }

  toNumber(id: number | string): number {
    return Number(id);
  }

  onSubmit(): void {
    const rawName = (this.form.get('name')?.value ?? '').trim();
    if (!rawName || this.form.invalid) return;

    const rawCode = (this.form.get('code')?.value ?? '').trim().toUpperCase();
    const zoneVal = this.form.get('zoneId')?.value;

    this.dialogRef.close({
      name: rawName,
      code: rawCode ? rawCode : null,
      zoneId: zoneVal ? Number(zoneVal) : null,
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }
}
