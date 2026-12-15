import { Component, signal, ChangeDetectionStrategy, OnDestroy } from '@angular/core';

import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService, ForgotPasswordResponse, VerifyResetOtpResponse } from '../../../core/services/auth.service';
import { AlertService } from '../../../core/services/alert.service';
import { ApiError } from '../../../core/models/api.model';
import { AppValidators } from '../../../shared/validators';
import { VALIDATION_LIMITS } from '../../../shared/constants';
import { DisallowSpacesDirective, TrimOnBlurDirective } from '../../../shared/directives';

export type ResetStep = 'request' | 'verify' | 'reset' | 'success';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [ReactiveFormsModule, DisallowSpacesDirective, TrimOnBlurDirective],
  templateUrl: './forgot-password.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './forgot-password.component.scss',
})
export class ForgotPasswordComponent implements OnDestroy {
  limits = VALIDATION_LIMITS;
  currentStep = signal<ResetStep>('request');
  isLoading = signal(false);
  errorMessage = signal<string | null>(null);

  sessionId = signal<string>('');
  maskedContact = signal<string>('');
  channel = signal<string>('email');
  resetToken = signal<string>('');

  // Countdown timer for OTP resend
  timerSeconds = signal<number>(0);
  private timerInterval: any = null;

  requestForm: FormGroup;
  verifyForm: FormGroup;
  resetForm: FormGroup;

  constructor(
    private readonly fb: FormBuilder,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly router: Router
  ) {
    this.requestForm = this.fb.group({
      usernameOrEmail: [
        '',
        [
          AppValidators.requiredNoWhitespace(),
          AppValidators.noSpaces(),
          AppValidators.maxLength(VALIDATION_LIMITS.USERNAME.MAX),
        ],
      ],
    });

    this.verifyForm = this.fb.group({
      code: [
        '',
        [
          Validators.required,
          AppValidators.noSpaces(),
          Validators.pattern(/^\d{6}$/),
        ],
      ],
    });

    this.resetForm = this.fb.group({
      newPassword: [
        '',
        [
          Validators.required,
          Validators.minLength(8),
          AppValidators.maxLength(VALIDATION_LIMITS.PASSWORD.MAX),
        ],
      ],
      confirmPassword: [
        '',
        [
          Validators.required,
          AppValidators.maxLength(VALIDATION_LIMITS.PASSWORD.MAX),
        ],
      ],
    });
  }

  ngOnDestroy(): void {
    this.clearTimer();
  }

  // ── Step 1: Submit Username / Email ────────────────────────────────────────

  onRequestSubmit(): void {
    if (this.requestForm.invalid) {
      this.requestForm.markAllAsTouched();
      return;
    }

    const usernameOrEmail = this.requestForm.value.usernameOrEmail.trim();
    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.authService.forgotPassword(usernameOrEmail).subscribe({
      next: (res: ForgotPasswordResponse) => {
        this.isLoading.set(false);
        this.sessionId.set(res.sessionId);
        this.maskedContact.set(res.maskedContact);
        this.channel.set(res.channel);
        this.currentStep.set('verify');
        this.startTimer(60);
        this.alertService.success('Reset Code Sent', `Verification code dispatched to ${res.maskedContact}`, 3000);
      },
      error: (err: ApiError) => {
        this.isLoading.set(false);
        const msg = err.detail || err.title || 'Could not initiate password reset. Please verify your input.';
        this.errorMessage.set(msg);
        this.alertService.error('Request Failed', msg);
      },
    });
  }

  // ── Step 2: Verify 6-digit OTP ─────────────────────────────────────────────

