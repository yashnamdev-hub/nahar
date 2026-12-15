import { Injectable } from '@angular/core';
import {
  CanActivate,
  ActivatedRouteSnapshot,
  RouterStateSnapshot,
  Router,
  UrlTree,
} from '@angular/router';
import { Observable, of } from 'rxjs';
import { map } from 'rxjs/operators';
import { AuthService } from '../services/auth.service';
import { MenuPermissionService } from '../services/menu-permission.service';
import { UserRole } from '../models/user.model';

@Injectable({ providedIn: 'root' })
export class AuthGuard implements CanActivate {
  constructor(
    private readonly authService: AuthService,
    private readonly menuService: MenuPermissionService,
    private readonly router: Router
  ) {}

  canActivate(
    route: ActivatedRouteSnapshot,
    _state: RouterStateSnapshot
  ): Observable<boolean | UrlTree> | boolean | UrlTree {
    // 1. Check if user is authenticated
    if (!this.authService.authenticated()) {
      return this.router.createUrlTree(['/auth/login']);
    }

    // 2. Verify token validity
    const hasRefreshToken = !!localStorage.getItem('refreshToken');
    if (this.authService.isTokenExpired() && !hasRefreshToken) {
      this.authService.logout('Session expired. Please log in again.');
      return this.router.createUrlTree(['/auth/login']);
    }

    // 3. Database-driven menu permission check (when menuKey is specified on the route)
    const menuKey = route.data['menuKey'] as string | undefined;
    if (menuKey) {
      const requiresCreationRight = !!route.data['requiresCreationRight'];
      return this.menuService.ensureMenusLoaded().pipe(
        map((menus) => {
          // If menus list couldn't load at all (offline/error), allow dashboard only
          if (!this.menuService.loaded() && menus.length === 0) {
            return menuKey === 'dashboard' ? true : this.router.createUrlTree(['/dashboard']);
          }

          if (!this.menuService.hasMenuAccess(menuKey)) {
            return menuKey === 'dashboard' ? true : this.router.createUrlTree(['/dashboard']);
          }

          if (requiresCreationRight && !this.authService.canCreateDocument()) {
            return this.router.createUrlTree(['/dashboard']);
          }

          return true;
        })
      );
    }

    // 4. Legacy fallback: static role/minimumRole check for routes without menuKey
    const requiredRoles = route.data['roles'] as UserRole[] | undefined;
    if (requiredRoles && requiredRoles.length > 0) {
      if (!this.authService.hasRole(...requiredRoles)) {
        return this.router.createUrlTree(['/dashboard']);
      }
    }

    const minimumRole = route.data['minimumRole'] as UserRole | undefined;
    if (minimumRole) {
      if (!this.authService.hasMinimumRole(minimumRole)) {
        return this.router.createUrlTree(['/dashboard']);
      }
    }

    return of(true);
  }
}
