import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export type DeliveryStatus = 'queued' | 'sent' | 'delivered' | 'failed';

export interface NotificationLog {
  id: string;
  userId: string;
  channel: string;
  templateName: string;
  messageContent: string;
  deliveryStatus: DeliveryStatus;
  retryCount: number;
  externalMessageId: string | null;
  createdAt: string;
  deliveredAt: string | null;
}

export interface NotificationHistoryResponse {
  items: NotificationLog[];
  totalCount: number;
  page: number;
  pageSize: number;
}

@Injectable({ providedIn: 'root' })
export class WhatsAppService {
  constructor(private readonly api: ApiService) {}

  getNotificationHistory(
    page: number,
    pageSize: number
  ): Observable<NotificationHistoryResponse> {
    return this.api.get<NotificationHistoryResponse>(
      '/api/v1/notifications/history',
      { page, pageSize }
    );
  }
}
