import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Dialog } from '@angular/cdk/dialog';
import { AuthService } from '../../../core/services/auth.service';
import { AlertService } from '../../../core/services/alert.service';
import { UserRole, ROLE_LEVELS } from '../../../core/models/user.model';
import {
  UserManagementService,
  UserListItem,
  UserFilter,
  ZoneOption,
  RoleOption,
  CreateUserRequest,
} from './user-management.service';
import { CreateUserDialogComponent, CreateUserDialogData } from './create-user-dialog.component';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components/confirm-dialog/confirm-dialog.component';


@Component({
  selector: 'app-user-management',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <!-- Page Header -->
      <div class="page-header">
        <div class="header-text">
          <h1 class="page-title">User Management</h1>
          <p class="page-subtitle">Manage system users, roles, and permissions.</p>
        </div>
        <button class="btn btn-primary" (click)="openCreateUserDialog()">
          <i class="fa-solid fa-user-plus me-1" aria-hidden="true"></i> Create User
        </button>
      </div>
    
      <!-- Filters -->
      <div class="filters-bar">
        <div class="search-input-wrapper">
          <i class="fa-solid fa-magnifying-glass search-icon" aria-hidden="true"></i>
          <input
            type="text"
            class="search-input"
            maxlength="100"
            placeholder="Search by name, username, or email..."
            [(ngModel)]="searchQuery"
            (ngModelChange)="onSearchChange($event)" />
        </div>
    
        <div class="filter-group">
          @if (isSuperAdmin()) {
            <select
              class="filter-select"
              [(ngModel)]="selectedZoneFilter"
              (ngModelChange)="onFilterChange()"
              >
              <option value="">All Companies</option>
              @for (zone of zones(); track zone) {
                <option [value]="zone.id">
                  {{ zone.name }}
                </option>
              }
            </select>
          }
    
          <select
            class="filter-select"
            [(ngModel)]="selectedRoleFilter"
            (ngModelChange)="onFilterChange()">
            <option value="">All Roles</option>
            @for (role of roles(); track role) {
              <option [value]="role.id">
                {{ role.name }}
              </option>
            }
          </select>
        </div>
      </div>
    
      <!-- Users Table -->
      <div class="table-card">
        <div class="table-container">
          @if (!loading()) {
            <table class="data-table">
              <thead>
                <tr>
                  <th>USER</th>
                  <th>ROLE</th>
                  <th>DEPARTMENT</th>
                  <th>COMPANY NAME</th>
                  <th>STATUS</th>
                  <th>LAST LOGIN</th>
                  <th class="actions-col">ACTIONS</th>
                </tr>
              </thead>
              <tbody>
                @if (users().length === 0) {
                  <tr>
                    <td colspan="7" class="empty-row">
                      <div class="empty-state">
                        <i class="fa-solid fa-user-slash empty-icon" aria-hidden="true"></i>
                        <p class="empty-text">No users found matching your criteria.</p>
                      </div>
                    </td>
                  </tr>
                }
                @for (user of users(); track user) {
                  <tr>
                    <td>
                      <div class="user-info">
                        <div class="user-avatar">{{ getInitials(user.fullName) }}</div>
                        <div class="user-details">
                          <span class="user-name">{{ user.fullName }}</span>
                          <span class="user-email">{{ user.email }}</span>
                        </div>
                      </div>
                    </td>
                    <td>
                      <span class="role-badge" [attr.data-role]="user.role || user.roleName">
                        {{ user.roleName || user.role || '—' }}
                      </span>
                    </td>
                    <td>{{ user.departmentName || '—' }}</td>
                    <td>{{ user.zoneName || '—' }}</td>
                    <td>
                      <span class="status-pill" [class.status-active]="user.isActive" [class.status-inactive]="!user.isActive">
                        {{ user.isActive ? 'Active' : 'Inactive' }}
                      </span>
                    </td>
                    <td class="last-login">
                      {{ user.lastLoginAt ? (user.lastLoginAt | date:'dd MMM yyyy, HH:mm') : 'Never' }}
                    </td>
                    <td class="actions-col">
                      @if (user.isActive) {
                        <button
                          class="btn-action btn-deactivate"
                          (click)="confirmDeactivate(user)"
                          title="Deactivate User">
                          <i class="fa-solid fa-user-xmark" aria-hidden="true"></i>
                        </button>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <div class="loading-state">
              <div class="loading-spinner"></div>
              <p>Loading users...</p>
            </div>
          }
        </div>
    
        <!-- Pagination -->
        @if (totalRecords() > 0) {
          <div class="pagination">
            <div class="pagination-info">
              Showing {{ startRecord() }} to {{ endRecord() }} of {{ totalRecords() }} users
            </div>
            <div class="pagination-controls">
              <button
                class="btn-page"
                [disabled]="currentPage() === 1"
                (click)="goToPage(currentPage() - 1)">
                &lsaquo; Prev
              </button>
              <span class="page-indicator">Page {{ currentPage() }} of {{ totalPages() }}</span>
              <button
                class="btn-page"
                [disabled]="currentPage() === totalPages()"
                (click)="goToPage(currentPage() + 1)">
                Next &rsaquo;
              </button>
            </div>
          </div>
        }
      </div>
    </div>
    
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .page-container {
      padding: vars.$spacing-lg;
      max-width: 1400px;
      margin: 0 auto;
    }

    .page-header {
      display: flex;
      align-items: flex-start;
      justify-content: space-between;
      margin-bottom: vars.$spacing-lg;
    }

    .header-text {
      flex: 1;
    }

    .page-title {
      margin: 0 0 4px;
      font-size: 24px;
      font-weight: 700;
      color: vars.$text-primary;
      font-family: 'Georgia', serif;
    }

    .page-subtitle {
      margin: 0;
      font-size: 14px;
      color: vars.$text-secondary;
    }

    .btn {
      padding: 10px 20px;
      border: none;
      border-radius: vars.$radius-md;
      font-size: 14px;
      font-weight: 500;
      cursor: pointer;
      transition: all 0.15s ease;
    }

    .btn-primary {
      background-color: vars.$primary-navy;
      color: vars.$text-inverse;

      &:hover {
        background-color: vars.$primary-navy-light;
      }
    }

    // Filters
    .filters-bar {
      display: flex;
      align-items: center;
      gap: vars.$spacing-md;
      margin-bottom: vars.$spacing-md;
      flex-wrap: wrap;
    }

    .search-input-wrapper {
      position: relative;
      flex: 1;
      min-width: 240px;
    }

    .search-icon {
      position: absolute;
      left: 12px;
      top: 50%;
      transform: translateY(-50%);
      font-size: 14px;
      opacity: 0.5;
    }

    .search-input {
      width: 100%;
      padding: 10px 12px 10px 36px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background: vars.$bg-card;
      transition: border-color 0.15s ease;

      &:focus {
        outline: none;
        border-color: vars.$accent-blue;
        box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
      }

      &::placeholder {
        color: vars.$text-muted;
      }
    }

    .filter-group {
      display: flex;
      gap: vars.$spacing-sm;
    }

    .filter-select {
      padding: 10px 32px 10px 12px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background-color: vars.$bg-card;
      appearance: none;
      background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='12' viewBox='0 0 12 12'%3E%3Cpath fill='%2364748b' d='M6 8L1 3h10z'/%3E%3C/svg%3E");
      background-repeat: no-repeat;
      background-position: right 12px center;
      cursor: pointer;
      min-width: 140px;

      &:focus {
        outline: none;
        border-color: vars.$accent-blue;
      }
    }

    // Table
    .table-card {
      background: vars.$bg-card;
      border-radius: vars.$radius-lg;
      box-shadow: vars.$shadow-sm;
      overflow: hidden;
    }

    .table-container {
      overflow-x: auto;
    }

    .data-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 14px;
    }

    thead {
      background-color: vars.$bg-page;
    }

    th {
      padding: 12px 16px;
      text-align: left;
      font-weight: 600;
      color: vars.$text-secondary;
      font-size: 12px;
      text-transform: uppercase;
      letter-spacing: 0.5px;
      border-bottom: 1px solid vars.$border-default;
      white-space: nowrap;
    }

    td {
      padding: 12px 16px;
      border-bottom: 1px solid vars.$border-light;
      color: vars.$text-primary;
      vertical-align: middle;
    }

    tbody tr {
      transition: background-color 0.15s ease;

      &:hover {
        background-color: vars.$bg-page;
      }
    }

    .actions-col {
      width: 80px;
      text-align: center;
    }

    // User info cell
    .user-info {
      display: flex;
      align-items: center;
      gap: vars.$spacing-sm;
    }

    .user-avatar {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 36px;
      height: 36px;
      border-radius: vars.$radius-full;
      background-color: vars.$primary-navy;
      color: vars.$text-inverse;
      font-size: 13px;
      font-weight: 600;
      flex-shrink: 0;
    }

    .user-details {
      display: flex;
      flex-direction: column;
    }

    .user-name {
      font-weight: 500;
      color: vars.$text-primary;
      font-size: 14px;
    }

    .user-email {
      font-size: 12px;
      color: vars.$text-muted;
    }

    // Role badge
    .role-badge {
      display: inline-block;
      padding: 4px 10px;
      border-radius: vars.$radius-full;
      font-size: 12px;
      font-weight: 500;
      background-color: vars.$bg-page;
      color: vars.$text-secondary;

      &[data-role="Super_Admin"] {
        background-color: rgba(139, 92, 246, 0.1);
        color: #7c3aed;
      }

      &[data-role="Zonal_Admin"] {
        background-color: rgba(59, 130, 246, 0.1);
        color: vars.$accent-blue;
      }

      &[data-role="Department_Head"] {
        background-color: rgba(249, 115, 22, 0.1);
        color: vars.$status-pending;
      }

      &[data-role="Staff"] {
        background-color: rgba(34, 197, 94, 0.1);
        color: vars.$status-active;
      }

      &[data-role="Operator"] {
        background-color: rgba(107, 114, 128, 0.1);
        color: vars.$status-archived;
      }
    }

    // Status pill
    .status-pill {
      display: inline-block;
      padding: 4px 10px;
      border-radius: vars.$radius-full;
      font-size: 12px;
      font-weight: 500;

      &.status-active {
        background-color: vars.$status-active-bg;
        color: vars.$status-active;
      }

      &.status-inactive {
        background-color: vars.$status-rejected-bg;
        color: vars.$status-rejected;
      }
    }

    .last-login {
      font-size: 13px;
      color: vars.$text-secondary;
    }

    // Action buttons
    .btn-action {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 32px;
      height: 32px;
      border: none;
      border-radius: vars.$radius-sm;
      cursor: pointer;
      font-size: 14px;
      transition: background-color 0.15s ease;
      margin: 0 auto;
    }

    .btn-deactivate {
      background-color: vars.$status-rejected-bg;
      color: vars.$status-rejected;

      &:hover {
        background-color: rgba(239, 68, 68, 0.2);
      }
    }

    // Empty state
    .empty-row {
      text-align: center;
      padding: 48px 16px;
    }

    .empty-state {
      display: flex;
      flex-direction: column;
      align-items: center;
      gap: vars.$spacing-sm;
    }

    .empty-icon {
      font-size: 48px;
      opacity: 0.3;
    }

    .empty-text {
      margin: 0;
      color: vars.$text-muted;
      font-size: 14px;
    }

    // Pagination
    .pagination {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 12px 16px;
      border-top: 1px solid vars.$border-default;
    }

    .pagination-info {
      font-size: 13px;
      color: vars.$text-secondary;
    }

    .pagination-controls {
      display: flex;
      align-items: center;
      gap: vars.$spacing-sm;
    }

    .page-indicator {
      font-size: 13px;
      color: vars.$text-secondary;
    }

    .btn-page {
      padding: 6px 12px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-sm;
      background: vars.$bg-card;
      color: vars.$text-primary;
      font-size: 13px;
      cursor: pointer;
      transition: all 0.15s ease;

      &:hover:not(:disabled) {
        border-color: vars.$accent-blue;
        color: vars.$accent-blue;
      }

      &:disabled {
        opacity: 0.4;
        cursor: not-allowed;
      }
    }

    // Loading state
    .loading-state {
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      padding: vars.$spacing-2xl;
      color: vars.$text-secondary;
    }

    .loading-spinner {
      width: 32px;
      height: 32px;
      border: 3px solid vars.$border-default;
      border-top-color: vars.$accent-blue;
      border-radius: 50%;
      animation: spin 0.8s linear infinite;
      margin-bottom: vars.$spacing-md;
    }

    @keyframes spin {
      to { transform: rotate(360deg); }
    }
  `],
})
export class UserManagementComponent implements OnInit {
  // State
  users = signal<UserListItem[]>([]);
  totalRecords = signal(0);
  currentPage = signal(1);
  loading = signal(false);
  zones = signal<ZoneOption[]>([]);
  roles = signal<RoleOption[]>([]);

  // Filters
  searchQuery = '';
  selectedZoneFilter = '';
  selectedRoleFilter = '';

  private readonly pageSize = 10;
  private searchTimeout: ReturnType<typeof setTimeout> | null = null;

  // Computed
  totalPages = computed(() => Math.ceil(this.totalRecords() / this.pageSize) || 1);
  startRecord = computed(() => (this.currentPage() - 1) * this.pageSize + 1);
  endRecord = computed(() => Math.min(this.currentPage() * this.pageSize, this.totalRecords()));

  constructor(
    private readonly userService: UserManagementService,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadUsers();
    this.loadFilters();
  }

  isSuperAdmin(): boolean {
    return this.authService.hasRole(UserRole.SuperAdmin);
  }

  getInitials(name: string): string {
    return name
      .split(' ')
      .map((n) => n.charAt(0))
      .slice(0, 2)
      .join('')
      .toUpperCase();
  }

  onSearchChange(query: string): void {
    if (this.searchTimeout) {
      clearTimeout(this.searchTimeout);
    }
    this.searchTimeout = setTimeout(() => {
      this.currentPage.set(1);
      this.loadUsers();
    }, 300);
  }

  onFilterChange(): void {
    this.currentPage.set(1);
    this.loadUsers();
  }

  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.currentPage.set(page);
    this.loadUsers();
  }

  openCreateUserDialog(): void {
    const currentUser = this.authService.currentUser();
    if (!currentUser) return;

    const isSuperAdmin = this.isSuperAdmin();
    const maxAssignableRoleLevel = isSuperAdmin
      ? ROLE_LEVELS[UserRole.SuperAdmin]
      : ROLE_LEVELS[UserRole.ZonalAdmin] - 1; // Zonal_Admin can assign up to Department_Head

    const dialogData: CreateUserDialogData = {
      zones: this.zones(),
      roles: this.roles(),
      lockedZoneId: isSuperAdmin ? undefined : currentUser.zoneId,
      maxAssignableRoleLevel,
    };

    const dialogRef = this.dialog.open<CreateUserRequest | null>(CreateUserDialogComponent, {
      data: dialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.createUser(result);
      }
    });
  }

  async confirmDeactivate(user: UserListItem): Promise<void> {
    const confirmed = await this.alertService.confirm(
      'Deactivate User',
      `Are you sure you want to deactivate "${user.fullName}"? This will immediately revoke all active sessions and prevent further login.`,
      'Deactivate User',
      'Cancel',
      true
    );

    if (confirmed) {
      this.deactivateUser(user.id);
    }
  }

  private loadUsers(): void {
    this.loading.set(true);

    const filter: UserFilter = {
      page: this.currentPage(),
      pageSize: this.pageSize,
      search: this.searchQuery.trim() || undefined,
      zoneId: this.selectedZoneFilter || undefined,
      roleId: this.selectedRoleFilter || undefined,
    };

    this.userService.getUsers(filter).subscribe({
      next: (result) => {
        this.users.set(result.items);
        this.totalRecords.set(result.totalCount);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
      },
    });
  }

  private loadFilters(): void {
    this.userService.getZones().subscribe({
      next: (zones) => this.zones.set(zones),
    });

    this.userService.getRoles().subscribe({
      next: (roles) => this.roles.set(roles),
    });
  }

  private createUser(request: CreateUserRequest): void {
    this.userService.createUser(request).subscribe({
      next: (res) => {
        this.loadUsers();
        const msg = res.whatsAppQueued
          ? `User "${request.fullName}" created successfully! Credentials have been queued for WhatsApp and Email delivery.`
          : `User "${request.fullName}" created successfully! Credentials queued for Email delivery.`;

        this.alertService.success('User Created (Pending Activation)', msg + '\nAccount Status: Pending First Login Activation.');
      },
      error: (err) => {
        this.alertService.error('Failed to Create User', err?.error?.detail || 'An unexpected error occurred.');
      }
    });
  }

  private deactivateUser(userId: string): void {
    this.userService.deactivateUser(userId).subscribe({
      next: () => {
        this.loadUsers();
        this.alertService.success('User Deactivated', 'User account has been deactivated successfully.');
      },
      error: (err) => {
        this.alertService.error('Deactivation Failed', err?.error?.detail || 'Could not deactivate user.');
      }
    });
  }
}
