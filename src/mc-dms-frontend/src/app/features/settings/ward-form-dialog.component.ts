import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DialogRef, DIALOG_DATA } from '@angular/cdk/dialog';
import { NoWhitespaceDirective, TrimOnBlurDirective } from '../../shared/directives';
import { VALIDATION_LIMITS } from '../../shared/constants';

export interface WardFormDialogData {
  mode: 'add' | 'edit';
  ward?: {
    id: string;
    name: string;
    wardNumber: number;
    zoneId: string;
  };
  zones: { id: string; name: string }[];
}

export interface WardFormResult {
  name: string;
  wardNumber: number;
  zoneId: string;
}

@Component({
  selector: 'app-ward-form-dialog',
  standalone: true,
  imports: [FormsModule, NoWhitespaceDirective, TrimOnBlurDirective],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h2 class="dialog-title">{{ data.mode === 'add' ? 'Add Block' : 'Edit Block' }}</h2>
          <button class="dialog-close" (click)="onCancel()" aria-label="Close dialog">&times;</button>
        </div>
    
        <div class="dialog-body">
          <div class="form-group">
            <label for="wardName" class="form-label">Block Name</label>
            <input
              id="wardName"
              type="text"
              class="form-input"
              [(ngModel)]="formData.name"
              placeholder="Enter block name"
              appNoWhitespace
              appTrimOnBlur
              [attr.maxlength]="limits.NAME.MAX"
              required
              />
          </div>
    
          <div class="form-group">
            <label for="wardNumber" class="form-label">Block Number</label>
            <input
              id="wardNumber"
              type="number"
              class="form-input"
              [(ngModel)]="formData.wardNumber"
              placeholder="Enter block number"
              min="1"
              max="999"
              required
              />
          </div>
    
          @if (data.mode === 'add') {
            <div class="form-group">
              <label for="zoneId" class="form-label">Zone</label>
              <select
                id="zoneId"
                class="form-input"
                [(ngModel)]="formData.zoneId"
                required
                >
                <option value="" disabled>Select a zone</option>
                @for (zone of data.zones; track zone) {
                  <option [value]="zone.id">
                    {{ zone.name }}
                  </option>
                }
              </select>
            </div>
          }
        </div>
    
        <div class="dialog-footer">
          <button class="btn-cancel" (click)="onCancel()">Cancel</button>
          <button class="btn-submit" (click)="onSubmit()" [disabled]="!isValid()">
            {{ data.mode === 'add' ? 'Create Block' : 'Update Block' }}
          </button>
        </div>
      </div>
    </div>
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    .dialog-overlay {
      position: fixed;
      inset: 0;
      background-color: rgba(0, 0, 0, 0.5);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 200;
    }

    .dialog-container {
      background: #ffffff;
      border-radius: 12px;
      width: 100%;
      max-width: 480px;
      box-shadow: 0 20px 60px rgba(0, 0, 0, 0.15);
    }

    .dialog-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 24px 24px 0;
    }

    .dialog-title {
      font-family: 'Georgia', serif;
      font-size: 20px;
      font-weight: 700;
      color: #1e293b;
      margin: 0;
    }

    .dialog-close {
      background: none;
      border: none;
      font-size: 24px;
      color: #64748b;
      cursor: pointer;
      padding: 4px 8px;
      border-radius: 4px;

      &:hover {
        background-color: #f1f5f9;
        color: #1e293b;
      }
    }

    .dialog-body {
      padding: 24px;
    }

    .form-group {
      margin-bottom: 16px;
    }

    .form-label {
      display: block;
      font-size: 13px;
      font-weight: 600;
      color: #1e293b;
      margin-bottom: 6px;
    }

    .form-input {
      width: 100%;
      padding: 10px 14px;
      border: 1px solid #e2e8f0;
      border-radius: 8px;
      font-size: 14px;
      color: #1e293b;
      background: #ffffff;
      transition: border-color 0.15s ease;
      box-sizing: border-box;

      &:focus {
        outline: none;
        border-color: #3B82F6;
        box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
      }

      &::placeholder {
        color: #94a3b8;
      }
    }

    select.form-input {
      appearance: none;
      background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='12' viewBox='0 0 12 12'%3E%3Cpath fill='%2364748b' d='M6 8L1 3h10z'/%3E%3C/svg%3E");
      background-repeat: no-repeat;
      background-position: right 14px center;
      padding-right: 36px;
    }

    .dialog-footer {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: 12px;
      padding: 0 24px 24px;
    }

    .btn-cancel {
      padding: 10px 20px;
      border: 1px solid #e2e8f0;
      border-radius: 8px;
      background: #ffffff;
      color: #64748b;
      font-size: 14px;
      font-weight: 500;
      cursor: pointer;
      transition: all 0.15s ease;

      &:hover {
        border-color: #cbd5e1;
        color: #1e293b;
      }
    }

    .btn-submit {
      padding: 10px 20px;
      border: none;
      border-radius: 8px;
      background-color: #1a2332;
      color: #ffffff;
      font-size: 14px;
      font-weight: 600;
      cursor: pointer;
      transition: background-color 0.15s ease;

      &:hover:not(:disabled) {
        background-color: #2a3a4d;
      }

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }
  `],
})
export class WardFormDialogComponent {
  limits = VALIDATION_LIMITS;
  formData: WardFormResult;

  constructor(
    private readonly dialogRef: DialogRef<WardFormResult | null>,
    @Inject(DIALOG_DATA) public data: WardFormDialogData
  ) {
    this.formData = {
      name: data.ward?.name ?? '',
      wardNumber: data.ward?.wardNumber ?? 1,
      zoneId: data.ward?.zoneId ?? '',
    };
  }

  isValid(): boolean {
    if (!this.formData.name.trim()) return false;
    if (this.formData.name.trim().length > this.limits.NAME.MAX) return false;
    if (!this.formData.wardNumber || this.formData.wardNumber < 1) return false;
    if (this.data.mode === 'add' && !this.formData.zoneId) return false;
    return true;
  }

  onSubmit(): void {
    if (this.isValid()) {
      this.dialogRef.close({
        ...this.formData,
        name: this.formData.name.trim(),
      });
    }
  }

  onCancel(): void {
    this.dialogRef.close(null);
  }
}
