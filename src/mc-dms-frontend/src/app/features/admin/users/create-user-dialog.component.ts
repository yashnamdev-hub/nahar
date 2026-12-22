import { Component, Inject, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import {
  UserManagementService,
  ZoneOption,
  DepartmentOption,
  RoleOption,
  CreateUserRequest,
} from './user-management.service';
import {
  NoWhitespaceDirective,
  DisallowSpacesDirective,
  TrimOnBlurDirective,
  EmailValidatorDirective,
} from '../../../shared/directives';
import { VALIDATION_LIMITS, VALIDATION_PATTERNS } from '../../../shared/constants';

export interface CreateUserDialogData {
  zones: ZoneOption[];
  roles: RoleOption[];
  /** Pre-selected zone for Zonal_Admin (they can only create in their zone) */
  lockedZoneId?: string;
  /** Maximum role level the current user can assign */
  maxAssignableRoleLevel: number;
}

@Component({
  selector: 'app-create-user-dialog',
  standalone: true,
  imports: [
    FormsModule,
    NoWhitespaceDirective,
    DisallowSpacesDirective,
    TrimOnBlurDirective,
    EmailValidatorDirective,
  ],
  template: `
    <div class="dialog-overlay" (click)="onCancel()">
      <div class="dialog-container" (click)="$event.stopPropagation()">
        <div class="dialog-header">
          <h3 class="dialog-title">Create New User</h3>
          <button class="btn-close" (click)="onCancel()" aria-label="Close">&times;</button>
        </div>
    
        <div class="dialog-body">
          <form (ngSubmit)="onSubmit()" #userForm="ngForm">
            <div class="form-row">
              <div class="form-group">
                <label for="fullName" class="form-label">Full Name <span class="required-asterisk">*</span></label>
                <input
                  id="fullName"
                  type="text"
                  class="form-input"
                  [(ngModel)]="fullName"
                  name="fullName"
                  required
                  appNoWhitespace
                  appTrimOnBlur
                  [attr.maxlength]="limits.FULL_NAME.MAX"
                  [class.input-error]="submitted() && !!fullNameError()"
                  placeholder="Enter full name" />
                @if (submitted() && fullNameError()) {
                  <span class="error-text">{{ fullNameError() }}</span>
                }
              </div>
    
              <div class="form-group">
                <label for="username" class="form-label">Username <span class="required-asterisk">*</span></label>
                <input
                  id="username"
                  type="text"
                  class="form-input"
                  [(ngModel)]="username"
                  name="username"
                  required
                  appNoWhitespace
                  appDisallowSpaces
                  appTrimOnBlur
                  [attr.maxlength]="limits.USERNAME.MAX"
                  [class.input-error]="submitted() && !!usernameError()"
                  placeholder="Enter username" />
                @if (submitted() && usernameError()) {
                  <span class="error-text">{{ usernameError() }}</span>
                }
              </div>
            </div>
    
            <div class="form-row">
              <div class="form-group">
                <label for="email" class="form-label">Email <span class="required-asterisk">*</span></label>
                <input
                  id="email"
                  type="email"
                  class="form-input"
                  [(ngModel)]="email"
                  name="email"
                  required
                  appEmail
                  appDisallowSpaces
                  appTrimOnBlur
                  [attr.maxlength]="limits.EMAIL.MAX"
                  [class.input-error]="submitted() && !!emailError()"
                  placeholder="Enter email address" />
                @if (submitted() && emailError()) {
                  <span class="error-text">{{ emailError() }}</span>
                }
              </div>
    
              <div class="form-group">
                <label for="phone" class="form-label">Phone</label>
                <input
                  id="phone"
                  type="tel"
                  class="form-input"
                  [(ngModel)]="phone"
                  name="phone"
                  appDisallowSpaces
                  appTrimOnBlur
                  [attr.maxlength]="limits.PHONE.MAX"
                  [class.input-error]="submitted() && !!phoneError()"
                  placeholder="Enter 10-digit phone number" />
                @if (submitted() && phoneError()) {
                  <span class="error-text">{{ phoneError() }}</span>
                }
              </div>
            </div>
    
            <div class="form-row">
              <div class="form-group">
                <label for="whatsappNumber" class="form-label">WhatsApp Number</label>
                <input
                  id="whatsappNumber"
                  type="tel"
                  class="form-input"
                  [(ngModel)]="whatsappNumber"
                  name="whatsappNumber"
                  appDisallowSpaces
                  appTrimOnBlur
                  [attr.maxlength]="limits.WHATSAPP.MAX"
                  [class.input-error]="submitted() && !!whatsappError()"
                  placeholder="Enter 10-digit WhatsApp number" />
                @if (submitted() && whatsappError()) {
                  <span class="error-text">{{ whatsappError() }}</span>
                }
              </div>
    
              <div class="form-group">
                <label for="role" class="form-label">Role <span class="required-asterisk">*</span></label>
                <select
                  id="role"
                  class="form-select"
                  [(ngModel)]="selectedRoleId"
                  (ngModelChange)="onRoleChange($event)"
                  name="role"
                  required
                  [class.input-error]="submitted() && !selectedRoleId">
                  <option value="">Select Role</option>
                  @for (role of availableRoles(); track role) {
                    <option [value]="role.id">
                      {{ role.name }}
                    </option>
                  }
                </select>
                @if (submitted() && !selectedRoleId) {
                  <span class="error-text">Role is required</span>
                }
              </div>
            </div>
    
            @if (requiresZone()) {
              <div class="form-row">
                <div class="form-group">
                  <label for="zone" class="form-label">Company Name <span class="required-asterisk">*</span></label>
                  <select
                    id="zone"
                    class="form-select"
                    [(ngModel)]="selectedZoneId"
                    name="zone"
                    required
                    [disabled]="!!data.lockedZoneId"
                    (ngModelChange)="onZoneChange($event)"
                    [class.input-error]="submitted() && !selectedZoneId">
                    <option value="">Select Company</option>
                    @for (zone of data.zones; track zone) {
                      <option [value]="zone.id">
                        {{ zone.name }}
                      </option>
                    }
                  </select>
                  @if (submitted() && !selectedZoneId) {
                    <span class="error-text">Company is required</span>
                  }
                </div>

                @if (showDepartment()) {
                  <div class="form-group">
                    <label for="department" class="form-label">
                      Department
                      @if (requiresDepartment()) {
                        <span class="required-asterisk">*</span>
                      } @else {
                        <span>(Optional)</span>
                      }
                    </label>
                    <select
                      id="department"
                      class="form-select"
                      [(ngModel)]="selectedDepartmentId"
                      name="department"
                      [required]="requiresDepartment()"
                      [disabled]="filteredDepartments().length === 0"
                      [class.input-error]="submitted() && requiresDepartment() && !selectedDepartmentId">
                      <option value="">{{ requiresDepartment() ? 'Select Department' : 'All Departments (Optional)' }}</option>
                      @for (dept of filteredDepartments(); track dept) {
                        <option [value]="dept.id">
                          {{ dept.name }}
                        </option>
                      }
                    </select>
                    @if (submitted() && requiresDepartment() && !selectedDepartmentId) {
                      <span class="error-text">Department is required</span>
                    }
                  </div>
                }
              </div>
            }
    
            <div class="credentials-note">
              <span class="note-icon">&#128241;</span>
              <span class="note-text">Credentials will be auto-generated and dispatched via WhatsApp and Email. For security, passwords are never displayed after creation.</span>
            </div>
          </form>
        </div>
    
        <div class="dialog-footer">
          <button class="btn btn-cancel" (click)="onCancel()" [disabled]="loading()">Cancel</button>
          <button class="btn btn-primary" (click)="onSubmit()" [disabled]="loading()">
            @if (loading()) {
              <span class="spinner"></span>
            }
            {{ loading() ? 'Creating...' : 'Create User' }}
          </button>
        </div>
      </div>
    </div>
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .dialog-overlay {
      position: fixed;
      inset: 0;
      display: flex;
      align-items: center;
      justify-content: center;
      background-color: rgba(0, 0, 0, 0.5);
      z-index: vars.$z-modal;
      padding: vars.$spacing-md;
    }

    .dialog-container {
      background-color: vars.$bg-card;
      border-radius: vars.$radius-lg;
      box-shadow: vars.$shadow-lg;
      width: 100%;
      max-width: 640px;
      max-height: 90vh;
      overflow-y: auto;
    }

    .dialog-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: vars.$spacing-lg;
      border-bottom: 1px solid vars.$border-light;
    }

    .dialog-title {
      margin: 0;
      font-size: 18px;
      font-weight: 600;
      color: vars.$text-primary;
    }

    .btn-close {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 32px;
      height: 32px;
      border: none;
      border-radius: vars.$radius-sm;
      background: transparent;
      font-size: 24px;
      color: vars.$text-secondary;
      cursor: pointer;
      transition: background-color 0.15s ease;

      &:hover {
        background-color: vars.$bg-page;
        color: vars.$text-primary;
      }
    }

    .dialog-body {
      padding: vars.$spacing-lg;
    }

    .form-row {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: vars.$spacing-md;
      margin-bottom: vars.$spacing-md;

      @media (max-width: vars.$breakpoint-sm) {
        grid-template-columns: 1fr;
      }
    }

    .form-group {
      display: flex;
      flex-direction: column;
    }

    .form-label {
      font-size: 13px;
      font-weight: 500;
      color: vars.$text-secondary;
      margin-bottom: vars.$spacing-xs;
    }

    .form-input,
    .form-select {
      padding: 10px 12px;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background-color: vars.$bg-card;
      transition: border-color 0.15s ease;

      &:focus {
        outline: none;
        border-color: vars.$accent-blue;
        box-shadow: 0 0 0 3px rgba(59, 130, 246, 0.1);
      }

      &:disabled {
        background-color: vars.$bg-page;
        color: vars.$text-muted;
        cursor: not-allowed;
      }

      &.input-error {
        border-color: vars.$status-rejected;
      }
    }

    .form-select {
      appearance: none;
      background-image: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='12' viewBox='0 0 12 12'%3E%3Cpath fill='%2364748b' d='M6 8L1 3h10z'/%3E%3C/svg%3E");
      background-repeat: no-repeat;
      background-position: right 12px center;
      padding-right: 32px;
    }

    .error-text {
      font-size: 12px;
      color: vars.$status-rejected;
      margin-top: 4px;
    }

    .credentials-note {
      display: flex;
      align-items: center;
      gap: vars.$spacing-sm;
      padding: vars.$spacing-md;
      background-color: rgba(59, 130, 246, 0.05);
      border: 1px solid rgba(59, 130, 246, 0.15);
      border-radius: vars.$radius-md;
      margin-top: vars.$spacing-sm;
    }

    .note-icon {
      font-size: 18px;
      flex-shrink: 0;
    }

    .note-text {
      font-size: 13px;
      color: vars.$text-secondary;
      line-height: 1.4;
    }

    .dialog-footer {
      display: flex;
      align-items: center;
      justify-content: flex-end;
      gap: vars.$spacing-sm;
      padding: vars.$spacing-md vars.$spacing-lg;
      border-top: 1px solid vars.$border-light;
      background-color: vars.$bg-page;
    }

    .btn {
      padding: 10px 20px;
      border: none;
      border-radius: vars.$radius-md;
      font-size: 14px;
      font-weight: 500;
      cursor: pointer;
      transition: all 0.15s ease;

      &:disabled {
        opacity: 0.6;
        cursor: not-allowed;
      }
    }

    .btn-cancel {
      background-color: vars.$bg-card;
      border: 1px solid vars.$border-default;
      color: vars.$text-secondary;

      &:hover:not(:disabled) {
        background-color: vars.$bg-page;
        color: vars.$text-primary;
      }
    }

    .btn-primary {
      display: flex;
      align-items: center;
      gap: vars.$spacing-sm;
      background-color: vars.$primary-navy;
      color: vars.$text-inverse;

      &:hover:not(:disabled) {
        background-color: vars.$primary-navy-light;
      }
    }

    .spinner {
      display: inline-block;
      width: 14px;
      height: 14px;
      border: 2px solid rgba(255, 255, 255, 0.3);
      border-top-color: vars.$text-inverse;
      border-radius: 50%;
      animation: spin 0.6s linear infinite;
    }

    @keyframes spin {
      to { transform: rotate(360deg); }
    }
      .required-asterisk {
  color: #b71727 ;
  
}
  `],
})
export class CreateUserDialogComponent implements OnInit {
  limits = VALIDATION_LIMITS;
  patterns = VALIDATION_PATTERNS;

