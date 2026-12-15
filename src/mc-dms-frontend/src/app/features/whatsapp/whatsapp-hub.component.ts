import { Component, signal, computed, OnInit, ChangeDetectionStrategy } from '@angular/core';


import {
  WhatsAppService,
  NotificationLog,
  DeliveryStatus,
} from './whatsapp.service';

@Component({
  selector: 'app-whatsapp-hub',
  standalone: true,
  imports: [],
  templateUrl: './whatsapp-hub.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./whatsapp-hub.component.scss'],
})
export class WhatsAppHubComponent implements OnInit {
  // State
  notifications = signal<NotificationLog[]>([]);
  totalCount = signal(0);
  currentPage = signal(1);
  pageSize = signal(10);
  loading = signal(false);
  error = signal('');

  // Computed
  totalPages = computed(() => Math.ceil(this.totalCount() / this.pageSize()));
  hasNextPage = computed(() => this.currentPage() < this.totalPages());
  hasPrevPage = computed(() => this.currentPage() > 1);

  constructor(private readonly whatsAppService: WhatsAppService) {}

  ngOnInit(): void {
    this.loadNotifications();
  }

  loadNotifications(): void {
    this.loading.set(true);
    this.error.set('');

    this.whatsAppService
      .getNotificationHistory(this.currentPage(), this.pageSize())
      .subscribe({
        next: (response) => {
          this.notifications.set(
            response.items.filter((n) => n.channel === 'whatsapp')
          );
          this.totalCount.set(response.totalCount);
          this.loading.set(false);
        },
        error: (err) => {
          this.error.set(err.detail || 'Failed to load notification history');
          this.loading.set(false);
        },
      });
  }

  goToPage(page: number): void {
    if (page < 1 || page > this.totalPages()) return;
    this.currentPage.set(page);
    this.loadNotifications();
  }

  nextPage(): void {
    if (this.hasNextPage()) {
      this.goToPage(this.currentPage() + 1);
    }
  }

  prevPage(): void {
    if (this.hasPrevPage()) {
      this.goToPage(this.currentPage() - 1);
    }
  }

  getStatusClass(status: DeliveryStatus): string {
    switch (status) {
      case 'queued':
        return 'badge-queued';
      case 'sent':
        return 'badge-sent';
      case 'delivered':
        return 'badge-delivered';
      case 'failed':
        return 'badge-failed';
      default:
        return '';
    }
  }

  truncateContent(content: string, maxLength = 60): string {
    if (content.length <= maxLength) return content;
    return content.substring(0, maxLength) + '...';
  }

  formatDate(dateStr: string | null): string {
    if (!dateStr) return '—';
    const date = new Date(dateStr);
    return date.toLocaleDateString('en-IN', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });
  }
}
