import { Component, signal, ViewChild, ChangeDetectionStrategy, OnInit } from '@angular/core';

import { ReactiveFormsModule, FormBuilder, FormGroup, Validators } from '@angular/forms';
import { Router, RouterLink, ActivatedRoute } from '@angular/router';
import { AuthService, LoginResponse } from '../../../core/services/auth.service';
import { AlertService } from '../../../core/services/alert.service';
import { ApiError } from '../../../core/models/api.model';
import { CaptchaComponent } from '../../../shared/components';
import { AppValidators } from '../../../shared/validators';
import { VALIDATION_LIMITS } from '../../../shared/constants';
import { DisallowSpacesDirective, TrimOnBlurDirective } from '../../../shared/directives';

@Component({
  selector: 'app-login',
  standalone: true,
  imports: [ReactiveFormsModule, RouterLink, CaptchaComponent, DisallowSpacesDirective, TrimOnBlurDirective],
  templateUrl: './login.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './login.component.scss',
})
export class LoginComponent implements OnInit {
  @ViewChild(CaptchaComponent) captchaComponent!: CaptchaComponent;

  loginForm: FormGroup;
  limits = VALIDATION_LIMITS;
  isLoading = signal(false);
  errorMessage = signal<string | null>(null);
  isPasswordExpired = signal(false);
  showPassword = signal(false);
  capsLockOn = signal(false);
  currentCaptchaCode = '';

  constructor(
    private readonly fb: FormBuilder,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly router: Router,
    private readonly route: ActivatedRoute
  ) {
    this.loginForm = this.fb.group({
      username: [
        '',
        [
          AppValidators.requiredNoWhitespace(),
          AppValidators.noSpaces(),
          AppValidators.maxLength(VALIDATION_LIMITS.USERNAME.MAX),
        ],
      ],
      password: [
        '',
        [
          Validators.required,
          AppValidators.maxLength(VALIDATION_LIMITS.PASSWORD.MAX),
        ],
      ],
      captcha: ['', [Validators.required, AppValidators.noSpaces(), Validators.maxLength(10)]],
    });
  }

  ngOnInit(): void {
    if (this.authService.authenticated() && !this.authService.isTokenExpired()) {
      this.router.navigate(['/dashboard']);
      return;
    }

    // Clean up stale session if token is expired
    if (this.authService.isTokenExpired()) {
      this.authService.clearSession();
    }

    // Read reason from navigation state or legacy queryParamMap
    const stateReason = history.state?.reason;
    const queryReason = this.route.snapshot.queryParamMap.get('reason');
    const reason = stateReason || queryReason;

    if (reason) {
      this.errorMessage.set(reason);
      // Clean queryParams from the browser URL so that refreshing the page (F5) clears the message and does not display it again
      if (queryReason) {
        this.router.navigate([], {
          relativeTo: this.route,
          queryParams: {},
          replaceUrl: true,
        });
      }
      // Also clear history.state so navigation back/forward or reload will not repeat it
      if (history.replaceState) {
        history.replaceState({ ...history.state, reason: undefined }, document.title);
      }
    }
  }

  togglePasswordVisibility(): void {
    this.showPassword.update((val) => !val);
  }

  onPasswordKey(event: KeyboardEvent): void {
    if (event.getModifierState) {
      this.capsLockOn.set(event.getModifierState('CapsLock'));
    }
  }

  onPasswordBlur(): void {
    this.capsLockOn.set(false);
  }

  onCaptchaCodeChange(code: string): void {
    this.currentCaptchaCode = code;
  }

  onSubmit(): void {
    if (this.loginForm.invalid || this.isLoading()) {
      this.loginForm.markAllAsTouched();
      return;
    }

    const { username, password, captcha } = this.loginForm.value;

    if (captcha?.trim().toLowerCase() !== this.currentCaptchaCode.toLowerCase()) {
      const msg = 'Invalid CAPTCHA code. Please try again.';
      this.errorMessage.set(msg);
      this.alertService.error('CAPTCHA Verification Failed', msg);
      this.loginForm.get('captcha')?.reset();
      this.captchaComponent.generate();
      return;
    }

    this.isLoading.set(true);
    this.loginForm.disable();
    this.errorMessage.set(null);
    this.isPasswordExpired.set(false);

    this.authService.login({ username, password }).subscribe({
      next: (response: LoginResponse) => {
        this.isLoading.set(false);
        this.loginForm.enable();
        this.alertService.success('Credentials Verified', 'Proceeding to Two-Factor Authentication...', 1500);
        this.router.navigate(['/auth/verify-2fa'], {
          state: {
            sessionToken: response.sessionId,
            maskedContact: response.maskedContact,
          },
        });
      },
      error: (error: any) => {
        this.isLoading.set(false);
        this.loginForm.enable();
        this.loginForm.get('captcha')?.reset();
        this.captchaComponent.generate();

        // HttpErrorResponse wraps the backend problem details JSON in error.error
        const problem = error?.error && typeof error.error === 'object' ? error.error : error;
        const status = error?.status ?? problem?.status;
        const type = (problem?.type || '').toLowerCase();
        const titleFromApi = problem?.title || '';
        const detail = problem?.detail || (typeof error?.error === 'string' ? error.error : '');

        let title = 'Authentication Failed';
        let msg = 'Invalid username or password';

        if (status === 423 || type.includes('account-locked')) {
          title = 'Account Locked';
          msg = detail || 'Your account is locked for 30 minutes due to too many failed attempts';
        } else if (
          type.includes('password-expired') ||
          titleFromApi.toLowerCase().includes('password expired') ||
          detail.toLowerCase().includes('expired')
        ) {
          title = 'Password Expired';
          msg = detail || 'Your password has expired. Please change your password.';
          this.isPasswordExpired.set(true);
        } else if (detail) {
          msg = detail;
          if (titleFromApi) title = titleFromApi;
        }

        this.errorMessage.set(msg);
        this.alertService.error(title, msg);
      },
    });
  }
}