  fullName = '';
  username = '';
  email = '';
  phone = '';
  whatsappNumber = '';
  selectedRoleId = '';
  selectedZoneId = '';
  selectedDepartmentId = '';

  submitted = signal(false);
  loading = signal(false);

  departments = signal<DepartmentOption[]>([]);

  fullNameError(): string | null {
    if (!this.submitted()) return null;
    const val = this.fullName;
    if (!val || !val.trim()) {
      return 'Full name is required and cannot be only spaces.';
    }
    const trimmed = val.trim();
    if (trimmed.length < this.limits.FULL_NAME.MIN) {
      return `Full name must be at least ${this.limits.FULL_NAME.MIN} characters.`;
    }
    if (val.length > this.limits.FULL_NAME.MAX) {
      return `Full name cannot exceed ${this.limits.FULL_NAME.MAX} characters.`;
    }
    return null;
  }

  usernameError(): string | null {
    if (!this.submitted()) return null;
    const val = this.username;
    if (!val || !val.trim()) {
      return 'Username is required.';
    }
    if (/\s/.test(val)) {
      return 'Username cannot contain spaces.';
    }
    if (val.length < this.limits.USERNAME.MIN) {
      return `Username must be at least ${this.limits.USERNAME.MIN} characters.`;
    }
    if (val.length > this.limits.USERNAME.MAX) {
      return `Username cannot exceed ${this.limits.USERNAME.MAX} characters.`;
    }
    if (!this.patterns.USERNAME.test(val)) {
      return 'Username can only contain letters, numbers, dots, hyphens, and underscores.';
    }
    return null;
  }

