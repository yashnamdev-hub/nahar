import { Component, Inject, signal, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';

export interface OtpDialogData {
  title: string;
  message: string;
}

export interface OtpDialogResult {
  confirmed: boolean;
  otpCode: string;
}

@Component({
  selector: 'app-otp-dialog',
  standalone: true,
  imports: [FormsModule],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <div class="icon-wrapper">
            <span class="shield-icon">🔐</span>
          </div>
          <h3 class="dialog-title">{{ data.title }}</h3>
        </div>
        <div class="dialog-body">
          <p class="dialog-message">{{ data.message }}</p>
          <div class="otp-input-group">
            <label class="otp-label">Enter 6-digit OTP code</label>
            <div class="otp-boxes">
              @for (digit of otpDigits(); track $index) {
                <input
                  type="text"
                  inputmode="numeric"
                  maxlength="1"
                  class="otp-box"
                  [class.filled]="digit !== ''"
                  [value]="digit"
                  (input)="onDigitInput($event, $index)"
                  (keydown)="onKeyDown($event, $index)"
                  (paste)="onPaste($event)"
                  #otpInput
                />
              }
            </div>
            @if (error()) {
              <p class="error-text">{{ error() }}</p>
            }
          </div>
        </div>
        <div class="dialog-footer">
          <button class="btn btn-cancel" (click)="onCancel()">Cancel</button>
          <button
            class="btn btn-confirm btn-danger"
            [disabled]="!isValid()"
            (click)="onConfirm()">
            Delete Permanently
          </button>
        </div>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../../styles/variables' as vars;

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
      max-width: 440px;
      overflow: hidden;
    }

    .dialog-header {
      padding: vars.$spacing-lg vars.$spacing-lg vars.$spacing-sm;
      text-align: center;
    }

    .icon-wrapper {
      margin-bottom: vars.$spacing-sm;
    }

    .shield-icon {
      font-size: 32px;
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
      margin: 0 0 vars.$spacing-lg;
      font-size: 14px;
      color: vars.$text-secondary;
      line-height: 1.5;
      text-align: center;
    }

    .otp-input-group {
      display: flex;
      flex-direction: column;
      align-items: center;
    }

    .otp-label {
      font-size: 13px;
      font-weight: 500;
      color: vars.$text-primary;
      margin-bottom: vars.$spacing-sm;
    }

    .otp-boxes {
      display: flex;
      gap: vars.$spacing-sm;
    }

    .otp-box {
      width: 44px;
      height: 52px;
      border: 2px solid vars.$border-default;
      border-radius: vars.$radius-md;
      text-align: center;
      font-size: 20px;
      font-weight: 600;
      color: vars.$text-primary;
      outline: none;
      transition: border-color 0.15s ease;

      &:focus {
        border-color: vars.$accent-blue;
      }

      &.filled {
        border-color: vars.$primary-navy;
      }
    }

    .error-text {
      margin: vars.$spacing-sm 0 0;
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

      &:hover:not(:disabled) {
        background-color: vars.$accent-blue-hover;
      }

      &.btn-danger {
        background-color: vars.$status-rejected;

        &:hover:not(:disabled) {
          background-color: #dc2626;
        }
      }

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }
  `],
})
export class OtpDialogComponent {
  otpDigits = signal<string[]>(['', '', '', '', '', '']);
  error = signal('');

  constructor(
    public dialogRef: DialogRef<OtpDialogResult>,
    @Inject(DIALOG_DATA) public data: OtpDialogData
  ) {}

  isValid(): boolean {
    return this.otpDigits().every(d => d !== '');
  }

  onDigitInput(event: Event, index: number): void {
    const input = event.target as HTMLInputElement;
    const value = input.value.replace(/\D/g, '');
    const digits = [...this.otpDigits()];
    digits[index] = value.charAt(0) || '';
    this.otpDigits.set(digits);
    this.error.set('');

    if (value && index < 5) {
      const nextInput = input.parentElement?.children[index + 1] as HTMLInputElement;
      nextInput?.focus();
    }
  }

  onKeyDown(event: KeyboardEvent, index: number): void {
    if (event.key === ' ' || event.key === 'Spacebar') {
      event.preventDefault();
      return;
    }
    if (event.key === 'Backspace' && !this.otpDigits()[index] && index > 0) {
      const prevInput = (event.target as HTMLElement).parentElement?.children[index - 1] as HTMLInputElement;
      prevInput?.focus();
    }
  }

  onPaste(event: ClipboardEvent): void {
    event.preventDefault();
    const pastedData = event.clipboardData?.getData('text') || '';
    const digits = pastedData.replace(/\D/g, '').slice(0, 6).split('');
    const newDigits = ['', '', '', '', '', ''];
    digits.forEach((d, i) => (newDigits[i] = d));
    this.otpDigits.set(newDigits);
    this.error.set('');
  }

  onConfirm(): void {
    const code = this.otpDigits().join('');
    if (code.length !== 6) {
      this.error.set('Please enter all 6 digits');
      return;
    }
    this.dialogRef.close({ confirmed: true, otpCode: code });
  }

  onCancel(): void {
    this.dialogRef.close({ confirmed: false, otpCode: '' });
  }
}
