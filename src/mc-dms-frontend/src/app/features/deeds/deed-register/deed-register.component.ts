import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Dialog } from '@angular/cdk/dialog';
import { SearchBarComponent, SearchEvent } from '../../../shared/components';
import { DateFormatPipe } from '../../../shared/pipes/date-format.pipe';
import { DeedsService, DeedRecord } from '../deeds.service';
import { NewDeedDialogComponent } from '../new-deed-dialog/new-deed-dialog.component';

@Component({
  selector: 'app-deed-register',
  standalone: true,
  imports: [CommonModule, SearchBarComponent, DateFormatPipe],
  templateUrl: './deed-register.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./deed-register.component.scss'],
})
export class DeedRegisterComponent implements OnInit {
  deeds = signal<DeedRecord[]>([]);
  loading = signal(true);

  totalRecords = signal(0);
  currentPage = signal(1);
  pageSize = signal(20);

  searchQuery = signal('');

  totalPages = computed(() => Math.ceil(this.totalRecords() / this.pageSize()) || 1);

  constructor(
    private readonly deedsService: DeedsService,
    private readonly dialog: Dialog
  ) {}

  ngOnInit(): void {
    this.loadDeeds();
  }

  onSearch(event: SearchEvent): void {
    this.searchQuery.set(event.query);
    this.currentPage.set(1);
    this.loadDeeds();
  }

  onPageChange(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.currentPage.set(page);
    this.loadDeeds();
  }

  onNewDeedRecord(): void {
    const dialogRef = this.dialog.open(NewDeedDialogComponent, {
      width: '560px',
      disableClose: true,
    });

    dialogRef.closed.subscribe((result) => {
      if (result) {
        this.loadDeeds();
      }
    });
  }

  formatParties(deed: DeedRecord): string {
    return `${deed.grantorName} → ${deed.granteeName}`;
  }

  formatBookPage(deed: DeedRecord): string {
    const book = deed.bookNumber || '—';
    const page = deed.pageNumber || '—';
    return `${book} / ${page}`;
  }

  onViewDeed(deed: DeedRecord): void {
    // Future: navigate to deed detail view
  }

  get visiblePages(): number[] {
    const pages: number[] = [];
    const maxVisible = 5;
    const total = this.totalPages();
    const current = this.currentPage();
    let start = Math.max(1, current - Math.floor(maxVisible / 2));
    const end = Math.min(total, start + maxVisible - 1);

    if (end - start < maxVisible - 1) {
      start = Math.max(1, end - maxVisible + 1);
    }

    for (let i = start; i <= end; i++) {
      pages.push(i);
    }
    return pages;
  }

  get startRecord(): number {
    return (this.currentPage() - 1) * this.pageSize() + 1;
  }

  get endRecord(): number {
    return Math.min(this.currentPage() * this.pageSize(), this.totalRecords());
  }

  private loadDeeds(): void {
    this.loading.set(true);
    this.deedsService
      .getDeeds({
        page: this.currentPage(),
        pageSize: this.pageSize(),
        search: this.searchQuery() || undefined,
      })
      .subscribe({
        next: (result) => {
          this.deeds.set(result.items);
          this.totalRecords.set(result.totalCount);
          this.loading.set(false);
        },
        error: () => {
          this.deeds.set([]);
          this.totalRecords.set(0);
          this.loading.set(false);
        },
      });
  }
}
