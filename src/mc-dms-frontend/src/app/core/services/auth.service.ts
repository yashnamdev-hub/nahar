import { Injectable, signal, computed } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Router } from '@angular/router';
import { Observable, tap, BehaviorSubject } from 'rxjs';
import { User, UserRole, ROLE_LEVELS } from '../models/user.model';
import { environment } from '../../../environments/environment';

export interface LoginRequest {
  username: string;
  password: string;
}

export interface LoginResponse {
  sessionId: string;
  maskedContact: string;
  channel: string;
}

export interface AuthToken {
  accessToken: string;
  refreshToken: string;
  expiresAt: string;
  userId: string;
  fullName: string;
  role: string;
  sessionId?: string;
}

export interface ForgotPasswordResponse {
  sessionId: string;
  maskedContact: string;
  channel: string;
}

export interface VerifyResetOtpResponse {
  sessionId: string;
  resetToken: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly baseUrl = environment.apiUrl;
  private readonly currentUserSignal = signal<User | null>(null);
  private readonly isAuthenticatedSignal = signal<boolean>(false);

  readonly currentUser = this.currentUserSignal.asReadonly();
  readonly isAuthenticated = this.isAuthenticatedSignal.asReadonly();

  /** Alias used by AuthGuard for checking authentication via signal */
  readonly authenticated = this.isAuthenticatedSignal.asReadonly();

  readonly userRole = computed(() => this.currentUserSignal()?.role ?? null);
  readonly userRoleLevel = computed(() => this.currentUserSignal()?.roleLevel ?? 0);

  /** Token refresh coordination for JwtInterceptor */
  isRefreshing = false;
  refreshToken$ = new BehaviorSubject<string | null>(null);

  constructor(
    private readonly http: HttpClient,
    private readonly router: Router
  ) {
    this.loadStoredUser();
  }

