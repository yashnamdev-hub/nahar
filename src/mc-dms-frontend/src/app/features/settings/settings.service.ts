import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface ZoneDetail {
  id: number;
  name: string;
  code?: string | null;
  isActive: boolean;
  wardCount: number;
  documentCount: number;
  createdAt?: string | null;
  updatedAt?: string | null;
}

export interface CreateZoneRequest {
  name: string;
  code?: string | null;
}

export interface UpdateZoneRequest {
  name: string;
  code?: string | null;
  isActive?: boolean;
}

export interface Ward {
  id: number;
  zoneId: number;
  zoneName?: string | null;
  name: string;
  wardNumber: number;
  isActive: boolean;
  documentCount?: number;
  createdAt?: string | null;
  updatedAt?: string | null;
}

export interface CreateWardRequest {
  name: string;
  wardNumber: number;
  zoneId: number;
}

export interface UpdateWardRequest {
  name: string;
  wardNumber: number;
  zoneId?: number;
  isActive?: boolean;
}

export interface SegregationSampleMove {
  documentId: number;
  zoneName: string;
  blockName: string;
  uploadDate: string;
  oldStorageKey: string;
  newStorageKey: string;
}

export interface SegregationPreview {
  totalDocuments: number;
  alreadySegregatedCount: number;
  pendingSegregationCount: number;
  versionFilesPendingCount: number;
  sampleMoves: SegregationSampleMove[];
}

export interface SegregationIssue {
  documentId: number;
  oldStorageKey: string;
  targetStorageKey: string;
  reason: string;
}

export interface SegregationStatus {
  state: 'Idle' | 'Running' | 'Completed' | 'Failed';
  totalDocuments: number;
  processedCount: number;
  migratedCount: number;
  skippedCount: number;
  missingFilesCount: number;
  errorCount: number;
  versionFilesMigratedCount: number;
  percentComplete: number;
  startedAt?: string | null;
  completedAt?: string | null;
  triggeredByUserId?: number | null;
  message?: string | null;
  recentIssues: SegregationIssue[];
}

export interface StartSegregationResponse {
  started: boolean;
  jobId?: string | null;
  status: SegregationStatus;
}

@Injectable({ providedIn: 'root' })
export class SettingsService {
  private readonly basePath = '/api/v1/admin/wards';
  private readonly zonesPath = '/api/v1/admin/zones';
  private readonly segregationBasePath = '/api/v1/admin/documents/segregate-folders';

  constructor(private readonly api: ApiService) {}

  getZones(): Observable<ZoneDetail[]> {
    return this.api.get<ZoneDetail[]>(this.zonesPath);
  }

  createZone(request: CreateZoneRequest): Observable<{ zoneId: number }> {
    return this.api.post<{ zoneId: number }>(this.zonesPath, request);
  }

  updateZone(id: number | string, request: UpdateZoneRequest): Observable<void> {
    return this.api.put<void>(`${this.zonesPath}/${id}`, request);
  }

  deleteZone(id: number | string): Observable<void> {
    return this.api.delete<void>(`${this.zonesPath}/${id}`);
  }

  getWards(zoneId?: number | null, includeInactive = true): Observable<Ward[]> {
    const params: Record<string, string | number | boolean> = { includeInactive };
    if (zoneId) params['zoneId'] = zoneId;
    return this.api.get<Ward[]>(`${this.basePath}/list`, params);
  }

  createWard(request: CreateWardRequest): Observable<{ wardId: number }> {
    return this.api.post<{ wardId: number }>(this.basePath, request);
  }

  updateWard(id: number | string, request: UpdateWardRequest): Observable<void> {
    return this.api.put<void>(`${this.basePath}/${id}`, request);
  }

  deactivateWard(id: number | string): Observable<void> {
    return this.api.delete<void>(`${this.basePath}/${id}`);
  }

  activateWard(id: number | string): Observable<void> {
    return this.api.put<void>(`${this.basePath}/${id}/activate`, {});
  }

  getSegregationPreview(): Observable<SegregationPreview> {
    return this.api.get<SegregationPreview>(`${this.segregationBasePath}/preview`);
  }

  getSegregationStatus(): Observable<SegregationStatus> {
    return this.api.get<SegregationStatus>(`${this.segregationBasePath}/status`);
  }

  startFolderSegregation(): Observable<StartSegregationResponse> {
    return this.api.post<StartSegregationResponse>(this.segregationBasePath, {});
  }
}
