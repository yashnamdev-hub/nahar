import { Injectable, NgZone, inject, DestroyRef } from '@angular/core';
import { Router } from '@angular/router';
import { AuthService } from './auth.service';
import { AlertService } from './alert.service';
import { environment } from '../../../environments/environment';

@Injectable({
  providedIn: 'root',
})
export class IdleTimeoutService {
  private readonly ngZone = inject(NgZone);
  private readonly authService = inject(AuthService);
  private readonly alertService = inject(AlertService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  private readonly timeoutMinutes = environment.sessionIdleTimeoutMinutes || 30;
  private readonly timeoutMs = this.timeoutMinutes * 60 * 1000;
  // Dynamically adapt check frequency: every 2s for quick tests, up to 10s for production
  private readonly checkIntervalMs = Math.min(10000, Math.max(1000, Math.floor(this.timeoutMs / 6)));
  private readonly throttleMs = Math.min(5000, Math.max(1000, Math.floor(this.timeoutMs / 10)));

  private lastActivity: number = Date.now();
  private lastRecordedTime: number = 0;
  private checkTimer: ReturnType<typeof setInterval> | null = null;
  private isMonitoring = false;

  private readonly activityEvents = [
    'mousemove',
    'mousedown',
    'keydown',
    'touchstart',
    'scroll',
    'wheel',
  ];

  private readonly boundOnActivity = () => this.recordActivity();

  /**
   * Initializes the idle monitoring service.
   * Call once during application startup (e.g. in AppComponent).
   */
  init(): void {
    // If user is already authenticated on app launch, start monitoring
    if (this.authService.authenticated()) {
      this.startMonitoring();
    }

    // Clean up when the injector is destroyed
    this.destroyRef.onDestroy(() => this.stopMonitoring());
  }

  /**
   * Starts monitoring user activity.
   */
  startMonitoring(): void {
    if (this.isMonitoring) return;
    this.isMonitoring = true;
    this.lastActivity = Date.now();
    this.lastRecordedTime = Date.now();

    // Attach event listeners outside Angular to avoid triggering change detection on every movement
    this.ngZone.runOutsideAngular(() => {
      this.activityEvents.forEach((eventName) => {
        window.addEventListener(eventName, this.boundOnActivity, { passive: true });
      });

      this.checkTimer = setInterval(() => {
        this.checkInactivity();
      }, this.checkIntervalMs);
    });
  }

  /**
   * Stops monitoring user activity and removes event listeners.
   */
  stopMonitoring(): void {
    if (!this.isMonitoring) return;
    this.isMonitoring = false;

    this.activityEvents.forEach((eventName) => {
      window.removeEventListener(eventName, this.boundOnActivity);
    });

    if (this.checkTimer) {
      clearInterval(this.checkTimer);
      this.checkTimer = null;
    }
  }

  /**
   * Resets the idle timer (called on user actions or manual activity).
   */
  resetTimer(): void {
    this.lastActivity = Date.now();
  }

  private recordActivity(): void {
    const now = Date.now();
    if (now - this.lastRecordedTime >= this.throttleMs) {
      this.lastActivity = now;
      this.lastRecordedTime = now;
    }
  }

  private checkInactivity(): void {
    const now = Date.now();
    const idleTime = now - this.lastActivity;

    if (idleTime >= this.timeoutMs) {
      this.ngZone.run(() => {
        this.handleTimeout();
      });
    }
  }

  private handleTimeout(): void {
    if (!this.authService.authenticated()) {
      this.stopMonitoring();
      return;
    }

    this.stopMonitoring();

    // Log the user out and redirect
    this.authService.logout();

    // Inform the user
    this.alertService.warning(
      'Session Expired',
      `You have been logged out due to ${this.timeoutMinutes} minutes of inactivity.`
    );
  }
}
