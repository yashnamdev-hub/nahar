import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface Ward {
  id: string;
  zoneId: string;
  zoneName: string;
  name: string;
  wardNumber: number;
  isActive: boolean;
  createdAt: string;
  updatedAt: string;
}

export interface CreateWardRequest {
  name: string;
  wardNumber: number;
  zoneId: string;
}

export interface UpdateWardRequest {
  name: string;
  wardNumber: number;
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
  private readonly segregationBasePath = '/api/v1/admin/documents/segregate-folders';

  constructor(private readonly api: ApiService) {}

  getWards(): Observable<Ward[]> {
    return this.api.get<Ward[]>(this.basePath);
  }

  createWard(request: CreateWardRequest): Observable<Ward> {
    return this.api.post<Ward>(this.basePath, request);
  }

  updateWard(id: string, request: UpdateWardRequest): Observable<Ward> {
    return this.api.put<Ward>(`${this.basePath}/${id}`, request);
  }

  deactivateWard(id: string): Observable<void> {
    return this.api.delete<void>(`${this.basePath}/${id}`);
  }

  activateWard(id: string): Observable<void> {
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
