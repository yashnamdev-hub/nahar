import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Dialog } from '@angular/cdk/dialog';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { AuthService } from '../../../core/services/auth.service';
import { AlertService } from '../../../core/services/alert.service';
import { MenuPermissionService } from '../../../core/services/menu-permission.service';
import { UserRole } from '../../../core/models/user.model';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components';
import {
  CategoriesService,
  CategoryDetail,
  DepartmentDetail,
  ZoneLookupOption,
} from './categories.service';
import {
  CategoryFormDialogComponent,
  CategoryFormDialogData,
  CategoryFormResult,
} from './category-form-dialog.component';
import {
  DepartmentFormDialogComponent,
  DepartmentFormDialogData,
  DepartmentFormResult,
} from './department-form-dialog.component';

@Component({
  selector: 'app-categories',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './categories.component.html',
  styleUrl: './categories.component.scss',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class CategoriesComponent implements OnInit {
  departments = signal<DepartmentDetail[]>([]);
  categories = signal<CategoryDetail[]>([]);
  zones = signal<ZoneLookupOption[]>([]);
  selectedDepartmentId = signal<number | null>(null);
  searchQuery = signal('');
  loading = signal(true);
  saving = signal(false);

  canManage = computed(() => {
    const perm = this.menuPermissionService.getPermission('categories');
    if (perm && (perm.canCreate || perm.canEdit || perm.canDelete)) {
      return true;
    }
    return (
      this.authService.hasMinimumLevel(4) ||
      this.authService.hasRole(UserRole.AgencyAdmin)
    );
  });

  selectedDepartment = computed(() => {
    const id = this.selectedDepartmentId();
    if (id === null) return null;
    return this.departments().find((d) => d.id === id) ?? null;
  });

  filteredDepartments = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const list = this.departments();
    if (!query) return list;
    return list.filter(
      (d) =>
        d.name.toLowerCase().includes(query) ||
        (d.code && d.code.toLowerCase().includes(query)) ||
        this.categories().some(
          (c) =>
            c.departmentId === d.id &&
            (c.name.toLowerCase().includes(query) ||
              (c.description && c.description.toLowerCase().includes(query)))
        )
    );
  });

  filteredCategories = computed(() => {
    const deptId = this.selectedDepartmentId();
    const query = this.searchQuery().trim().toLowerCase();

    return this.categories().filter((c) => {
      if (deptId !== null && c.departmentId !== deptId) {
        return false;
      }
      if (!query) return true;
      return (
        c.name.toLowerCase().includes(query) ||
        (c.description && c.description.toLowerCase().includes(query)) ||
        (c.departmentName && c.departmentName.toLowerCase().includes(query))
      );
    });
  });

  totalCategoriesCount = computed(() => this.categories().length);

  constructor(
    private readonly categoriesService: CategoriesService,
    private readonly authService: AuthService,
    private readonly alertService: AlertService,
    private readonly menuPermissionService: MenuPermissionService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadData();
  }

  selectDepartment(departmentId: number | null): void {
    this.selectedDepartmentId.set(departmentId);
  }

  onAddDepartment(): void {
    const dialogRef = this.dialog.open<DepartmentFormResult>(DepartmentFormDialogComponent, {
      data: {
        mode: 'create',
        zones: this.zones(),
      } as DepartmentFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService.createDepartment(result).subscribe({
        next: (res) => {
          this.saving.set(false);
          if (res?.departmentId) {
            this.selectedDepartmentId.set(res.departmentId);
          }
          this.alertService.success('Department Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Create Department',
            this.extractErrorMessage(err, 'Could not create department.')
          );
        },
      });
    });
  }

  onEditDepartment(dept: DepartmentDetail, event: Event): void {
    event.stopPropagation();
    const dialogRef = this.dialog.open<DepartmentFormResult>(DepartmentFormDialogComponent, {
      data: {
        mode: 'edit',
        department: dept,
        zones: this.zones(),
      } as DepartmentFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService
        .updateDepartment(dept.id, {
          name: result.name,
          code: result.code,
          zoneId: result.zoneId,
          isActive: dept.isActive,
        })
        .subscribe({
          next: () => {
            this.saving.set(false);
            this.alertService.success('Department Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error(
              'Failed to Update Department',
              this.extractErrorMessage(err, 'Could not update department.')
            );
          },
        });
    });
  }

  onDeleteDepartment(dept: DepartmentDetail, event: Event): void {
    event.stopPropagation();

    if (dept.documentCount > 0) {
      this.alertService.warning(
        'Cannot Remove Department',
        `"${dept.name}" currently has ${dept.documentCount} active document(s). Reassign or remove those documents before removing this department.`
      );
      return;
    }

    const subText =
      dept.categoryCount > 0
        ? ` This will also remove/deactivate ${dept.categoryCount} sub-categor${dept.categoryCount === 1 ? 'y' : 'ies'} inside it.`
        : '';

    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove Department',
        message: `Are you sure you want to remove "${dept.name}"?${subText}`,
        confirmText: 'Remove',
        cancelText: 'Cancel',
        confirmColor: 'danger',
      } as ConfirmDialogData,
    });

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;
      this.saving.set(true);
      this.categoriesService.deleteDepartment(dept.id).subscribe({
        next: () => {
          this.saving.set(false);
          if (this.selectedDepartmentId() === dept.id) {
            this.selectedDepartmentId.set(null);
          }
          this.alertService.success('Department Removed', `"${dept.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Remove Department',
            this.extractErrorMessage(err, 'Could not remove department.')
          );
        },
      });
    });
  }

  onAddCategory(preselectedDepartmentId?: number | null): void {
    const depts = this.departments();
    if (depts.length === 0) {
      this.alertService.warning(
        'No Department Found',
        'Please add a Department (Main Category) first before creating sub-categories.'
      );
      return;
    }

    const dialogRef = this.dialog.open<CategoryFormResult>(CategoryFormDialogComponent, {
      data: {
        mode: 'create',
        departments: depts,
        defaultDepartmentId: preselectedDepartmentId ?? this.selectedDepartmentId() ?? depts[0].id,
      } as CategoryFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService.createCategory(result).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Sub-Category Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Create Sub-Category',
            this.extractErrorMessage(err, 'Could not create sub-category.')
          );
        },
      });
    });
  }

  onEditCategory(category: CategoryDetail): void {
    const dialogRef = this.dialog.open<CategoryFormResult>(CategoryFormDialogComponent, {
      data: {
        mode: 'edit',
        category,
        departments: this.departments(),
        defaultDepartmentId: category.departmentId ?? this.selectedDepartmentId(),
      } as CategoryFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService
        .updateCategory(category.id, {
          name: result.name,
          description: result.description,
          departmentId: result.departmentId,
          isActive: category.isActive,
        })
        .subscribe({
          next: () => {
            this.saving.set(false);
            this.alertService.success('Sub-Category Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error(
              'Failed to Update Sub-Category',
              this.extractErrorMessage(err, 'Could not update sub-category.')
            );
          },
        });
    });
  }

  onDeleteCategory(category: CategoryDetail): void {
    if (category.documentCount > 0) {
      this.alertService.warning(
        'Cannot Remove Sub-Category',
        `"${category.name}" currently has ${category.documentCount} active document(s). Reassign or delete those documents first.`
      );
      return;
    }

    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove Sub-Category',
        message: `Are you sure you want to remove "${category.name}"?`,
        confirmText: 'Remove',
        cancelText: 'Cancel',
        confirmColor: 'danger',
      } as ConfirmDialogData,
    });

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;
      this.saving.set(true);
      this.categoriesService.deleteCategory(category.id).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Sub-Category Removed', `"${category.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error(
            'Failed to Remove Sub-Category',
            this.extractErrorMessage(err, 'Could not remove sub-category.')
          );
        },
      });
    });
  }

  private loadData(): void {
    this.loading.set(true);

    forkJoin({
      departments: this.categoriesService.getDepartments(),
      categories: this.categoriesService.getCategories(),
      zones: this.categoriesService.getZones().pipe(catchError(() => of([] as ZoneLookupOption[]))),
    }).subscribe({
      next: ({ departments, categories, zones }) => {
        this.departments.set(departments ?? []);
        this.categories.set(categories ?? []);
        this.zones.set(zones ?? []);

        const currentSelected = this.selectedDepartmentId();
        if (currentSelected !== null && !(departments ?? []).some((d) => d.id === currentSelected)) {
          this.selectedDepartmentId.set(null);
        }

        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.alertService.error(
          'Failed to Load Departments & Categories',
          this.extractErrorMessage(err, 'Unable to load departments and sub-categories from the server.')
        );
      },
    });
  }

  private extractErrorMessage(err: any, fallback: string): string {
    if (!err) return fallback;
    if (typeof err === 'string') return err;
    return err.detail || err.message || err.title || fallback;
  }
}
