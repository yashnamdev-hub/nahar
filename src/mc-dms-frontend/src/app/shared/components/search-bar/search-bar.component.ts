import { Component, Input, Output, EventEmitter, OnInit, OnDestroy, ChangeDetectionStrategy } from '@angular/core';

import { FormsModule } from '@angular/forms';
import { Subject, debounceTime, distinctUntilChanged, Subscription } from 'rxjs';
import { TrimOnBlurDirective } from '../../directives';
import { VALIDATION_LIMITS } from '../../constants';

export interface FilterOption {
  label: string;
  value: string;
}

export interface FilterDropdown {
  key: string;
  label: string;
  options: FilterOption[];
  value?: string;
}

export interface SearchEvent {
  query: string;
  filters: Record<string, string>;
}

@Component({
  selector: 'app-search-bar',
  standalone: true,
  imports: [FormsModule, TrimOnBlurDirective],
  template: `
    <div class="search-bar">
      <div class="search-input-wrapper">
        <i class="fa-solid fa-search search-icon" aria-hidden="true"></i>
        <input
          type="text"
          class="search-input"
          [placeholder]="placeholder"
          [(ngModel)]="searchQuery"
          appTrimOnBlur
          [attr.maxlength]="maxLength"
          (ngModelChange)="onQueryChange($event)" />
        @if (searchQuery) {
          <button
            class="btn-clear"
            (click)="clearSearch()"
            title="Clear search">
            &times;
          </button>
        }
      </div>
    
      @if (filters.length > 0) {
        <div class="filter-dropdowns">
          @for (filter of filters; track filter.key) {
            <select
              class="filter-select"
              [(ngModel)]="filterValues[filter.key]"
              (ngModelChange)="onFilterChange()">
              <option value="">{{ filter.label }}</option>
              @for (opt of filter.options; track opt.value) {
                <option [value]="opt.value">
                  {{ opt.label }}
                </option>
              }
            </select>
          }
        </div>
      }
    </div>
    `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: [`
    @use '../../../../styles/variables' as vars;

    .search-bar {
      display: flex;
      align-items: center;
      gap: vars.$spacing-md;
      flex-wrap: wrap;
    }

    .search-input-wrapper {
      display: flex;
      align-items: center;
      flex: 1;
      min-width: 240px;
      background-color: vars.$bg-card;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      padding: 0 vars.$spacing-md;
      transition: border-color 0.15s ease;

      &:focus-within {
        border-color: vars.$accent-blue;
      }
    }

    .search-icon {
      font-size: 14px;
      color: vars.$text-muted;
      margin-right: vars.$spacing-sm;
      display: inline-flex;
      align-items: center;
    }

    .search-input {
      flex: 1;
      border: none;
      outline: none;
      padding: 10px 0;
      font-size: 14px;
      color: vars.$text-primary;
      background: transparent;

      &::placeholder {
        color: vars.$text-muted;
      }
    }

    .btn-clear {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 24px;
      height: 24px;
      border: none;
      border-radius: vars.$radius-full;
      background-color: vars.$bg-page;
      color: vars.$text-secondary;
      font-size: 16px;
      cursor: pointer;
      transition: background-color 0.15s ease;

      &:hover {
        background-color: vars.$border-default;
      }
    }

    .filter-dropdowns {
      display: flex;
      align-items: center;
      gap: vars.$spacing-sm;
      flex-wrap: wrap;
    }

    .filter-select {
      padding: 9px vars.$spacing-md;
      border: 1px solid vars.$border-default;
      border-radius: vars.$radius-md;
      font-size: 14px;
      color: vars.$text-primary;
      background-color: vars.$bg-card;
      cursor: pointer;
      min-width: 140px;
      outline: none;

      &:focus {
        border-color: vars.$accent-blue;
      }
    }
  `],
})
export class SearchBarComponent implements OnInit, OnDestroy {
  @Input() placeholder = 'Search by title, filename, or tags...';
  @Input() filters: FilterDropdown[] = [];
  @Input() debounceMs = 300;
  @Input() maxLength: number = VALIDATION_LIMITS.SEARCH.MAX;

  @Output() search = new EventEmitter<SearchEvent>();

  searchQuery = '';
  filterValues: Record<string, string> = {};

  private searchSubject = new Subject<string>();
  private subscription: Subscription | null = null;

  ngOnInit(): void {
    // Initialize filter values
    for (const filter of this.filters) {
      this.filterValues[filter.key] = filter.value || '';
    }

    this.subscription = this.searchSubject
      .pipe(debounceTime(this.debounceMs), distinctUntilChanged())
      .subscribe((query) => {
        this.emitSearch(query);
      });
  }

  ngOnDestroy(): void {
    this.subscription?.unsubscribe();
  }

  onQueryChange(query: string): void {
    this.searchSubject.next(query);
  }

  onFilterChange(): void {
    this.emitSearch(this.searchQuery);
  }

  clearSearch(): void {
    this.searchQuery = '';
    this.emitSearch('');
  }

  private emitSearch(query: string): void {
    this.search.emit({
      query,
      filters: { ...this.filterValues },
    });
  }
}
