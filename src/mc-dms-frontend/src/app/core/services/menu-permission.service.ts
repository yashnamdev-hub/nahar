import { Injectable, signal, computed, effect } from '@angular/core';
import { Observable, of } from 'rxjs';
import { catchError, map, shareReplay, tap } from 'rxjs/operators';
import { ApiService } from './api.service';
import { AuthService } from './auth.service';

export interface MenuPermissionItem {
  menuId: number;
  menuKey: string;
  label: string;
  translateKey?: string | null;
  icon: string;
  route: string;
  placement: 'SIDEBAR' | 'NAVBAR' | 'BOTH' | string;
  parentMenuId?: number | null;
  displayOrder: number;
  requiresCreationRight: boolean;
  canView: boolean;
  canCreate: boolean;
  canEdit: boolean;
  canDelete: boolean;
  canApprove: boolean;
}

@Injectable({ providedIn: 'root' })
export class MenuPermissionService {
  private readonly menusSignal = signal<MenuPermissionItem[]>([]);
  private readonly loadedSignal = signal<boolean>(false);
  private readonly loadingSignal = signal<boolean>(false);

  private loadedUserKey: string | null = null;
  private inFlight$: Observable<MenuPermissionItem[]> | null = null;

  readonly menus = this.menusSignal.asReadonly();
  readonly loaded = this.loadedSignal.asReadonly();
  readonly loading = this.loadingSignal.asReadonly();

  readonly sidebarMenus = computed(() =>
    this.menusSignal()
      .filter((m) => m.canView && (m.placement === 'SIDEBAR' || m.placement === 'BOTH' || !m.placement))
      .sort((a, b) => a.displayOrder - b.displayOrder)
  );

  readonly navbarMenus = computed(() =>
    this.menusSignal()
      .filter((m) => m.canView && (m.placement === 'NAVBAR' || m.placement === 'BOTH'))
      .sort((a, b) => a.displayOrder - b.displayOrder)
  );

  readonly allowedMenuKeys = computed(
    () => new Set(this.menusSignal().filter((m) => m.canView).map((m) => m.menuKey))
  );

  constructor(
    private readonly api: ApiService,
    private readonly authService: AuthService
  ) {
    effect(() => {
      const user = this.authService.currentUser();
      const isAuth = this.authService.isAuthenticated();
      if (!isAuth || !user) {
        this.clear();
        return;
      }

      const key = `${user.id}:${user.roleId ?? user.role}`;
      if (this.loadedUserKey !== key) {
        this.loadedSignal.set(false);
        this.loadMyMenus(true).subscribe();
      }
    });
  }

  ensureMenusLoaded(): Observable<MenuPermissionItem[]> {
    const user = this.authService.currentUser();
    if (!user) {
      return of([]);
    }
    const key = `${user.id}:${user.roleId ?? user.role}`;
    if (this.loadedSignal() && this.loadedUserKey === key) {
      return of(this.menusSignal());
    }
    return this.loadMyMenus(false);
  }

  loadMyMenus(forceRefresh = true): Observable<MenuPermissionItem[]> {
    const user = this.authService.currentUser();
    if (!user) {
      this.clear();
      return of([]);
    }

    const key = `${user.id}:${user.roleId ?? user.role}`;
    if (!forceRefresh && this.loadedSignal() && this.loadedUserKey === key) {
      return of(this.menusSignal());
    }

    if (this.inFlight$ && !forceRefresh) {
      return this.inFlight$;
    }

    this.loadingSignal.set(true);
    const req$ = this.api.get<MenuPermissionItem[]>('/api/v1/auth/my-menus').pipe(
      map((items) => items || []),
      tap((items) => {
        this.menusSignal.set(items);
        this.loadedUserKey = key;
        this.loadedSignal.set(true);
        this.loadingSignal.set(false);
        this.inFlight$ = null;
      }),
      catchError((err) => {
        console.error('[MenuPermissionService] Failed to load role menus:', err);
        this.loadingSignal.set(false);
        this.inFlight$ = null;
        return of(this.menusSignal());
      }),
      shareReplay(1)
    );

    this.inFlight$ = req$;
    return req$;
  }

  hasMenuAccess(menuKey: string): boolean {
    if (!menuKey) return true;
    return this.allowedMenuKeys().has(menuKey);
  }

  getPermission(menuKey: string): MenuPermissionItem | undefined {
    return this.menusSignal().find((m) => m.menuKey === menuKey);
  }

  clear(): void {
    this.menusSignal.set([]);
    this.loadedSignal.set(false);
    this.loadingSignal.set(false);
    this.loadedUserKey = null;
    this.inFlight$ = null;
  }
}
