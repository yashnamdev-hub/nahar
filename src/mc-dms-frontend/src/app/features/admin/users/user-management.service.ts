import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';
import { PagedResult } from '../../../core/models/api.model';

export interface UserListItem {
  id: string;
  fullName: string;
  username: string;
  email: string;
  role: string;
  roleName: string;
  departmentName: string;
  zoneName: string;
  zoneId: string;
  isActive: boolean;
  lastLoginAt: string | null;
}

export interface CreateUserRequest {
  username: string;
  email: string;
  fullName: string;
  phone?: string;
  whatsappNumber?: string;
  password?: string;
  roleId: number | string;
  departmentId?: number | string;
  zoneId?: number | string;
}

export interface CreateUserResponse {
  success: boolean;
  userId: number;
  temporaryPasswordGenerated: boolean;
  whatsAppQueued: boolean;
  emailQueued: boolean;
}

export interface UserFilter {
  page: number;
  pageSize: number;
  search?: string;
  zoneId?: string;
  roleId?: string;
}

export interface ZoneOption {
  id: string;
  name: string;
}

export interface DepartmentOption {
  id: string;
  name: string;
  zoneId: string;
}

export interface RoleOption {
  id: string;
  name: string;
  level: number;
}

@Injectable({ providedIn: 'root' })
export class UserManagementService {
  constructor(private readonly api: ApiService) {}

  getUsers(filter: UserFilter): Observable<PagedResult<UserListItem>> {
    const params: Record<string, string | number | boolean> = {
      page: filter.page,
      pageSize: filter.pageSize,
    };
    if (filter.search) params['search'] = filter.search;
    if (filter.zoneId) params['zoneId'] = filter.zoneId;
    if (filter.roleId) params['roleId'] = filter.roleId;

    return this.api.get<PagedResult<UserListItem>>('/api/v1/admin/users', params);
  }

  createUser(request: CreateUserRequest): Observable<CreateUserResponse> {
    return this.api.post<CreateUserResponse>('/api/v1/admin/users', request);
  }

  deactivateUser(userId: string): Observable<void> {
    return this.api.delete<void>(`/api/v1/admin/users/${userId}`);
  }

  getZones(): Observable<ZoneOption[]> {
    return this.api.get<ZoneOption[]>('/api/v1/master/getZones');
  }

  getDepartments(): Observable<DepartmentOption[]> {
    return this.api.get<DepartmentOption[]>('/api/v1/master/getDepartments');
  }

  getRoles(): Observable<RoleOption[]> {
    return this.api.get<RoleOption[]>('/api/v1/master/getRoles');
  }
}
