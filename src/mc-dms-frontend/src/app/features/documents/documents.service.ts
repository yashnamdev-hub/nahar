import { Injectable } from '@angular/core';

import { Observable } from 'rxjs';

import { ApiService } from '../../core/services/api.service';

import { PagedResult } from '../../core/models/api.model';



export interface DocumentSummary {

  id: string;

  title: string;

  filename: string;

  fileNumber?: string;

  digitizationStatus?: string;

  fileExtension: string;

  fileSizeBytes: number;

  categoryName: string;

  categoryColor: string;

  categoryId?: number;

  status: string;

  createdAt: string;

  uploaderName: string;

  uploadedBy?: number;

  totalPages?: number;

  processedPages?: number;

}



export interface TrashedDocument {

  id: string;

  title: string;

  filename: string;

  fileExtension: string;

  fileSizeBytes: number;

  categoryName: string;

  categoryColor: string;

  deletedAt: string;

  deletedByName: string;

}



export interface DocumentFilter {

  page: number;

  pageSize: number;

  categoryId?: string;

  status?: string;

  search?: string;

  uploadedBy?: number | string;

  fileType?: string;

  fromDate?: string;

  toDate?: string;

}



export interface Category {

  id: string;

  name: string;

  colorCode: string;

}



export interface ShareDocumentRequest {

  isRedacted: boolean;

  expirationDays: number;

  passcode?: string;

  maxViews?: number;

}



export interface BulkManifestItem {

  fileNumber: string;

  fileName?: string;

  docIndexId?: number;

  departmentId?: number;

  departmentName?: string;

  categoryId?: number;

  categoryName?: string;

  year?: number;

  isValidIndex: boolean;

  hasExistingDocument: boolean;

  existingDocId?: number;

  statusMessage?: string;
  isAlreadyUploaded?: boolean;
  previousStatus?: string;
}

export interface BulkManifestUploadStatusItem {
  fileNumber: string;
  fileName?: string;
  departmentName?: string;
  categoryName?: string;
  year?: number;
  status: string;
  errorDetails?: string | null;

}



export interface ShareLinkResponse {

  shareLinkId: string;

  accessToken: string;

  expiresAt: string;

}



@Injectable({ providedIn: 'root' })

export class DocumentsService {

  constructor(private readonly api: ApiService) {}



  getDocuments(filter: DocumentFilter): Observable<PagedResult<DocumentSummary>> {

    const params: Record<string, string | number | boolean> = {

      page: filter.page,

      pageSize: filter.pageSize,

    };

    if (filter.categoryId) params['categoryId'] = filter.categoryId;

    if (filter.status) params['status'] = filter.status;

    if (filter.search) params['search'] = filter.search;

    if (filter.uploadedBy !== undefined && filter.uploadedBy !== null) params['uploadedBy'] = filter.uploadedBy;

    if (filter.fileType) params['fileType'] = filter.fileType;

    if (filter.fromDate) params['fromDate'] = filter.fromDate;

    if (filter.toDate) params['toDate'] = filter.toDate;



    return this.api.get<PagedResult<DocumentSummary>>('/api/v1/documents', params);

  }



  getCategories(): Observable<Category[]> {

    return this.api.get<Category[]>('/api/v1/admin/categories');

  }



  getTrashedDocuments(page: number, pageSize: number): Observable<PagedResult<TrashedDocument>> {

    return this.api.get<PagedResult<TrashedDocument>>('/api/v1/documents/trash', { page, pageSize });

  }



  restoreDocument(id: string): Observable<void> {

    return this.api.post<void>(`/api/v1/documents/${id}/restore`);

  }



  permanentDeleteDocument(id: string, otpCode: string): Observable<void> {

    return this.api.delete<void>(`/api/v1/documents/${id}/permanent`, { otpCode });

  }



