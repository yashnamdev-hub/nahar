import {
  Component,
  OnInit,
  OnDestroy,
  signal,
  computed,
  ViewChildren,
  QueryList,
  ElementRef,
  inject,
  ChangeDetectionStrategy
} from '@angular/core';

import { Router } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { AlertService } from '../../../core/services/alert.service';
import { environment } from '../../../../environments/environment';

@Component({
  selector: 'app-two-factor',
  standalone: true,
  imports: [],
  templateUrl: './two-factor.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './two-factor.component.scss',
})
export class TwoFactorComponent implements OnInit, OnDestroy {
  @ViewChildren('codeInput') codeInputs!: QueryList<ElementRef<HTMLInputElement>>;

  private readonly router = inject(Router);
  private readonly authService = inject(AuthService);
  private readonly alertService = inject(AlertService);

  /** Six digit code values */
  readonly codeDigits = signal<string[]>(['', '', '', '', '', '']);

  /** Masked contact info from login step */
  readonly maskedContact = signal<string>('');

  /** Session token from login step */
  private sessionToken = '';

  /** Demo mode flag */
  readonly isDemoMode = environment.demoMode;

  /** Demo code to display (in demo mode) */
  readonly demoCode = signal<string>('');

  /** Number of failed attempts */
  readonly failedAttempts = signal<number>(0);

  /** Error message */
  readonly errorMessage = signal<string>('');

  /** Loading state */
  readonly isLoading = signal<boolean>(false);

  /** Countdown timer (seconds remaining) */
  readonly countdown = signal<number>(300); // 5 minutes = 300 seconds

  /** Resend cooldown timer in seconds */
  readonly resendCooldown = signal<number>(30);
  private resendInterval: ReturnType<typeof setInterval> | null = null;

  /** Formatted countdown (mm:ss) */
  readonly countdownFormatted = computed(() => {
    const total = this.countdown();
    const minutes = Math.floor(total / 60);
    const seconds = total % 60;
    return `${minutes.toString().padStart(2, '0')}:${seconds.toString().padStart(2, '0')}`;
  });

  /** Whether the code has expired */
  readonly isExpired = computed(() => this.countdown() <= 0);

  /** Whether all 6 digits are filled */
  readonly isCodeComplete = computed(() =>
    this.codeDigits().every((d) => d.length === 1)
  );

  private countdownInterval: ReturnType<typeof setInterval> | null = null;

  ngOnInit(): void {
    // Get session token and masked contact from router state (passed from login)
    const navigation = this.router.getCurrentNavigation();
    const state = navigation?.extras?.state ?? history.state;

    if (state?.sessionToken && state?.maskedContact) {
      this.sessionToken = state.sessionToken;
      this.maskedContact.set(state.maskedContact);
    } else {
      // No session token means user navigated directly - redirect to login
      this.router.navigate(['/auth/login']);
      return;
    }

    // In demo mode, display a code on screen
    if (this.isDemoMode) {
      this.demoCode.set(state.demoCode ?? '123456');
    }

    this.startCountdown();
    this.startResendCooldown(30);
  }

  ngOnDestroy(): void {
    this.stopCountdown();
    this.stopResendCooldown();
  }

  onDigitInput(event: Event, index: number): void {
    const input = event.target as HTMLInputElement;
    const value = input.value;

    // Only allow single digits
    if (value && !/^\d$/.test(value)) {
      input.value = '';
      return;
    }

    // Update the signal
    const digits = [...this.codeDigits()];
    digits[index] = value;
    this.codeDigits.set(digits);

    // Clear error when user starts typing
    if (this.errorMessage()) {
      this.errorMessage.set('');
    }

    // Auto-focus next input on valid digit entry
    if (value && index < 5) {
      const inputs = this.codeInputs.toArray();
      inputs[index + 1]?.nativeElement.focus();
    } else if (value && index === 5) {
      // Auto-submit when the 6th digit is typed
      setTimeout(() => {
        if (this.isCodeComplete()) {
          this.verify();
        }
      });
    }
  }

  onDigitKeydown(event: KeyboardEvent, index: number): void {
    if (event.key === ' ' || event.key === 'Spacebar') {
      event.preventDefault();
      return;
    }

    const inputs = this.codeInputs.toArray();

    if (event.key === 'Backspace') {
      const digits = [...this.codeDigits()];
      if (!digits[index] && index > 0) {
        // If current input is empty, move to previous and clear it
        digits[index - 1] = '';
        this.codeDigits.set(digits);
        inputs[index - 1]?.nativeElement.focus();
        event.preventDefault();
      } else {
        // Clear current input
        digits[index] = '';
        this.codeDigits.set(digits);
      }
    } else if (event.key === 'ArrowLeft' && index > 0) {
      inputs[index - 1]?.nativeElement.focus();
      event.preventDefault();
    } else if (event.key === 'ArrowRight' && index < 5) {
      inputs[index + 1]?.nativeElement.focus();
      event.preventDefault();
    }
  }