  emailError(): string | null {
    if (!this.submitted()) return null;
    const val = this.email;
    if (!val || !val.trim()) {
      return 'Email is required.';
    }
    if (/\s/.test(val)) {
      return 'Email cannot contain spaces.';
    }
    if (val.length > this.limits.EMAIL.MAX) {
      return `Email cannot exceed ${this.limits.EMAIL.MAX} characters.`;
    }
    if (!this.patterns.EMAIL.test(val)) {
      return 'Please enter a valid email address.';
    }
    return null;
  }

  phoneError(): string | null {
    if (!this.submitted() || !this.phone) return null;
    const val = this.phone.trim();
    if (!val) return null;
    if (/\s/.test(this.phone)) {
      return 'Phone number cannot contain spaces.';
    }
    if (val.length !== this.limits.PHONE.LENGTH || !this.patterns.PHONE.test(val)) {
      return `Phone number must be a valid ${this.limits.PHONE.LENGTH}-digit mobile number.`;
    }
    return null;
  }

  whatsappError(): string | null {
    if (!this.submitted() || !this.whatsappNumber) return null;
    const val = this.whatsappNumber.trim();
    if (!val) return null;
    if (/\s/.test(this.whatsappNumber)) {
      return 'WhatsApp number cannot contain spaces.';
    }
    if (val.length !== this.limits.WHATSAPP.LENGTH || !this.patterns.PHONE.test(val)) {
      return `WhatsApp number must be a valid ${this.limits.WHATSAPP.LENGTH}-digit mobile number.`;
    }
    return null;
  }

