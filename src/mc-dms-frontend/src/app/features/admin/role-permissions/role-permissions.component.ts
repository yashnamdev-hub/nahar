import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../../core/services/api.service';
import { MenuPermissionService } from '../../../core/services/menu-permission.service';

export interface RoleMenuMatrixItem {
  roleId: number;
  roleName: string;
  menuId: number;
  menuKey: string;
  label: string;
  icon: string;
  route: string;
  placement: 'SIDEBAR' | 'NAVBAR' | 'BOTH' | string;
  displayOrder: number;
  menuIsActive: boolean;
  canView: boolean;
  canCreate: boolean;
  canEdit: boolean;
  canDelete: boolean;
  canApprove: boolean;
}

@Component({
  selector: 'app-role-permissions',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="perm-container">
      <header class="page-header">
        <div>
          <h1><i class="fa-solid fa-key"></i> Role & Menu Access Manager</h1>
          <p>
            Manage Sidebar &amp; Navbar visibility, labels, placement, and route access for every role directly in SQL Server — takes effect on page refresh with zero rebuild or deployment.
          </p>
        </div>
        <div class="header-actions">
          <button class="btn btn-outline" (click)="loadMatrix()" [disabled]="loading() || saving()">
            <i class="fa-solid fa-rotate"></i> Reload
          </button>
          <button class="btn btn-primary" (click)="saveChanges()" [disabled]="loading() || saving() || !selectedRoleId()">
            @if (saving()) {
              <i class="fa-solid fa-circle-notch fa-spin"></i> Saving...
            } @else {
              <i class="fa-solid fa-floppy-disk"></i> Save Permissions
            }
          </button>
        </div>
      </header>

      @if (toastMessage()) {
        <div class="alert alert-success">
          <i class="fa-solid fa-circle-check"></i>
          <span>{{ toastMessage() }}</span>
          <button class="banner-close" (click)="toastMessage.set(null)">&times;</button>
        </div>
      }

      @if (errorMessage()) {
        <div class="alert alert-danger">
          <i class="fa-solid fa-triangle-exclamation"></i>
          <span>{{ errorMessage() }}</span>
          <button class="banner-close" (click)="errorMessage.set(null)">&times;</button>
        </div>
      }

      <!-- Role Selector Bar -->
      <div class="role-tabs-card">
        <div class="role-tabs-header">
          <span class="section-label"><i class="fa-solid fa-user-tag"></i> Select Role to Configure:</span>
          <div class="role-pills">
            @for (r of roles(); track r.roleId) {
              <button
                class="role-pill"
                [class.active]="selectedRoleId() === r.roleId"
                (click)="selectRole(r.roleId)"
              >
                <span>{{ r.roleName }}</span>
                <small>{{ countVisibleForRole(r.roleId) }}</small>
              </button>
            }
          </div>
        </div>

        <div class="matrix-toolbar">
          <div class="search-box">
            <i class="fa-solid fa-magnifying-glass search-icon"></i>
            <input
              type="text"
              placeholder="Filter menus by name, key, or route..."
              [ngModel]="searchText()"
              (ngModelChange)="searchText.set($event)"
            />
          </div>
          <div class="quick-actions">
            <button class="btn btn-sm btn-outline" (click)="toggleAllVisible(true)">
              <i class="fa-regular fa-square-check"></i> Grant All Visible
            </button>
            <button class="btn btn-sm btn-outline" (click)="toggleAllVisible(false)">
              <i class="fa-regular fa-square"></i> Revoke All (Keep Protected)
            </button>
          </div>
        </div>
      </div>

      @if (loading()) {
        <div class="loading-state">
          <i class="fa-solid fa-circle-notch fa-spin"></i>
          <p>Loading role menu permissions matrix...</p>
        </div>
      } @else {
        <div class="table-card">
          <table class="data-table">
            <thead>
              <tr>
                <th>Order</th>
                <th>Menu Item</th>
                <th>Display Label</th>
                <th>Route</th>
                <th>Placement</th>
                <th class="text-center">Show &amp; Route (View)</th>
                <th class="text-center">Create</th>
                <th class="text-center">Edit</th>
                <th class="text-center">Delete</th>
                <th class="text-center">Approve</th>
              </tr>
            </thead>
            <tbody>
              @for (item of filteredRoleRows(); track item.menuId) {
                <tr [class.row-enabled]="item.canView">
                  <td style="width: 82px;">
                    <input
                      type="number"
                      class="order-input"
                      [(ngModel)]="item.displayOrder"
                      min="1"
                      max="9999"
                    />
                  </td>
                  <td>
                    <div class="menu-name-cell">
                      <i [class]="item.icon + ' menu-icon-preview'"></i>
                      <div>
                        <div class="menu-key">{{ item.menuKey }}</div>
                        @if (isProtectedForSelectedRole(item)) {
                          <span class="locked-pill">Fail-safe</span>
                        }
                      </div>
                    </div>
                  </td>
                  <td>
                    <input
                      type="text"
                      class="label-input"
                      [(ngModel)]="item.label"
                      maxlength="100"
                    />
                  </td>
                  <td><code class="route-code">{{ item.route }}</code></td>
                  <td>
                    <select class="placement-select" [(ngModel)]="item.placement">
                      <option value="SIDEBAR">SIDEBAR</option>
                      <option value="NAVBAR">NAVBAR</option>
                      <option value="BOTH">BOTH</option>
                    </select>
                  </td>
                  <td class="text-center">
                    <label class="switch">
                      <input
                        type="checkbox"
                        [(ngModel)]="item.canView"
                        [disabled]="isProtectedForSelectedRole(item)"
                      />
                      <span class="slider"></span>
                    </label>
                  </td>
                  <td class="text-center">
                    <input type="checkbox" class="chk" [(ngModel)]="item.canCreate" [disabled]="!item.canView" />
                  </td>
                  <td class="text-center">
                    <input type="checkbox" class="chk" [(ngModel)]="item.canEdit" [disabled]="!item.canView" />
                  </td>
                  <td class="text-center">
                    <input type="checkbox" class="chk" [(ngModel)]="item.canDelete" [disabled]="!item.canView" />
                  </td>
                  <td class="text-center">
                    <input type="checkbox" class="chk" [(ngModel)]="item.canApprove" [disabled]="!item.canView" />
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
    </div>
  `,
  styles: [`
    .perm-container { padding: 1.5rem; max-width: 1460px; margin: 0 auto; }

    .page-header {
      display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem; margin-bottom: 1.25rem; flex-wrap: wrap;
      h1 { font-size: 1.5rem; font-weight: 700; color: #0f172a; margin: 0; display: flex; align-items: center; gap: 0.55rem; i { color: #2563eb; } }
      p { margin: 0.35rem 0 0; color: #64748b; font-size: 0.88rem; max-width: 780px; }
    }
    .header-actions { display: flex; gap: 0.65rem; }

    .role-tabs-card {
      background: #fff; border: 1px solid #e2e8f0; border-radius: 0.75rem; padding: 1rem 1.15rem; margin-bottom: 1rem;
      box-shadow: 0 1px 2px rgba(0,0,0,0.03);
    }
    .role-tabs-header { display: flex; flex-direction: column; gap: 0.6rem; margin-bottom: 0.9rem; }
    .section-label { font-size: 0.82rem; font-weight: 700; color: #334155; display: flex; align-items: center; gap: 0.4rem; i { color: #2563eb; } }
    .role-pills { display: flex; flex-wrap: wrap; gap: 0.45rem; }
    .role-pill {
      display: inline-flex; align-items: center; gap: 0.45rem; padding: 0.4rem 0.8rem; border-radius: 9999px;
      border: 1px solid #cbd5e1; background: #f8fafc; color: #334155; font-size: 0.82rem; font-weight: 600; cursor: pointer;
      small { background: #e2e8f0; color: #1e293b; border-radius: 9999px; padding: 0.05rem 0.45rem; font-size: 0.72rem; }
      &:hover { border-color: #2563eb; color: #1d4ed8; }
      &.active {
        background: #2563eb; border-color: #2563eb; color: #fff;
        small { background: rgba(255,255,255,0.22); color: #fff; }
      }
    }

    .matrix-toolbar { display: flex; gap: 0.75rem; justify-content: space-between; align-items: center; flex-wrap: wrap; }
    .search-box {
      position: relative; flex: 1; min-width: 240px; max-width: 440px;
      .search-icon { position: absolute; left: 0.85rem; top: 50%; transform: translateY(-50%); color: #94a3b8; }
      input {
        width: 100%; padding: 0.55rem 0.85rem 0.55rem 2.35rem; border: 1px solid #cbd5e1; border-radius: 0.5rem;
        font-size: 0.85rem; outline: none; box-sizing: border-box;
        &:focus { border-color: #2563eb; }
      }
    }
    .quick-actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }

    .table-card {
      background: #fff; border: 1px solid #e2e8f0; border-radius: 0.75rem; overflow-x: auto; box-shadow: 0 1px 3px rgba(0,0,0,0.05);
    }
    .data-table {
      width: 100%; border-collapse: collapse; text-align: left; font-size: 0.85rem;
      th { background: #f8fafc; padding: 0.75rem 0.8rem; font-weight: 600; color: #475569; border-bottom: 1px solid #e2e8f0; white-space: nowrap; }
      td { padding: 0.62rem 0.8rem; border-bottom: 1px solid #f1f5f9; vertical-align: middle; }
      tbody tr { opacity: 0.72; &.row-enabled { opacity: 1; background: #fcfdff; } &:hover { background: #f8fafc; opacity: 1; } }
    }
    .text-center { text-align: center; }

    .order-input {
      width: 64px; padding: 0.35rem 0.45rem; border: 1px solid #cbd5e1; border-radius: 6px; font-size: 0.82rem;
    }
    .label-input {
      width: 100%; min-width: 170px; padding: 0.38rem 0.55rem; border: 1px solid #cbd5e1; border-radius: 6px; font-size: 0.84rem;
      &:focus { border-color: #2563eb; outline: none; }
    }
    .placement-select {
      padding: 0.36rem 0.5rem; border: 1px solid #cbd5e1; border-radius: 6px; font-size: 0.8rem; background: #fff;
    }
    .menu-name-cell { display: flex; align-items: center; gap: 0.6rem; }
    .menu-icon-preview { width: 18px; text-align: center; color: #2563eb; }
    .menu-key { font-weight: 600; color: #0f172a; }
    .locked-pill { display: inline-block; font-size: 0.68rem; padding: 0.08rem 0.4rem; border-radius: 4px; background: #eff6ff; color: #1d4ed8; font-weight: 600; }
    .route-code { font-size: 0.78rem; color: #475569; background: #f1f5f9; padding: 0.15rem 0.4rem; border-radius: 4px; }

    .chk { width: 16px; height: 16px; cursor: pointer; }
    .switch {
      position: relative; display: inline-block; width: 38px; height: 21px;
      input { opacity: 0; width: 0; height: 0; }
      .slider {
        position: absolute; cursor: pointer; inset: 0; background: #cbd5e1; border-radius: 21px; transition: 0.2s;
        &::before {
          content: ''; position: absolute; height: 15px; width: 15px; left: 3px; bottom: 3px;
          background: #fff; border-radius: 50%; transition: 0.2s;
        }
      }
      input:checked + .slider { background: #16a34a; }
      input:checked + .slider::before { transform: translateX(17px); }
      input:disabled + .slider { opacity: 0.6; cursor: not-allowed; }
    }

    .btn {
      display: inline-flex; align-items: center; gap: 0.4rem; padding: 0.5rem 0.95rem; border-radius: 0.5rem;
      font-size: 0.86rem; font-weight: 600; cursor: pointer; border: 1px solid transparent;
      &:disabled { opacity: 0.55; cursor: not-allowed; }
      &.btn-primary { background: #2563eb; color: #fff; &:hover:not(:disabled) { background: #1d4ed8; } }
      &.btn-outline { background: #fff; border: 1px solid #cbd5e1; color: #334155; &:hover:not(:disabled) { background: #f8fafc; } }
      &.btn-sm { padding: 0.35rem 0.7rem; font-size: 0.8rem; }
    }

    .loading-state {
      text-align: center; padding: 3.5rem 2rem; background: #fff; border: 1px solid #e2e8f0; border-radius: 0.75rem; color: #64748b;
      i { font-size: 2rem; color: #2563eb; margin-bottom: 0.6rem; }
    }

    .alert {
      display: flex; align-items: center; gap: 0.65rem; padding: 0.8rem 1rem; border-radius: 0.5rem; margin-bottom: 1rem; font-size: 0.88rem;
      .banner-close { margin-left: auto; background: none; border: none; font-size: 1.2rem; cursor: pointer; color: inherit; }
      &.alert-danger { background: #fef2f2; border: 1px solid #fecaca; color: #991b1b; }
      &.alert-success { background: #f0fdf4; border: 1px solid #bbf7d0; color: #166534; }
    }
  `],
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class RolePermissionsComponent implements OnInit {
  readonly allRows = signal<RoleMenuMatrixItem[]>([]);
  readonly selectedRoleId = signal<number | null>(null);
  readonly searchText = signal<string>('');
  readonly loading = signal<boolean>(false);
  readonly saving = signal<boolean>(false);
  readonly toastMessage = signal<string | null>(null);
  readonly errorMessage = signal<string | null>(null);

  readonly roles = computed(() => {
    const map = new Map<number, string>();
    for (const r of this.allRows()) {
      if (!map.has(r.roleId)) map.set(r.roleId, r.roleName);
    }
    return Array.from(map.entries()).map(([roleId, roleName]) => ({ roleId, roleName }));
  });

  readonly currentRoleRows = computed(() => {
    const rid = this.selectedRoleId();
    if (!rid) return [];
    return this.allRows().filter((r) => r.roleId === rid);
  });

  readonly filteredRoleRows = computed(() => {
    const q = this.searchText().trim().toLowerCase();
    const rows = this.currentRoleRows();
    if (!q) return rows;
    return rows.filter(
      (r) =>
        r.label.toLowerCase().includes(q) ||
        r.menuKey.toLowerCase().includes(q) ||
        r.route.toLowerCase().includes(q)
    );
  });

  constructor(
    private readonly api: ApiService,
    private readonly menuService: MenuPermissionService
  ) {}

  ngOnInit(): void {
    this.loadMatrix();
  }

  loadMatrix(): void {
    this.loading.set(true);
    this.errorMessage.set(null);
    this.api.get<RoleMenuMatrixItem[]>('/api/v1/admin/role-menus').subscribe({
      next: (items) => {
        const list = (items || []).map((x) => ({ ...x }));
        this.allRows.set(list);
        if (!this.selectedRoleId() && list.length > 0) {
          this.selectedRoleId.set(list[0].roleId);
        }
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.errorMessage.set(err.error?.detail || 'Failed to load role menu matrix.');
      },
    });
  }

  selectRole(roleId: number): void {
    this.selectedRoleId.set(roleId);
  }

  countVisibleForRole(roleId: number): number {
    return this.allRows().filter((r) => r.roleId === roleId && r.canView).length;
  }

  isProtectedForSelectedRole(item: RoleMenuMatrixItem): boolean {
    return item.roleId === 1 && ['dashboard', 'users', 'role-permissions'].includes(item.menuKey);
  }

  toggleAllVisible(grant: boolean): void {
    for (const item of this.filteredRoleRows()) {
      if (this.isProtectedForSelectedRole(item)) {
        item.canView = true;
      } else {
        item.canView = grant;
      }
    }
  }

  saveChanges(): void {
    const rid = this.selectedRoleId();
    if (!rid) return;

    const payload = {
      roleId: rid,
      permissions: this.currentRoleRows().map((r) => ({
        menuId: r.menuId,
        canView: r.canView,
        canCreate: r.canCreate,
        canEdit: r.canEdit,
        canDelete: r.canDelete,
        canApprove: r.canApprove,
        displayOrder: Number(r.displayOrder) || 100,
        label: r.label,
        placement: r.placement,
      })),
    };

    this.saving.set(true);
    this.toastMessage.set(null);
    this.errorMessage.set(null);

    this.api.post('/api/v1/admin/role-menus', payload).subscribe({
      next: () => {
        this.saving.set(false);
        const roleName = this.roles().find((x) => x.roleId === rid)?.roleName || `Role #${rid}`;
        this.toastMessage.set(`Saved menu permissions for ${roleName}. Changes apply on refresh without any deployment.`);
        this.menuService.loadMyMenus(true).subscribe();
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(err.error?.detail || 'Failed to save role permissions.');
      },
    });
  }
}
