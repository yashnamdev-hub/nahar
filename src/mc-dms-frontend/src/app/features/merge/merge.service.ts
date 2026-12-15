import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface MergeRequest {
  documentIds: string[];
  outputTitle?: string;
}

export interface MergeResponse {
  mergedDocumentId: string;
  storageKey: string;
  fileSizeBytes: number;
}

@Injectable({ providedIn: 'root' })
export class MergeService {
  constructor(private readonly api: ApiService) {}

  mergeDocuments(request: MergeRequest): Observable<MergeResponse> {
    return this.api.post<MergeResponse>('/api/v1/merge', request);
  }
}