  availableRoles = computed(() => {
    const roles = this.data.roles || [];
    if (!roles.length) return [];

    const maxLevel = this.data.maxAssignableRoleLevel;
    if (maxLevel !== undefined && maxLevel > 0) {
      const filtered = roles.filter((r) => !r.level || r.level <= maxLevel);
      if (filtered.length > 0) return filtered;
    }

    return roles;
  });

  filteredDepartments = computed(() => {
    const all = this.departments();
    if (!all || all.length === 0) return [];
    if (!this.selectedZoneId) return all;
    const filtered = all.filter((d) => d.zoneId && String(d.zoneId) === String(this.selectedZoneId));
    return filtered.length > 0 ? filtered : all;
  });

  constructor(
    public dialogRef: DialogRef<CreateUserRequest | null>,
    @Inject(DIALOG_DATA) public data: CreateUserDialogData,
    private readonly userService: UserManagementService
  ) {}

  ngOnInit(): void {
    this.loadDepartments();
    if (this.data.lockedZoneId) {
      this.selectedZoneId = this.data.lockedZoneId;
    }
  }

  onRoleChange(roleId: string | number): void {
    this.selectedRoleId = String(roleId);
    if (!this.requiresZone()) {
      this.selectedZoneId = '';
      this.selectedDepartmentId = '';
    } else {
      if (this.data.lockedZoneId) {
        this.selectedZoneId = this.data.lockedZoneId;
      }
      if (!this.showDepartment()) {
        this.selectedDepartmentId = '';
      }
    }
  }

