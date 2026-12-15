import { Component, Inject, ChangeDetectionStrategy } from '@angular/core';

import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';

export interface ConfirmDialogData {
  title: string;
  message: string;
  confirmText?: string;
  cancelText?: string;
  confirmColor?: 'primary' | 'danger';
}

@Component({
  selector: 'app-confirm-dialog',
  standalone: true,
  imports: [],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h3 class="dialog-title">{{ data.title }}</h3>
        </div>
        <div class="dialog-body">
          <p class="dialog-message">{{ data.message }}</p>
        </div>
        <div class="dialog-footer">
          <button class="btn btn-cancel" (click)="onCancel()">
            {{ data.cancelText || 'Cancel' }}
          </button>
          <button
            class="btn btn-confirm"
            [class.btn-danger]="data.confirmColor === 'danger'"
            (click)="onConfirm()">
            {{ data.confirmText || 'Confirm' }}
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
      max-width: 420px;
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

    .dialog-message {
      margin: 0;
      font-size: 14px;
      color: vars.$text-secondary;
      line-height: 1.5;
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

      &.btn-danger {
        background-color: vars.$status-rejected;

        &:hover {
          background-color: #dc2626;
        }
      }
    }
  `],
})
export class ConfirmDialogComponent {
  constructor(
    public dialogRef: DialogRef<boolean>,
    @Inject(DIALOG_DATA) public data: ConfirmDialogData
  ) {}

  onConfirm(): void {
    this.dialogRef.close(true);
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
