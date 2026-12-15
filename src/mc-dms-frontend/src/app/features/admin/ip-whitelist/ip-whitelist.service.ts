import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../../core/services/api.service';

export interface IpWhitelistEntry {
  id: string;
  ipAddress: string;
  description: string;
  addedBy: string;
  addedByName: string;
  createdAt: string;
  isActive: boolean;
}

export interface AddIpRequest {
  ipAddress: string;
  description?: string;
}

@Injectable({ providedIn: 'root' })
export class IpWhitelistService {
  constructor(private readonly api: ApiService) {}

  getWhitelistedIps(): Observable<IpWhitelistEntry[]> {
    return this.api.get<IpWhitelistEntry[]>('/api/v1/admin/ip-whitelist');
  }

  addIp(request: AddIpRequest): Observable<IpWhitelistEntry> {
    return this.api.post<IpWhitelistEntry>('/api/v1/admin/ip-whitelist', request);
  }

  removeIp(id: string): Observable<void> {
    return this.api.delete<void>(`/api/v1/admin/ip-whitelist/${id}`);
  }
}
