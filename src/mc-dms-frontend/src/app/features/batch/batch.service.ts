import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface BatchProcessItem {
  filename: string;
  isSuccess: boolean;
  confidence: number;
  errorMessage: string | null;
}

export interface BatchProcessResponse {
  totalProcessed: number;
  successCount: number;
  failureCount: number;
  totalDurationMs: number;
  items: BatchProcessItem[];
}

@Injectable({ providedIn: 'root' })
export class BatchService {
  private readonly baseUrl = environment.apiUrl;

  constructor(private readonly http: HttpClient) {}

  processBatch(files: File[], language: string): Observable<BatchProcessResponse> {
    const formData = new FormData();
    files.forEach((file) => formData.append('files', file));
    formData.append('language', language);

    return this.http.post<BatchProcessResponse>(
      `${this.baseUrl}/api/v1/ai/batch-process`,
      formData
    );
  }
}
