import { Injectable } from '@angular/core';
import {
  HttpInterceptor,
  HttpRequest,
  HttpHandler,
  HttpEvent,
  HttpErrorResponse,
} from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError, filter, take, switchMap } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { GeoLocationService } from '../services/geo-location.service';

@Injectable()
export class JwtInterceptor implements HttpInterceptor {
  constructor(
    private readonly authService: AuthService,
    private readonly geoLocationService: GeoLocationService
  ) {}

  intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
    // Attach geolocation headers if available for access location verification
    const geoHeaders = this.geoLocationService.getGeoHeaders();
    if (Object.keys(geoHeaders).length > 0) {
      request = request.clone({
        setHeaders: geoHeaders,
      });
    }

    // Skip token attachment for auth endpoints (login, verify-2fa, refresh)
    if (this.isAuthEndpoint(request.url)) {
      return next.handle(request);
    }

    const token = this.authService.getAccessToken();
    if (token) {
      request = this.addToken(request, token);
    }

    return next.handle(request).pipe(
      catchError((error) => {
        if (error instanceof HttpErrorResponse && error.status === 401) {
          return this.handle401Error(request, next);
        }
        return throwError(() => error);
      })
    );
  }

  private handle401Error(
    request: HttpRequest<unknown>,
    next: HttpHandler
  ): Observable<HttpEvent<unknown>> {
    const refreshToken = localStorage.getItem('refreshToken');
    if (!refreshToken) {
      this.authService.logout('Session expired. Please log in again.');
      return throwError(() => new Error('No refresh token available'));
    }

    if (!this.authService.isRefreshing) {
      this.authService.isRefreshing = true;
      this.authService.refreshToken$.next(null);

      return this.authService.refreshToken().pipe(
        switchMap((response) => {
          this.authService.isRefreshing = false;
          this.authService.refreshToken$.next(response.accessToken);
          return next.handle(this.addToken(request, response.accessToken));
        }),
        catchError((err) => {
          this.authService.isRefreshing = false;
          this.authService.logout('Your session has expired or was discontinued. Please log in again.');
          return throwError(() => err);
        })
      );
    }

    // If already refreshing, wait for the new token
    return this.authService.refreshToken$.pipe(
      filter((token) => token !== null),
      take(1),
      switchMap((token) => next.handle(this.addToken(request, token!)))
    );
  }

  private addToken(request: HttpRequest<unknown>, token: string): HttpRequest<unknown> {
    const headers: Record<string, string> = {
      Authorization: `Bearer ${token}`,
    };
    const sessionId = this.authService.getSessionId();
    if (sessionId) {
      headers['X-Session-Id'] = sessionId;
    }

    return request.clone({
      setHeaders: headers,
    });
  }

  private isAuthEndpoint(url: string): boolean {
    const authPaths = [
      '/v1/auth/login',
      '/v1/auth/verify-2fa',
      '/v1/auth/refresh',
      '/v1/auth/forgot-password',
      '/v1/auth/verify-reset-otp',
      '/v1/auth/reset-password',
    ];
    return authPaths.some((path) => url.includes(path));
  }
}
