import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';

export interface DepartmentDetail {
  id: number;
  zoneId?: number | null;
  zoneName?: string | null;
  name: string;
  code?: string | null;
  isActive: boolean;
  categoryCount: number;
  documentCount: number;
  createdAt?: string | null;
  updatedAt?: string | null;
}

export interface CreateDepartmentRequest {
  name: string;
  code?: string | null;
  zoneId?: number | null;
}

export interface UpdateDepartmentRequest {
  name: string;
  code?: string | null;
  zoneId?: number | null;
  isActive?: boolean;
}

export interface ZoneLookupOption {
  id: number | string;
  name: string;
}

export interface CategoryDetail {
  id: number;
  name: string;
  namePa?: string;
  description?: string;
  colorCode: string;
  documentCount: number;
  departmentId?: number | null;
  departmentName?: string | null;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CreateCategoryRequest {
  name: string;
  description?: string;
  departmentId: number;
}

export interface UpdateCategoryRequest {
  name: string;
  description?: string;
  departmentId: number;
  isActive?: boolean;
}

@Injectable({ providedIn: 'root' })
export class CategoriesService {
  private readonly categoriesPath = '/api/v1/admin/categories';
  private readonly departmentsPath = '/api/v1/admin/departments';

  constructor(private readonly api: ApiService) {}

  getDepartments(): Observable<DepartmentDetail[]> {
    return this.api.get<DepartmentDetail[]>(this.departmentsPath);
  }

  createDepartment(request: CreateDepartmentRequest): Observable<{ departmentId: number }> {
    return this.api.post<{ departmentId: number }>(this.departmentsPath, request);
  }

  updateDepartment(id: number | string, request: UpdateDepartmentRequest): Observable<void> {
    return this.api.put<void>(`${this.departmentsPath}/${id}`, request);
  }

  deleteDepartment(id: number | string): Observable<void> {
    return this.api.delete<void>(`${this.departmentsPath}/${id}`);
  }

  getZones(): Observable<ZoneLookupOption[]> {
    return this.api.get<ZoneLookupOption[]>('/api/v1/master/getZones');
  }

  getCategories(departmentId?: number | null): Observable<CategoryDetail[]> {
    const params = departmentId ? { departmentId } : undefined;
    return this.api.get<CategoryDetail[]>(this.categoriesPath, params);
  }

  createCategory(request: CreateCategoryRequest): Observable<{ categoryId: number }> {
    return this.api.post<{ categoryId: number }>(this.categoriesPath, request);
  }

  updateCategory(id: number | string, request: UpdateCategoryRequest): Observable<void> {
    return this.api.put<void>(`${this.categoriesPath}/${id}`, request);
  }

  deleteCategory(id: number | string): Observable<void> {
    return this.api.delete<void>(`${this.categoriesPath}/${id}`);
  }
}
