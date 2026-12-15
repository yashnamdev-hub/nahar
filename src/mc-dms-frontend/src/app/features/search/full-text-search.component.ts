import { Component, OnInit, OnDestroy, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subject, debounceTime, distinctUntilChanged, takeUntil } from 'rxjs';
import { Router } from '@angular/router';
import { Dialog } from '@angular/cdk/dialog';

import { StatusBadgeComponent, CategoryBadgeComponent } from '../../shared/components';
import { FileSizePipe } from '../../shared/pipes';
import { TrimOnBlurDirective } from '../../shared/directives';
import { SearchService, SearchResult, SearchResponse, SearchFilters, FilterOption } from './search.service';
import { DocumentViewerDialogComponent, DocumentViewerDialogData } from '../documents';

export type SortOption = 'relevance' | 'date' | 'title';

@Component({
  selector: 'app-full-text-search',
  standalone: true,
  imports: [CommonModule, FormsModule, StatusBadgeComponent, CategoryBadgeComponent, FileSizePipe, TrimOnBlurDirective],
  templateUrl: './full-text-search.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./full-text-search.component.scss'],
})
export class FullTextSearchComponent implements OnInit, OnDestroy {
  // Search state
  searchQuery = signal('');
  results = signal<SearchResult[]>([]);
  totalCount = signal(0);
  currentPage = signal(1);
  pageSize = signal(20);
  totalPages = signal(0);
  loading = signal(false);
  showFilters = signal(true);

  // Filter state
  selectedCategory = signal('');
  selectedStatus = signal('');
  selectedFileType = signal('');
  fromDate = signal('');
  toDate = signal('');
  selectedSort = signal<SortOption>('relevance');

  // Filter options
  categories = signal<FilterOption[]>([]);
  statusOptions: FilterOption[] = [
    { value: '', label: 'All Status' },
    { value: 'active', label: 'Active' },
    { value: 'pending_review', label: 'Pending Review' },
    { value: 'archived', label: 'Archived' },
  ];
  fileTypeOptions: FilterOption[] = [
    { value: '', label: 'All File Types' },
    { value: 'pdf', label: 'PDF' },
    { value: 'docx', label: 'DOCX' },
    { value: 'jpg', label: 'JPG' },
    { value: 'png', label: 'PNG' },
    { value: 'tiff', label: 'TIFF' },
  ];
  sortOptions: { value: SortOption; label: string }[] = [
    { value: 'relevance', label: 'Most Relevant' },
    { value: 'date', label: 'Newest First' },
    { value: 'title', label: 'Title A-Z' },
  ];

  // Computed
  hasResults = computed(() => this.results().length > 0);
  hasSearched = signal(false);

  // Debounce
  private searchSubject = new Subject<string>();
  private destroy$ = new Subject<void>();

  constructor(
    private readonly searchService: SearchService,
    private readonly router: Router,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadCategories();

    this.searchSubject
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntil(this.destroy$))
      .subscribe((query) => {
        this.searchQuery.set(query);
        this.currentPage.set(1);
        this.executeSearch();
      });
  }

  ngOnDestroy(): void {
    this.destroy$.next();
    this.destroy$.complete();
  }

  onSearchInput(event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.searchSubject.next(value);
  }

  onSearchSubmit(): void {
    this.currentPage.set(1);
    this.executeSearch();
  }

  toggleFilters(): void {
    this.showFilters.update((v) => !v);
  }

  onCategoryChange(value: string): void {
    this.selectedCategory.set(value);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onStatusChange(value: string): void {
    this.selectedStatus.set(value);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onFileTypeChange(value: string): void {
    this.selectedFileType.set(value);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onFromDateChange(value: string): void {
    this.fromDate.set(value);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onToDateChange(value: string): void {
    this.toDate.set(value);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onSortChange(value: string): void {
    this.selectedSort.set(value as SortOption);
    this.currentPage.set(1);
    this.executeSearch();
  }

  onPageChange(page: number): void {
    this.currentPage.set(page);
    this.executeSearch();
  }

  viewDocument(result: SearchResult): void {
    this.dialog.open<unknown, DocumentViewerDialogData>(DocumentViewerDialogComponent, {
      data: {
        documentId: result.id,
        documentTitle: result.title,
        filename: result.filename,
        fileExtension: result.fileExtension,
        categoryName: result.category,
        status: result.status,
      },
    });
  }

  getFileTypeIcon(extension: string): string {
    const ext = extension.toLowerCase().replace('.', '');
    switch (ext) {
      case 'pdf':
        return '📄';
      case 'docx':
      case 'doc':
        return '📝';
      case 'jpg':
      case 'jpeg':
      case 'png':
      case 'tiff':
      case 'tif':
        return '🖼️';
      default:
        return '📎';
    }
  }

  getFileTypeBadgeClass(extension: string): string {
    const ext = extension.toLowerCase().replace('.', '');
    switch (ext) {
      case 'pdf':
        return 'badge-pdf';
      case 'docx':
      case 'doc':
        return 'badge-doc';
      case 'jpg':
      case 'jpeg':
      case 'png':
      case 'tiff':
      case 'tif':
        return 'badge-image';
      default:
        return 'badge-other';
    }
  }

  clearFilters(): void {
    this.selectedCategory.set('');
    this.selectedStatus.set('');
    this.selectedFileType.set('');
    this.fromDate.set('');
    this.toDate.set('');
    this.currentPage.set(1);
    this.executeSearch();
  }

  private executeSearch(): void {
    const query = this.searchQuery();
    if (!query && !this.selectedCategory() && !this.selectedStatus() && !this.selectedFileType()) {
      return;
    }

    this.loading.set(true);
    this.hasSearched.set(true);

    const filters: SearchFilters = {
      q: query,
      categoryId: this.selectedCategory() || undefined,
      status: this.selectedStatus() || undefined,
      fileType: this.selectedFileType() || undefined,
      fromDate: this.fromDate() || undefined,
      toDate: this.toDate() || undefined,
      sortBy: this.selectedSort(),
      page: this.currentPage(),
      pageSize: this.pageSize(),
    };

    this.searchService.search(filters).subscribe({
      next: (response: SearchResponse) => {
        this.results.set(response.items);
        this.totalCount.set(response.totalCount);
        this.totalPages.set(response.totalPages);
        this.loading.set(false);
      },
      error: () => {
        this.results.set([]);
        this.totalCount.set(0);
        this.loading.set(false);
      },
    });
  }

  private loadCategories(): void {
    this.searchService.getCategories().subscribe({
      next: (options) => {
        this.categories.set([{ value: '', label: 'All Categories' }, ...options]);
      },
      error: () => {
        this.categories.set([{ value: '', label: 'All Categories' }]);
      },
    });
  }
}
