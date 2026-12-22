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
  SubCategoryDetail,
  DepartmentDetail,
  ZoneLookupOption,
} from './categories.service';
import {
  CategoryFormDialogComponent,
  CategoryFormDialogData,
  CategoryFormResult,
} from './category-form-dialog.component';
import {
  SubCategoryFormDialogComponent,
  SubCategoryFormDialogData,
  SubCategoryFormResult,
} from './sub-category-form-dialog.component';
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
  subCategories = signal<SubCategoryDetail[]>([]);
  zones = signal<ZoneLookupOption[]>([]);

  selectedDepartmentId = signal<number | null>(null);
  selectedCategoryId = signal<number | null>(null);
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

  selectedCategory = computed(() => {
    const id = this.selectedCategoryId();
    if (id === null) return null;
    return this.categories().find((c) => c.id === id) ?? null;
  });

  filteredDepartments = computed(() => {
    const query = this.searchQuery().trim().toLowerCase();
    const list = this.departments();
    if (!query) return list;
    return list.filter(
      (d) =>
        d.name.toLowerCase().includes(query) ||
        (d.code && d.code.toLowerCase().includes(query))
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
        (c.description && c.description.toLowerCase().includes(query))
      );
    });
  });

  filteredSubCategories = computed(() => {
    const deptId = this.selectedDepartmentId();
    const catId = this.selectedCategoryId();
    const query = this.searchQuery().trim().toLowerCase();

    return this.subCategories().filter((sc) => {
      if (catId !== null && sc.categoryId !== catId) {
        return false;
      }
      if (catId === null && deptId !== null && sc.departmentId !== deptId) {
        return false;
      }
      if (!query) return true;
      return (
        sc.name.toLowerCase().includes(query) ||
        (sc.description && sc.description.toLowerCase().includes(query)) ||
        (sc.categoryName && sc.categoryName.toLowerCase().includes(query))
      );
    });
  });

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
    const currentCat = this.selectedCategory();
    if (currentCat && departmentId !== null && currentCat.departmentId !== departmentId) {
      this.selectedCategoryId.set(null);
    }
  }

  selectCategory(categoryId: number | null): void {
    this.selectedCategoryId.set(categoryId);
  }

  getSubCategoryCount(categoryId: number): number {
    return this.subCategories().filter((s) => s.categoryId === categoryId).length;
  }

  // ─── Department CRUD ────────────────────────────────────────────────────────

  onAddDepartment(): void {
    const dialogRef = this.dialog.open<DepartmentFormResult>(DepartmentFormDialogComponent, {
      data: { mode: 'create', zones: this.zones() } as DepartmentFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService.createDepartment(result).subscribe({
        next: (res) => {
          this.saving.set(false);
          if (res?.departmentId) {
            this.selectedDepartmentId.set(res.departmentId);
            this.selectedCategoryId.set(null);
          }
          this.alertService.success('Department Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Create Department', this.extractErrorMessage(err, 'Could not create department.'));
        },
      });
    });
  }

  onEditDepartment(dept: DepartmentDetail, event: Event): void {
    event.stopPropagation();
    const dialogRef = this.dialog.open<DepartmentFormResult>(DepartmentFormDialogComponent, {
      data: { mode: 'edit', department: dept, zones: this.zones() } as DepartmentFormDialogData,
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
            this.alertService.error('Failed to Update Department', this.extractErrorMessage(err, 'Could not update department.'));
          },
        });
    });
  }

  onDeleteDepartment(dept: DepartmentDetail, event: Event): void {
    event.stopPropagation();

    if (dept.documentCount > 0) {
      this.alertService.warning(
        'Cannot Remove Department',
        `"${dept.name}" currently has ${dept.documentCount} active document(s).`
      );
      return;
    }

    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove Department',
        message: `Are you sure you want to remove "${dept.name}"?`,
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
            this.selectedCategoryId.set(null);
          }
          this.alertService.success('Department Removed', `"${dept.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Remove Department', this.extractErrorMessage(err, 'Could not remove department.'));
        },
      });
    });
  }

  // ─── Category CRUD ──────────────────────────────────────────────────────────

  onAddCategory(preselectedDepartmentId?: number | null): void {
    const depts = this.departments();
    if (depts.length === 0) {
      this.alertService.warning('No Department Found', 'Please add a Department first.');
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
        next: (res) => {
          this.saving.set(false);
          if (res?.categoryId) {
            this.selectedCategoryId.set(res.categoryId);
          }
          this.alertService.success('Category Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Create Category', this.extractErrorMessage(err, 'Could not create category.'));
        },
      });
    });
  }

  onEditCategory(category: CategoryDetail, event?: Event): void {
    event?.stopPropagation();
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
            this.alertService.success('Category Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error('Failed to Update Category', this.extractErrorMessage(err, 'Could not update category.'));
          },
        });
    });
  }

  onDeleteCategory(category: CategoryDetail, event?: Event): void {
    event?.stopPropagation();
    if (category.documentCount > 0) {
      this.alertService.warning('Cannot Remove Category', `"${category.name}" has ${category.documentCount} active document(s).`);
      return;
    }

    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove Category',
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
          if (this.selectedCategoryId() === category.id) {
            this.selectedCategoryId.set(null);
          }
          this.alertService.success('Category Removed', `"${category.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Remove Category', this.extractErrorMessage(err, 'Could not remove category.'));
        },
      });
    });
  }

  // ─── Sub-Category CRUD ──────────────────────────────────────────────────────

  onAddSubCategory(preselectedCategoryId?: number | null): void {
    const cats = this.filteredCategories().length > 0 ? this.filteredCategories() : this.categories();
    if (cats.length === 0) {
      this.alertService.warning('No Category Found', 'Please add a Category first before creating sub-categories.');
      return;
    }

    const dialogRef = this.dialog.open<SubCategoryFormResult>(SubCategoryFormDialogComponent, {
      data: {
        mode: 'create',
        categories: this.categories(),
        defaultCategoryId: preselectedCategoryId ?? this.selectedCategoryId() ?? cats[0].id,
      } as SubCategoryFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService.createSubCategory(result).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Sub-Category Created', `"${result.name}" has been added.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Create Sub-Category', this.extractErrorMessage(err, 'Could not create sub-category.'));
        },
      });
    });
  }

  onEditSubCategory(subCategory: SubCategoryDetail): void {
    const dialogRef = this.dialog.open<SubCategoryFormResult>(SubCategoryFormDialogComponent, {
      data: {
        mode: 'edit',
        subCategory,
        categories: this.categories(),
        defaultCategoryId: subCategory.categoryId,
      } as SubCategoryFormDialogData,
    });

    dialogRef.closed.subscribe((result) => {
      if (!result) return;
      this.saving.set(true);
      this.categoriesService
        .updateSubCategory(subCategory.id, {
          name: result.name,
          description: result.description,
          categoryId: result.categoryId,
          isActive: subCategory.isActive,
        })
        .subscribe({
          next: () => {
            this.saving.set(false);
            this.alertService.success('Sub-Category Updated', `"${result.name}" has been updated.`);
            this.loadData();
          },
          error: (err) => {
            this.saving.set(false);
            this.alertService.error('Failed to Update Sub-Category', this.extractErrorMessage(err, 'Could not update sub-category.'));
          },
        });
    });
  }

  onDeleteSubCategory(subCategory: SubCategoryDetail): void {
    if (subCategory.documentCount > 0) {
      this.alertService.warning('Cannot Remove Sub-Category', `"${subCategory.name}" has ${subCategory.documentCount} active document(s).`);
      return;
    }

    const dialogRef = this.dialog.open<boolean>(ConfirmDialogComponent, {
      data: {
        title: 'Remove Sub-Category',
        message: `Are you sure you want to remove "${subCategory.name}"?`,
        confirmText: 'Remove',
        cancelText: 'Cancel',
        confirmColor: 'danger',
      } as ConfirmDialogData,
    });

    dialogRef.closed.subscribe((confirmed) => {
      if (!confirmed) return;
      this.saving.set(true);
      this.categoriesService.deleteSubCategory(subCategory.id).subscribe({
        next: () => {
          this.saving.set(false);
          this.alertService.success('Sub-Category Removed', `"${subCategory.name}" has been removed.`);
          this.loadData();
        },
        error: (err) => {
          this.saving.set(false);
          this.alertService.error('Failed to Remove Sub-Category', this.extractErrorMessage(err, 'Could not remove sub-category.'));
        },
      });
    });
  }

  private loadData(): void {
    this.loading.set(true);

    forkJoin({
      departments: this.categoriesService.getDepartments(),
      categories: this.categoriesService.getCategories(),
      subCategories: this.categoriesService.getSubCategories().pipe(catchError(() => of([] as SubCategoryDetail[]))),
      zones: this.categoriesService.getZones().pipe(catchError(() => of([] as ZoneLookupOption[]))),
    }).subscribe({
      next: ({ departments, categories, subCategories, zones }) => {
        this.departments.set(departments ?? []);
        this.categories.set(categories ?? []);
        this.subCategories.set(subCategories ?? []);
        this.zones.set(zones ?? []);

        if (this.selectedDepartmentId() === null && (departments ?? []).length > 0) {
          this.selectedDepartmentId.set(departments[0].id);
        } else if (this.selectedDepartmentId() !== null && !(departments ?? []).some((d) => d.id === this.selectedDepartmentId())) {
          this.selectedDepartmentId.set((departments ?? [])[0]?.id ?? null);
        }

        const catId = this.selectedCategoryId();
        if (catId !== null && !(categories ?? []).some((c) => c.id === catId)) {
          this.selectedCategoryId.set(null);
        }

        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.alertService.error('Failed to Load', this.extractErrorMessage(err, 'Unable to load hierarchy.'));
      },
    });
  }

  private extractErrorMessage(err: any, fallback: string): string {
    if (!err) return fallback;
    if (typeof err === 'string') return err;
    return err.detail || err.message || err.title || fallback;
  }
}
