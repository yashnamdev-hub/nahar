import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from './api.service';

export interface CreateDocumentIndexRequest {
  fileNumber: string;
  fileName?: string;
  departmentId: number;
  categoryId?: number;
  subCategoryId?: number;
  year?: number;
  zoneId?: number;
  wardId?: number;
  docReceivedDate?: string;
  docReturnDate?: string | null;
  scanBy?: string | null;
  scanDate?: string | null;
}

export interface DocumentIndexResult {
  docIndexId: number;
  fileNumber: string;
  message: string;
}

export interface DocumentIndexBulkImportRowError {
  rowNumber: number;
  fileNumber: string;
  errorMessage: string;
}

export interface DocumentIndexBulkImportResult {
  totalRows: number;
  successCount: number;
  failureCount: number;
  skippedCount?: number;
  updatedExcelBase64?: string;
  updatedExcelFileName?: string;
  errors: DocumentIndexBulkImportRowError[];
  importedRecords: DocumentIndexResult[];
}

export interface DocumentIndexRecord {
  docIndexId: number;
  fileNumber: string;
  fileName: string;
  year: number;
  docReceivedDate: string;
  docReturnDate: string | null;
  departmentId: number;
  departmentName: string | null;
  categoryId?: number | null;
  categoryName: string | null;
  subCategoryId?: number | null;
  subCategoryName?: string | null;
  zoneId?: number | null;
  zoneName?: string | null;
  wardId?: number | null;
  wardName?: string | null;
  scanBy?: string | null;
  scanDate?: string | null;
  isActive: boolean;
  createdBy: number;
  createdByName: string | null;
  createdDate: string;
  updatedDate: string;
  totalCount: number;
  hasDocument?: boolean;
}

export interface DocumentIndexKpis {
  totalIndexCount: number;
  todayIndexCount: number;
  returnedCount: number;
  pendingReturnCount: number;
  myTotalIndexCount?: number;
  myTodayIndexCount?: number;
  myReturnedCount?: number;
  myPendingReturnCount?: number;
}

export interface PagedDocumentIndexResponse {
  items: DocumentIndexRecord[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface DocumentIndexSuggestion {
  docIndexId: number;
  fileNumber: string;
  fileName: string;
  year: number;
  departmentId: number;
  departmentName: string | null;
  categoryId?: number | null;
  categoryName: string | null;
  docReceivedDate: string;
}

export interface ExistingDocumentDetails {
  id: number;
  docIndexId: number;
  fileNumber: string;
  title: string;
  filename: string;
  fileExtension: string;
  fileSizeBytes: number;
  mimeType: string;
  version: number;
  status: string;
  digitizationStatus: string;
  totalPages: number;
  uploadedAt: string;
  updatedAt: string;
  previewUrl: string;
}

export interface ExistingIndexDocumentResponse {
  hasDocument: boolean;
  document: ExistingDocumentDetails | null;
}

@Injectable({ providedIn: 'root' })
export class DocumentIndexService {
  private readonly endpoint = '/api/v1/document-index';

  constructor(private readonly api: ApiService) {}

  createIndex(request: CreateDocumentIndexRequest): Observable<DocumentIndexResult> {
    return this.api.post<DocumentIndexResult>(this.endpoint, request);
  }

  private buildFilterParams(params?: {
    page?: number;
    pageSize?: number;
    search?: string;
    departmentId?: number;
    categoryId?: number;
    year?: number;
    pendingUploadOnly?: boolean;
    fromDate?: string;
    toDate?: string;
    createdBy?: number;
    wardId?: number;
    simpleScannedByOnly?: boolean;
  }): Record<string, string | number | boolean> {
    const queryParams: Record<string, string | number | boolean> = {};
    if (params?.page) queryParams['page'] = params.page;
    if (params?.pageSize) queryParams['pageSize'] = params.pageSize;
    if (params?.search) queryParams['search'] = params.search;
    if (params?.departmentId) queryParams['departmentId'] = params.departmentId;
    if (params?.categoryId) queryParams['categoryId'] = params.categoryId;
    if (params?.year) queryParams['year'] = params.year;
    if (params?.pendingUploadOnly !== undefined && params?.pendingUploadOnly !== null) {
      queryParams['pendingUploadOnly'] = params.pendingUploadOnly;
    }
    if (params?.fromDate) queryParams['fromDate'] = params.fromDate;
    if (params?.toDate) queryParams['toDate'] = params.toDate;
    if (params?.createdBy) queryParams['createdBy'] = params.createdBy;
    if (params?.wardId) queryParams['wardId'] = params.wardId;
    if (params?.simpleScannedByOnly !== undefined && params?.simpleScannedByOnly !== null) {
      queryParams['simpleScannedByOnly'] = params.simpleScannedByOnly;
    }
    return queryParams;
  }

  getPaged(params?: {
    page?: number;
    pageSize?: number;
    search?: string;
    departmentId?: number;
    categoryId?: number;
    year?: number;
    pendingUploadOnly?: boolean;
    fromDate?: string;
    toDate?: string;
    createdBy?: number;
    wardId?: number;
  }): Observable<PagedDocumentIndexResponse> {
    return this.api.get<PagedDocumentIndexResponse>(this.endpoint, this.buildFilterParams(params));
  }

  exportExcel(params?: {
    search?: string;
    departmentId?: number;
    categoryId?: number;
    year?: number;
    pendingUploadOnly?: boolean;
    fromDate?: string;
    toDate?: string;
    createdBy?: number;
    wardId?: number;
    simpleScannedByOnly?: boolean;
  }): Observable<Blob> {
    return this.api.getBlob(`${this.endpoint}/export-excel`, this.buildFilterParams(params));
  }

  getKpis(): Observable<DocumentIndexKpis> {
    return this.api.get<DocumentIndexKpis>(`${this.endpoint}/kpis`);
  }

  updateReturnDate(docIndexId: number, returnDate: string): Observable<{ message: string }> {
    return this.api.patch<{ message: string }>(`${this.endpoint}/${docIndexId}/return-date`, {
      returnDate,
    });
  }

  getSuggestions(query?: string, top = 10): Observable<DocumentIndexSuggestion[]> {
    const params: Record<string, string | number> = { top };
    if (query) params['query'] = query;
    return this.api.get<DocumentIndexSuggestion[]>(`${this.endpoint}/suggestions`, params);
  }

  getDocumentByIndexId(docIndexId: number): Observable<ExistingIndexDocumentResponse> {
    return this.api.get<ExistingIndexDocumentResponse>(`/api/v1/documents/by-index/${docIndexId}`);
  }

  replaceDocumentByIndexId(docIndexId: number, formData: FormData): Observable<{ id?: string; documentId?: number }> {
    return this.api.postFormData<{ id?: string; documentId?: number }>(`/api/v1/documents/by-index/${docIndexId}/replace`, formData);
  }

  deleteIndex(docIndexId: number): Observable<{ message: string }> {
    return this.api.delete<{ message: string }>(`${this.endpoint}/${docIndexId}`);
  }

  downloadTemplate(): Observable<Blob> {
    return this.api.getBlob(`${this.endpoint}/template`);
  }

  bulkImport(file: File): Observable<DocumentIndexBulkImportResult> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.api.postFormData<DocumentIndexBulkImportResult>(`${this.endpoint}/bulk-import`, formData);
  }
}
