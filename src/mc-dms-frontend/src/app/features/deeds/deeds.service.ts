import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/api.model';

export interface DeedRecord {
  id: string;
  deedNumber: string;
  grantorName: string;
  granteeName: string;
  recordedDate: string;
  bookNumber: string | null;
  pageNumber: string | null;
  propertyDescription: string | null;
  zoneId: string | null;
  wardId: string | null;
  createdAt: string;
}

export interface DeedFilter {
  page: number;
  pageSize: number;
  search?: string;
}

export interface CreateDeedRequest {
  deedNumber: string;
  grantorName: string;
  granteeName: string;
  recordedDate: string;
  bookNumber?: string;
  pageNumber?: string;
  propertyDescription?: string;
  zoneId?: string;
  wardId?: string;
  documentIds?: string[];
}

export interface CreateDeedResponse {
  deedId: string;
}

@Injectable({ providedIn: 'root' })
export class DeedsService {
  constructor(private readonly api: ApiService) {}

  getDeeds(filter: DeedFilter): Observable<PagedResult<DeedRecord>> {
    const params: Record<string, string | number | boolean> = {
      page: filter.page,
      pageSize: filter.pageSize,
    };
    if (filter.search) params['search'] = filter.search;

    return this.api.get<PagedResult<DeedRecord>>('/api/v1/deed', params);
  }

  createDeed(request: CreateDeedRequest): Observable<CreateDeedResponse> {
    return this.api.post<CreateDeedResponse>('/api/v1/deed', request);
  }
}