  onDigitPaste(event: ClipboardEvent): void {
    event.preventDefault();
    const pasted = event.clipboardData?.getData('text')?.trim() ?? '';
    const digits = pasted.replace(/\D/g, '').slice(0, 6).split('');

    if (digits.length > 0) {
      const codeArray = ['', '', '', '', '', ''];
      digits.forEach((d, i) => (codeArray[i] = d));
      this.codeDigits.set(codeArray);

      // Focus the next empty input or the last one
      const nextEmptyIndex = codeArray.findIndex((d) => !d);
      const focusIndex = nextEmptyIndex === -1 ? 5 : nextEmptyIndex;
      setTimeout(() => {
        const inputs = this.codeInputs.toArray();
        inputs[focusIndex]?.nativeElement.focus();
        if (this.isCodeComplete()) {
          this.verify();
        }
      });
    }
  }

  resendOtp(): void {
    if (this.resendCooldown() > 0 || this.isLoading() || !this.sessionToken) {
      return;
    }

    this.isLoading.set(true);
    this.errorMessage.set('');

    this.authService.resend2FA(this.sessionToken).subscribe({
      next: (response) => {
        this.isLoading.set(false);
        this.sessionToken = response.sessionId;
        if (response.maskedContact) {
          this.maskedContact.set(response.maskedContact);
        }
        this.codeDigits.set(['', '', '', '', '', '']);
        this.startCountdown();
        this.startResendCooldown(30);
        this.alertService.info('Code Resent', `A new verification code was sent to ${this.maskedContact()}`);
        setTimeout(() => {
          this.codeInputs.first?.nativeElement.focus();
        });
      },
      error: (err: any) => {
        this.isLoading.set(false);
        const msg = err?.error?.detail || err?.detail || 'Could not resend verification code. Please try again.';
        this.errorMessage.set(msg);
        this.alertService.error('Resend Failed', msg);
      },
    });
  }

  verify(): void {
    if (!this.isCodeComplete() || this.isLoading() || this.isExpired()) {
      return;
    }

    const code = this.codeDigits().join('');
    this.isLoading.set(true);
    this.errorMessage.set('');

    this.authService.verify2FA(code, this.sessionToken).subscribe({
      next: () => {
        this.isLoading.set(false);
        this.alertService.success('Authentication Verified', 'Welcome to Nahar Developers DMS Dashboard', 1500);
        this.router.navigate(['/dashboard']);
      },
      error: (err: any) => {
        this.isLoading.set(false);
        const attempts = this.failedAttempts() + 1;
        this.failedAttempts.set(attempts);

        const serverDetail = err?.error?.detail || err?.detail;

        if (attempts >= 3) {
          const msg = serverDetail || 'Too many failed attempts. Redirecting to login...';
          this.errorMessage.set(msg);
          this.alertService.error('Verification Failed', msg);
          setTimeout(() => {
            this.router.navigate(['/auth/login']);
          }, 2000);
        } else {
          const msg = serverDetail || `Invalid verification code. ${3 - attempts} attempt(s) remaining.`;
          this.errorMessage.set(msg);
          this.alertService.error('Verification Failed', msg);
          // Clear the inputs for retry
          this.codeDigits.set(['', '', '', '', '', '']);
          setTimeout(() => {
            const inputs = this.codeInputs.toArray();
            inputs[0]?.nativeElement.focus();
          });
        }
      },
    });
  }

  useDifferentAccount(): void {
    this.router.navigate(['/auth/login']);
  }

  private startResendCooldown(seconds = 30): void {
    this.stopResendCooldown();
    this.resendCooldown.set(seconds);
    this.resendInterval = setInterval(() => {
      const current = this.resendCooldown();
      if (current <= 1) {
        this.stopResendCooldown();
        this.resendCooldown.set(0);
      } else {
        this.resendCooldown.set(current - 1);
      }
    }, 1000);
  }

  private stopResendCooldown(): void {
    if (this.resendInterval !== null) {
      clearInterval(this.resendInterval);
      this.resendInterval = null;
    }
  }

  private startCountdown(): void {
    this.stopCountdown();
    this.countdown.set(300);
    this.countdownInterval = setInterval(() => {
      const current = this.countdown();
      if (current > 0) {
        this.countdown.set(current - 1);
      } else {
        this.stopCountdown();
      }
    }, 1000);
  }

  private stopCountdown(): void {
    if (this.countdownInterval) {
      clearInterval(this.countdownInterval);
      this.countdownInterval = null;
    }
  }
}