  shareDocument(documentId: string, request: ShareDocumentRequest): Observable<ShareLinkResponse> {

    return this.api.post<ShareLinkResponse>(`/api/v1/documents/${documentId}/share`, request);

  }



  getDocument(id: string): Observable<DocumentSummary> {

    return this.api.get<DocumentSummary>(`/api/v1/documents/${id}`);

  }



  getDocumentBlob(id: string, mode: 'view' | 'download' = 'view'): Observable<Blob> {

    return this.api.getBlob(`/api/v1/documents/${id}/${mode}`);

  }



  downloadDocument(id: string, filename: string): void {

    this.getDocumentBlob(id, 'download').subscribe({

      next: (blob) => {

        const url = window.URL.createObjectURL(blob);

        const a = document.createElement('a');

        a.href = url;

        a.download = filename || `document_${id}`;

        document.body.appendChild(a);

        a.click();

        document.body.removeChild(a);

        window.URL.revokeObjectURL(url);

      },

      error: (err) => console.error('Failed to download document:', err),

    });

  }



  exportDocumentsXml(params?: { categoryId?: number; status?: string; search?: string; fromDate?: string; toDate?: string }): Observable<Blob> {

    let query = '';

    const qParts: string[] = [];

    if (params?.categoryId) qParts.push(`categoryId=${params.categoryId}`);

    if (params?.status) qParts.push(`status=${encodeURIComponent(params.status)}`);

    if (params?.search) qParts.push(`search=${encodeURIComponent(params.search)}`);

    if (params?.fromDate) qParts.push(`fromDate=${encodeURIComponent(params.fromDate)}`);

    if (params?.toDate) qParts.push(`toDate=${encodeURIComponent(params.toDate)}`);

    if (qParts.length > 0) query = '?' + qParts.join('&');

    return this.api.getBlob(`/api/v1/documents/export/xml${query}`);

  }



  submitToQc(id: string | number, remarks?: string): Observable<{ message: string }> {

    return this.api.post<{ message: string }>(`/api/v1/documents/${id}/submit-qc`, { remarks });

  }



  getMetadataDefinition(docId: string | number, categoryId?: number | string): Observable<DocumentMetadataField[]> {

    const params: Record<string, string | number> = {};

    if (categoryId) params['categoryId'] = categoryId;

    return this.api.get<DocumentMetadataField[]>(`/api/v1/documents/${docId}/metadata-definition`, params);

  }



  saveDynamicMetadata(docId: string | number, values: DocumentMetadataValuePayload[]): Observable<{ message: string }> {

    return this.api.post<{ message: string }>(`/api/v1/documents/${docId}/metadata`, values);

  }



  updateMetadata(id: string | number, data: {

    title: string;

    titlePa?: string;

    description?: string;

    categoryId?: number | string;

    tags?: string;

  }): Observable<void> {

    return this.api.put<void>(`/api/v1/documents/${id}`, data);

  }



  getZones(): Observable<MasterLookupOption[]> {
    return this.api.get<MasterLookupOption[]>('/api/v1/master/getZones');
  }

  getDepartments(): Observable<MasterLookupOption[]> {
    return this.api.get<MasterLookupOption[]>('/api/v1/master/getDepartments');
  }

  getMasterCategories(departmentId?: number): Observable<MasterLookupOption[]> {
    const params: Record<string, string | number> = {};
    if (departmentId) params['id'] = departmentId;
    return this.api.get<MasterLookupOption[]>('/api/v1/master/Category', params);
  }

  getSubCategories(categoryId?: number): Observable<MasterLookupOption[]> {
    const params: Record<string, string | number> = {};
    if (categoryId) params['id'] = categoryId;
    return this.api.get<MasterLookupOption[]>('/api/v1/master/SubCategory', params);
  }

  getDocumentClassification(docId: string | number): Observable<{
    docId: number;
    subCategoryId?: number | null;
    subCategoryName?: string | null;
    sectorNo?: string | null;
    documentFileType?: string | null;
  }> {
    return this.api.get(`/api/v1/documents/${docId}/classification`);
  }

