import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface SearchResult {
  id: string;
  title: string;
  filename: string;
  fileExtension: string;
  fileSizeBytes: number;
  category: string;
  categoryColor: string;
  status: string;
  contentSnippet: string;
  highlightedSnippet: string;
  tags: string[];
  uploadedBy: string;
  uploadedAt: string;
  ocrLanguage: string;
}

export interface SearchResponse {
  items: SearchResult[];
  totalCount: number;
  page: number;
  pageSize: number;
  totalPages: number;
}

export interface SearchFilters {
  q: string;
  categoryId?: string;
  status?: string;
  fileType?: string;
  fromDate?: string;
  toDate?: string;
  sortBy?: string;
  page?: number;
  pageSize?: number;
}

export interface SearchSuggestion {
  text: string;
}

export interface FilterOption {
  value: string;
  label: string;
  count?: number;
}

@Injectable({ providedIn: 'root' })
export class SearchService {
  constructor(private readonly api: ApiService) {}

  search(filters: SearchFilters): Observable<SearchResponse> {
    const params: Record<string, string | number | boolean> = {};

    if (filters.q) params['q'] = filters.q;
    if (filters.categoryId) params['categoryId'] = filters.categoryId;
    if (filters.status) params['status'] = filters.status;
    if (filters.fileType) params['fileType'] = filters.fileType;
    if (filters.fromDate) params['fromDate'] = filters.fromDate;
    if (filters.toDate) params['toDate'] = filters.toDate;
    if (filters.sortBy) params['sortBy'] = filters.sortBy;
    if (filters.page) params['page'] = filters.page;
    if (filters.pageSize) params['pageSize'] = filters.pageSize;

    return this.api.get<SearchResponse>('/api/v1/search', params);
  }

  getSuggestions(query: string, maxResults = 10): Observable<SearchSuggestion[]> {
    return this.api.get<SearchSuggestion[]>('/api/v1/search/suggestions', {
      q: query,
      maxResults,
    });
  }

  getCategories(): Observable<FilterOption[]> {
    return this.api.get<FilterOption[]>('/api/v1/admin/categories/options');
  }
}
