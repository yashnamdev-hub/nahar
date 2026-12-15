import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';

export interface CategoryDetail {
  id: string;
  name: string;
  namePa?: string;
  description?: string;
  colorCode: string;
  documentCount: number;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CreateCategoryRequest {
  name: string;
  description?: string;
}

export interface UpdateCategoryRequest {
  name: string;
  description?: string;
}

@Injectable({ providedIn: 'root' })
export class CategoriesService {
  private readonly basePath = '/api/v1/admin/categories';

  constructor(private readonly api: ApiService) {}

  getCategories(): Observable<CategoryDetail[]> {
    return this.api.get<CategoryDetail[]>(this.basePath);
  }

  createCategory(request: CreateCategoryRequest): Observable<CategoryDetail> {
    return this.api.post<CategoryDetail>(this.basePath, request);
  }

  updateCategory(id: string, request: UpdateCategoryRequest): Observable<CategoryDetail> {
    return this.api.put<CategoryDetail>(`${this.basePath}/${id}`, request);
  }

  deleteCategory(id: string): Observable<void> {
    return this.api.delete<void>(`${this.basePath}/${id}`);
  }
}
