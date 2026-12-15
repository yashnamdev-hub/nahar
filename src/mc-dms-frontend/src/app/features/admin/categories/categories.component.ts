import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';

import { Dialog } from '@angular/cdk/dialog';
import { AuthService } from '../../../core/services/auth.service';
import { ConfirmDialogComponent, ConfirmDialogData } from '../../../shared/components';
import { CategoriesService, CategoryDetail } from './categories.service';
import { CategoryFormDialogComponent, CategoryFormDialogData, CategoryFormResult } from './category-form-dialog.component';

@Component({
  selector: 'app-categories',
  standalone: true,
  imports: [],
  templateUrl: './categories.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./categories.component.scss'],
})
export class CategoriesComponent implements OnInit {
  categories = signal<CategoryDetail[]>([]);
  loading = signal(true);

  /** Zonal_Admin (level 4) and above can manage categories */
  canManage = computed(() => this.authService.hasMinimumLevel(4));

  constructor(
    private readonly categoriesService: CategoriesService,
    private readonly authService: AuthService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadCategories();
  }

  onAddCategory(): void {
    const dialogRef = this.dialog.open<CategoryFormResult | null, CategoryFormDialogData>(
      CategoryFormDialogComponent,
      {
        data: { mode: 'add' },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.categoriesService.createCategory(result).subscribe({
          next: () => this.loadCategories(),
          error: () => {
            // Error handling via ApiService
          },
        });
      }
    });
  }

  onEditCategory(category: CategoryDetail): void {
    const dialogRef = this.dialog.open<CategoryFormResult | null, CategoryFormDialogData>(
      CategoryFormDialogComponent,
      {
        data: {
          mode: 'edit',
          category: {
            id: category.id,
            name: category.name,
            description: category.description,
          },
        },
      }
    );

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.categoriesService.updateCategory(category.id, result).subscribe({
          next: () => this.loadCategories(),
          error: () => {
            // Error handling via ApiService
          },
        });
      }
    });
  }

  onDeleteCategory(category: CategoryDetail): void {
    const hasDocuments = category.documentCount > 0;

    const message = hasDocuments
      ? `This category has ${category.documentCount} associated document(s). Deleting it will require re-assigning those documents. Are you sure you want to proceed?`
      : `Are you sure you want to delete the category "${category.name}"?`;

    const dialogRef = this.dialog.open<boolean, ConfirmDialogData>(
      ConfirmDialogComponent,
      {
        data: {
          title: 'Delete Category',
          message,
          confirmText: 'Delete',
          cancelText: 'Cancel',
          confirmColor: 'danger',
        },
      }
    );

    dialogRef.closed.subscribe((confirmed) => {
      if (confirmed) {
        this.categoriesService.deleteCategory(category.id).subscribe({
          next: () => this.loadCategories(),
          error: () => {
            // Error handling via ApiService
          },
        });
      }
    });
  }

  private loadCategories(): void {
    this.loading.set(true);
    this.categoriesService.getCategories().subscribe({
      next: (categories) => {
        this.categories.set(categories);
        this.loading.set(false);
      },
      error: () => {
        this.categories.set([]);
        this.loading.set(false);
      },
    });
  }
}