  private getSelectedRoleName(): string {
    if (!this.selectedRoleId) return '';
    const role = this.data.roles?.find((r) => String(r.id) === String(this.selectedRoleId));
    return (role?.name || '').trim().toLowerCase();
  }

  requiresZone(): boolean {
    const name = this.getSelectedRoleName();
    const id = String(this.selectedRoleId);
    return (
      id === '2' ||
      id === '3' ||
      id === '4' ||
      id === '5' ||
      name.includes('department admin') ||
      name.includes('department_admin') ||
      name.includes('zonal admin') ||
      name.includes('zonal_admin') ||
      name.includes('department hod') ||
      name.includes('department_hod') ||
      name.includes('department head') ||
      name.includes('department_head') ||
      name.includes('department maker') ||
      name.includes('department_maker') ||
      name.includes('department checker') ||
      name.includes('department_checker')
    );
  }

  showDepartment(): boolean {
    const name = this.getSelectedRoleName();
    const id = String(this.selectedRoleId);
    // Department Admin gets Zone only (all 4 zones: A, B, C, D)
    if (
      id === '2' ||
      name.includes('department admin') ||
      name.includes('department_admin') ||
      name.includes('zonal admin') ||
      name.includes('zonal_admin')
    ) {
      return false;
    }
    return this.requiresZone();
  }

  requiresDepartment(): boolean {
    const name = this.getSelectedRoleName();
    const id = String(this.selectedRoleId);
    // Department Checker validates across all departments/branches in assigned blocks (optional department)
    if (
      id === '5' ||
      name.includes('department checker') ||
      name.includes('department_checker')
    ) {
      return false;
    }
    return this.showDepartment();
  }

  onZoneChange(zoneId: string): void {
    this.selectedDepartmentId = '';
    this.selectedZoneId = zoneId;
  }

  onSubmit(): void {
    this.submitted.set(true);

    if (
      this.fullNameError() ||
      this.usernameError() ||
      this.emailError() ||
      this.phoneError() ||
      this.whatsappError() ||
      !this.selectedRoleId
    ) {
      return;
    }

    if (this.requiresZone() && !this.selectedZoneId) {
      return;
    }

    if (this.requiresDepartment() && !this.selectedDepartmentId) {
      return;
    }

    const request: CreateUserRequest = {
      fullName: this.fullName.trim(),
      username: this.username.trim(),
      email: this.email.trim(),
      phone: this.phone.trim() || undefined,
      whatsappNumber: this.whatsappNumber.trim() || undefined,
      roleId: Number(this.selectedRoleId),
      departmentId: this.showDepartment() && this.selectedDepartmentId ? Number(this.selectedDepartmentId) : undefined,
      zoneId: this.requiresZone() && this.selectedZoneId ? Number(this.selectedZoneId) : undefined,
    };

    this.dialogRef.close(request);
  }

  onCancel(): void {
    this.dialogRef.close(null);
  }

  private loadDepartments(): void {
    this.userService.getDepartments().subscribe({
      next: (departments) => this.departments.set(departments),
    });
  }
}