  login(credentials: LoginRequest): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/api/v1/auth/login`, credentials);
  }

  verify2FA(code: string, sessionToken: string): Observable<AuthToken> {
    return this.http
      .post<AuthToken>(`${this.baseUrl}/api/v1/auth/verify-2fa`, { sessionId: sessionToken, code })
      .pipe(tap((token) => this.handleAuthSuccess(token)));
  }

  resend2FA(sessionToken: string): Observable<LoginResponse> {
    return this.http.post<LoginResponse>(`${this.baseUrl}/api/v1/auth/resend-2fa`, { sessionId: sessionToken });
  }

  forgotPassword(usernameOrEmail: string): Observable<ForgotPasswordResponse> {
    return this.http.post<ForgotPasswordResponse>(`${this.baseUrl}/api/v1/auth/forgot-password`, { usernameOrEmail });
  }

  verifyResetOtp(sessionId: string, code: string): Observable<VerifyResetOtpResponse> {
    return this.http.post<VerifyResetOtpResponse>(`${this.baseUrl}/api/v1/auth/verify-reset-otp`, { sessionId, code });
  }

  resetPassword(sessionId: string, resetToken: string, newPassword: string, confirmPassword: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/v1/auth/reset-password`, { sessionId, resetToken, newPassword, confirmPassword });
  }

  logout(reason?: string): void {
    const refreshToken = localStorage.getItem('refreshToken');
    if (refreshToken) {
      this.http.post(`${this.baseUrl}/api/v1/auth/logout`, { refreshToken }).subscribe({
        error: () => {} // ignore network/auth errors during logout
      });
    }
    this.clearSession();
    this.router.navigate(['/auth/login'], {
      state: reason ? { reason } : undefined,
    });
  }

  refreshToken(): Observable<AuthToken> {
    const refreshToken = localStorage.getItem('refreshToken');
    return this.http
      .post<AuthToken>(`${this.baseUrl}/api/v1/auth/refresh`, { refreshToken })
      .pipe(tap((token) => this.storeTokens(token)));
  }

  /**
   * Get the current access token from localStorage.
   * Used by JwtInterceptor to attach Bearer token to requests.
   */
  getAccessToken(): string | null {
    return localStorage.getItem('accessToken');
  }

  /**
   * Get the active Redis session ID from localStorage.
   * Used by JwtInterceptor to attach X-Session-Id header to requests.
   */
  getSessionId(): string | null {
    return localStorage.getItem('sessionId');
  }

  /**
   * Checks whether the current access token (or provided token) is expired based on JWT 'exp' claim.
   */
  isTokenExpired(token?: string | null): boolean {
    const t = token ?? this.getAccessToken();
    if (!t) return true;
    try {
      const parts = t.split('.');
      if (parts.length < 2) return true;
      const payload = JSON.parse(atob(parts[1]));
      if (!payload.exp) return false;
      // exp is in epoch seconds, Date.now() in ms. 10s margin for clock drift.
      return (payload.exp * 1000) <= (Date.now() + 10000);
    } catch {
      return true;
    }
  }

  /**
   * Check if the user has a specific minimum role level.
   * Note: Lower numerical level = higher authority (1 = SuperAdmin, 8 = AgencyChecker).
   */
  hasMinimumRole(requiredRole: UserRole): boolean {
    const userLevel = this.userRoleLevel();
    const requiredLevel = ROLE_LEVELS[requiredRole] ?? 99;
    return userLevel > 0 && userLevel <= requiredLevel;
  }

  /**
   * Check if user has one of the specified roles.
   */
  hasRole(...roles: UserRole[]): boolean {
    const user = this.currentUserSignal();
    if (!user) return false;
    const userNormalized = String(user.role).toLowerCase().replace(/[\s_]/g, '');
    return roles.some((r) => {
      const targetNormalized = String(r).toLowerCase().replace(/[\s_]/g, '');
      return userNormalized === targetNormalized || String(user.roleId) === String(r);
    });
  }

  hasMinimumLevel(level: number): boolean {
    const userLevel = this.userRoleLevel();
    return userLevel > 0 && userLevel <= level;
  }

  private handleAuthSuccess(token: AuthToken): void {
    this.storeTokens(token);
    const user = this.buildUserFromResponse(token);
    if (user) {
      this.currentUserSignal.set(user);
      this.isAuthenticatedSignal.set(true);
      localStorage.setItem('currentUser', JSON.stringify(user));
    }
    this.refreshToken$.next(token.accessToken);
  }

  private storeTokens(token: AuthToken): void {
    localStorage.setItem('accessToken', token.accessToken);
    localStorage.setItem('refreshToken', token.refreshToken);
    if (token.sessionId) {
      localStorage.setItem('sessionId', token.sessionId);
    }
  }

  public clearSession(): void {
    localStorage.removeItem('accessToken');
    localStorage.removeItem('refreshToken');
    localStorage.removeItem('sessionId');
    localStorage.removeItem('currentUser');
    this.currentUserSignal.set(null);
    this.isAuthenticatedSignal.set(false);
    this.refreshToken$.next(null);
  }

  private loadStoredUser(): void {
    const stored = localStorage.getItem('currentUser');
    const token = this.getAccessToken();
    const refreshToken = localStorage.getItem('refreshToken');

    if (stored && token) {
      if (this.isTokenExpired(token)) {
        if (refreshToken) {
          this.refreshToken().subscribe({
            next: () => {
              try {
                const rawUser: User = JSON.parse(stored);
                const { role, level } = this.parseRoleAndLevel(rawUser.role ?? rawUser.roleId);
                const user: User = { ...rawUser, role, roleLevel: level };
                this.currentUserSignal.set(user);
                this.isAuthenticatedSignal.set(true);
              } catch {
                this.clearSession();
              }
            },
            error: () => {
              this.clearSession();
            }
          });
        } else {
          this.clearSession();
        }
        return;
      }

      try {
        const rawUser: User = JSON.parse(stored);
        const { role, level } = this.parseRoleAndLevel(rawUser.role ?? rawUser.roleId);
        const user: User = {
          ...rawUser,
          role,
          roleLevel: level
        };
        this.currentUserSignal.set(user);
        this.isAuthenticatedSignal.set(true);
      } catch {
        this.clearSession();
      }
    } else {
      this.clearSession();
    }
  }

  canCreateDocument(): boolean {
    const user = this.currentUser();
    if (!user) return false;
    const r = String(user.role).toLowerCase().replace(/[\s_]/g, '');
    return r === 'superadmin' || r === 'agencymaker' || r === 'departmentmaker' || r === 'maker' || user.roleId === 1 || user.roleId === 7 || user.roleId === 4 || r === '1' || r === '7' || r === '4';
  }

  private parseRoleAndLevel(roleInput: string | number | undefined): { role: UserRole; level: number } {
    const roleStr = String(roleInput ?? '').trim();
    const normalized = roleStr.toLowerCase().replace(/[\s_]/g, '');

    if (normalized === 'superadmin' || normalized === 'admin' || roleStr === '1') {
      return { role: UserRole.SuperAdmin, level: 1 };
    }
    if (normalized === 'departmentadmin' || normalized === 'zonaladmin' || roleStr === '2') {
      return { role: UserRole.DepartmentAdmin, level: 2 };
    }
    if (normalized === 'departmenthod' || normalized === 'departmenthead' || roleStr === '3') {
      return { role: UserRole.DepartmentHoD, level: 3 };
    }
    if (normalized === 'departmentmaker' || roleStr === '4') {
      return { role: UserRole.DepartmentMaker, level: 4 };
    }
    if (normalized === 'departmentchecker' || roleStr === '5') {
      return { role: UserRole.DepartmentChecker, level: 5 };
    }
    if (normalized === 'agencyadmin' || roleStr === '6') {
      return { role: UserRole.AgencyAdmin, level: 6 };
    }
    if (normalized.includes('supervis') || normalized === 'supervisor' || roleStr === '9') {
      return { role: UserRole.Supervisor, level: 9 };
    }
    if (normalized === 'agencymaker' || normalized === 'maker' || normalized === 'operator' || normalized === 'staff' || roleStr === '7') {
      return { role: UserRole.AgencyMaker, level: 7 };
    }
    if (normalized === 'agencychecker' || roleStr === '8') {
      return { role: UserRole.AgencyChecker, level: 8 };
    }
    if (normalized.includes('admin')) {
      return { role: UserRole.SuperAdmin, level: 1 };
    }

    return { role: UserRole.AgencyMaker, level: 7 };
  }


  private buildUserFromResponse(token: AuthToken): User | null {
    try {
      const payload = JSON.parse(atob(token.accessToken.split('.')[1]));
      const rawRole = token.role || payload.role || payload.role_id;
      const { role, level } = this.parseRoleAndLevel(rawRole);

      return {
        id: String(token.userId || payload.sub),
        username: payload.username || token.fullName || 'User',
        email: payload.email || '',
        fullName: token.fullName || payload.full_name || 'User',
        role,
        roleId: typeof payload.role === 'number' ? payload.role : parseInt(String(payload.role ?? payload.role_id ?? '0'), 10) || undefined,
        roleLevel: level,
        departmentId: String(payload.department_id || ''),
        departmentName: payload.department_name || '',
        zoneId: String(payload.zone_id || ''),
        zoneName: payload.zone_name || '',
        avatarUrl: payload.avatar_url,
        languagePreference: payload.language_preference ?? 'en',
      };
    } catch {
      return null;
    }
  }
}