  saveDocumentClassification(
    docId: string | number,
    payload: {
      subCategoryId?: number | null;
      sectorNo?: string | null;
      documentFileType?: string | null;
    }
  ): Observable<{ message: string }> {
    return this.api.put(`/api/v1/documents/${docId}/classification`, payload);
  }



  getWards(zoneId?: number): Observable<MasterLookupOption[]> {

    const params: Record<string, string | number> = {};

    if (zoneId) params['id'] = zoneId;

    return this.api.get<MasterLookupOption[]>('/api/v1/master/getWards', params);

  }



  extractMetadataWithAi(

    docId: string | number,

    categoryId?: number | string,

    autoSave: boolean = false

  ): Observable<DocumentMetadataExtractionResponse> {

    const q: string[] = [];

    if (categoryId) q.push(`categoryId=${categoryId}`);

    if (autoSave) q.push(`autoSave=${autoSave}`);

    const queryStr = q.length > 0 ? `?${q.join('&')}` : '';

    return this.api.post<DocumentMetadataExtractionResponse>(

      `/api/v1/ai/extract-metadata/${docId}${queryStr}`,

      {}

    );

  }



  getDocumentAuditTrail(

    id: number | string,

    page: number = 1,

    pageSize: number = 50

  ): Observable<PagedResult<DocumentAuditRecord>> {

    return this.api.get<PagedResult<DocumentAuditRecord>>(

      `/api/v1/documents/${id}/audit-trail`,

      { page, pageSize }

    );

  }



  parseBulkManifest(file: File): Observable<BulkManifestItem[]> {

    const formData = new FormData();

    formData.append('file', file, file.name);

    return this.api.postFormData<BulkManifestItem[]>('/api/v1/documents/parse-bulk-manifest', formData);

  }



  validateManifestNumbers(fileNumbers: string[]): Observable<BulkManifestItem[]> {

    return this.api.post<BulkManifestItem[]>('/api/v1/documents/validate-manifest-numbers', { fileNumbers });

  }



  uploadSingleDocument(formData: FormData): Observable<{ id?: string; documentId?: number }> {

    return this.api.postFormData<{ id?: string; documentId?: number }>('/api/v1/documents', formData);
  }

  generateUploadStatusExcel(items: BulkManifestUploadStatusItem[]): Observable<Blob> {
    return this.api.postBlob('/api/v1/documents/generate-bulk-upload-status-excel', items);

  }

}



export interface DocumentAuditRecord {

  auditTrailId: number;

  documentId: number;

  documentNumber?: string;

  userId?: number;

  userName?: string;

  userRole?: string;

  zoneName?: string;

  departmentName?: string;

  actionType: string;

  actionDescription: string;

  oldValues?: string;

  newValues?: string;

  ipAddress: string;

  userAgent?: string;

  locationOrBranch?: string;

  accessChannel: string;

  createdAt: string;

}



export interface MasterLookupOption {
  id: number;
  name: string;
  zoneId?: number;
  departmentId?: number;
}



export interface DocumentMetadataField {

  metadataFieldId: number;

  fieldName: string;

  fieldLabel: string;

  dataType: string;

  placeholder?: string;

  validationRegex?: string;

  maxLength?: number;

  isRequired: boolean;

  displayOrder: number;

  currentValue?: string;

}



export interface DocumentMetadataValuePayload {

  fieldId: number;

  value: string | null;

}



export interface ExtractedMetadataFieldDto {

  fieldId: number;

  fieldName: string;

  fieldLabel: string;

  value: string | null;

  confidence: number;

}



export interface DocumentMetadataExtractionResponse {

  documentId: number;

  categoryId: number;

  categoryName: string | null;

  overallConfidence: number;

  summary: string | null;

  fields: ExtractedMetadataFieldDto[];

}



