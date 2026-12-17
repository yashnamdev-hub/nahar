import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DialogRef, DIALOG_DATA } from '@angular/cdk/dialog';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../shared/directives';
import { ZoneDetail, Ward } from './settings.service';

export interface WardFormDialogData {
  mode: 'add' | 'edit';
  ward?: Ward;
  zones: ZoneDetail[];
  defaultZoneId?: number | null;
}

export interface WardFormResult {
  name: string;
  wardNumber: number;
  zoneId: number;
}

@Component({
  selector: 'app-ward-form-dialog',
  standalone: true,
  imports: [CommonModule, FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h2 class="dialog-title">{{ isEditMode ? 'Edit Block' : 'Add Block' }}</h2>
          <button class="dialog-close" type="button" (click)="onCancel()" aria-label="Close dialog">&times;</button>
        </div>

        <form (ngSubmit)="onSubmit()" #wardForm="ngForm">
          <div class="dialog-body">
            <div class="form-group">
              <label for="zoneId" class="form-label">
                Zone <span class="required">*</span>
              </label>
              <select
                id="zoneId"
                name="zoneId"
                class="form-control"
                [(ngModel)]="zoneId"
                required>
                <option [ngValue]="null" disabled>Select a zone</option>
                @for (zone of data.zones; track zone.id) {
                  <option [ngValue]="zone.id">
                    {{ zone.code ? '[' + zone.code + '] ' : '' }}{{ zone.name }}
                  </option>
                }
              </select>
            </div>

            <div class="form-group">
              <label for="wardNumber" class="form-label">
                Block Number <span class="required">*</span>
              </label>
              <input
                id="wardNumber"
                name="wardNumber"
                type="number"
                class="form-control"
                [(ngModel)]="wardNumber"
                placeholder="e.g., 1"
                min="1"
                max="9999"
                required />
            </div>

            <div class="form-group">
              <label for="wardName" class="form-label">
                Block Name <span class="required">*</span>
              </label>
              <input
                id="wardName"
                name="name"
                type="text"
                class="form-control"
                [(ngModel)]="name"
                placeholder="e.g., Block A / Sector 1"
                appNoWhitespace
                appTrimOnBlur
                maxlength="100"
                required />
            </div>
          </div>

          <div class="dialog-footer">
            <button type="button" class="btn btn-cancel" (click)="onCancel()">Cancel</button>
            <button
              type="submit"
              class="btn btn-save"
              [disabled]="!name.trim() || !zoneId || !wardNumber || wardNumber < 1 || !wardForm.valid">
              {{ isEditMode ? 'Update Block' : 'Create Block' }}
            </button>
          </div>
        </form>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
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
export class WardFormDialogComponent {
  readonly isEditMode: boolean;
  name = '';
  wardNumber: number | null = 1;
  zoneId: number | null = null;

  constructor(
    public dialogRef: DialogRef<WardFormResult>,
    @Inject(DIALOG_DATA) public data: WardFormDialogData
  ) {
    this.isEditMode = data.mode === 'edit';
    if (data.ward) {
      this.name = data.ward.name;
      this.wardNumber = data.ward.wardNumber;
      this.zoneId = data.ward.zoneId;
    } else {
      this.zoneId = data.defaultZoneId ?? data.zones[0]?.id ?? null;
    }
  }

  onSubmit(): void {
    const trimmedName = this.name.trim();
    if (!trimmedName || !this.zoneId || !this.wardNumber || this.wardNumber < 1) return;

    this.dialogRef.close({
      name: trimmedName,
      wardNumber: Number(this.wardNumber),
      zoneId: Number(this.zoneId),
    });
  }

  onCancel(): void {
    this.dialogRef.close();
  }
}