  onVerifySubmit(): void {
    if (this.verifyForm.invalid) {
      this.verifyForm.markAllAsTouched();
      return;
    }

    const code = this.verifyForm.value.code.trim();
    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.authService.verifyResetOtp(this.sessionId(), code).subscribe({
      next: (res: VerifyResetOtpResponse) => {
        this.isLoading.set(false);
        this.resetToken.set(res.resetToken);
        this.clearTimer();
        this.currentStep.set('reset');
        this.alertService.success('Identity Verified', 'Please enter your new password.', 2000);
      },
      error: (err: ApiError) => {
        this.isLoading.set(false);
        const msg = err.detail || err.title || 'Invalid code or session expired.';
        this.errorMessage.set(msg);
        this.alertService.error('Verification Failed', msg);
      },
    });
  }

  resendOtp(): void {
    if (this.timerSeconds() > 0 || !this.requestForm.value.usernameOrEmail) return;

    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.authService.forgotPassword(this.requestForm.value.usernameOrEmail.trim()).subscribe({
      next: (res: ForgotPasswordResponse) => {
        this.isLoading.set(false);
        this.sessionId.set(res.sessionId);
        this.maskedContact.set(res.maskedContact);
        this.verifyForm.reset();
        this.startTimer(60);
        this.alertService.info('Code Resent', `A new verification code was sent to ${res.maskedContact}`);
      },
      error: (err: ApiError) => {
        this.isLoading.set(false);
        this.errorMessage.set(err.detail || 'Could not resend code. Please try again.');
      },
    });
  }

  // ── Step 3: Set New Password ───────────────────────────────────────────────

  onResetSubmit(): void {
    if (this.resetForm.invalid || !this.isPasswordComplexityValid() || !this.doPasswordsMatch()) {
      this.resetForm.markAllAsTouched();
      return;
    }

    const { newPassword, confirmPassword } = this.resetForm.value;
    this.isLoading.set(true);
    this.errorMessage.set(null);

    this.authService.resetPassword(this.sessionId(), this.resetToken(), newPassword, confirmPassword).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.currentStep.set('success');
        this.alertService.success('Password Updated', 'Your password has been reset successfully.', 3000);
      },
      error: (err: ApiError) => {
        this.isLoading.set(false);
        const msg = err.detail || err.title || 'Password reset failed. Please try again.';
        this.errorMessage.set(msg);
        this.alertService.error('Reset Failed', msg);
      },
    });
  }

  // ── Password Validation Helpers ───────────────────────────────────────────

  get newPasswordVal(): string {
    return this.resetForm.get('newPassword')?.value || '';
  }

  get confirmPasswordVal(): string {
    return this.resetForm.get('confirmPassword')?.value || '';
  }

  hasMinLength(): boolean {
    return this.newPasswordVal.length >= 8;
  }

  hasUppercase(): boolean {
    return /[A-Z]/.test(this.newPasswordVal);
  }

  hasLowercase(): boolean {
    return /[a-z]/.test(this.newPasswordVal);
  }

  hasDigit(): boolean {
    return /[0-9]/.test(this.newPasswordVal);
  }

  hasSpecial(): boolean {
    return /[^A-Za-z0-9]/.test(this.newPasswordVal);
  }

  doPasswordsMatch(): boolean {
    return this.newPasswordVal.length > 0 && this.newPasswordVal === this.confirmPasswordVal;
  }

  isPasswordComplexityValid(): boolean {
    return (
      this.hasMinLength() &&
      this.hasUppercase() &&
      this.hasLowercase() &&
      this.hasDigit() &&
      this.hasSpecial()
    );
  }

  // ── Timer Helpers ──────────────────────────────────────────────────────────

  private startTimer(seconds: number): void {
    this.clearTimer();
    this.timerSeconds.set(seconds);
    this.timerInterval = setInterval(() => {
      const remaining = this.timerSeconds() - 1;
      this.timerSeconds.set(remaining);
      if (remaining <= 0) {
        this.clearTimer();
      }
    }, 1000);
  }

  private clearTimer(): void {
    if (this.timerInterval) {
      clearInterval(this.timerInterval);
      this.timerInterval = null;
    }
  }

  backToLogin(): void {
    this.router.navigate(['/auth/login']);
  }
}
