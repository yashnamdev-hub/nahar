import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';
import { PagedResult } from '../../core/models/api.model';
import { DocumentAuditRecord } from '../documents/documents.service';

export type ReportType =
  | 'admin-user-productivity'
  | 'dept-progress'
  | 'daily-intake-rejection'
  | 'user-activity'
  | 'category-usage'
  | 'department-stats'
  | 'document-audit'
  | 'physical-intake-scan'
  | 'scanned-by-report';

export interface ReportFilter {
  reportType: ReportType;
  fromDate: string;
  toDate: string;
  userId?: number | string;
  departmentId?: string;
  wardId?: string;
  categoryId?: string;
  roleId?: string;
  zoneId?: string;
  isActive?: boolean;
  searchText?: string;
}

export interface AdminUserProductivityItem {
  userId: number;
  username: string;
  fullName: string;
  phone?: string;
  whatsappNumber?: string;
  email?: string;
  roleId: number;
  roleName: string;
  departmentId?: number;
  departmentName?: string;
  zoneId?: number;
  zoneName?: string;
  isActive: boolean;
  isLocked: boolean;
  lastLoginAt?: string;
  uploadedFilesCount: number;
  totalScannedPages: number;
  pagesToday: number;
  approvedFilesCount: number;
  approvedPages: number;
  rejectedFilesCount: number;
  rejectedPages: number;
  pendingFilesCount: number;
  pendingPages: number;
  checkerReviewedFiles: number;
  checkerReviewedPages: number;
}

export interface DepartmentProgressItem {
  departmentId: number;
  departmentName: string;
  zoneName?: string;
  totalFiles: number;
  totalPages: number;
  approvedFiles: number;
  approvedPages: number;
  rejectedFiles: number;
  rejectedPages: number;
  pendingFiles: number;
  pendingPages: number;
  activeMakers: number;
  activeCheckers: number;
  completionRate: number;
}

export interface DailyIntakeVsRejectionItem {
  date: string;
  intakeFiles: number;
  intakePages: number;
  approvedFiles: number;
  approvedPages: number;
  rejectedFiles: number;
  rejectedPages: number;
  pendingFiles: number;
  pendingPages: number;
  rejectionRate: number;
}

export interface UserActivityReport {
  users: UserActivityItem[];
  totalLogins: number;
  totalActions: number;
}

export interface UserActivityItem {
  userId: string;
  fullName: string;
  department: string;
  loginCount: number;
  documentsAccessed: number;
  documentsUploaded: number;
  lastActive: string;
}

export interface CategoryUsageReport {
  categories: CategoryUsageItem[];
  totalDocuments: number;
}

export interface CategoryUsageItem {
  categoryId: string;
  categoryName: string;
  documentCount: number;
  viewCount: number;
  percentage: number;
}

export interface DepartmentStatsReport {
  departments: DepartmentStatsItem[];
  totalScanned: number;
  totalIndexed: number;
  totalUploaded: number;
}

export interface DepartmentStatsItem {
  departmentId: string;
  departmentName: string;
  zone: string;
  scannedCount: number;
  indexedCount: number;
  uploadedCount: number;
}

export interface ReportExportParams {
  reportType: ReportType;
  format: 'pdf' | 'excel';
  fromDate: string;
  toDate: string;
  departmentId?: string;
  wardId?: string;
  categoryId?: string;
}

export interface ScannedByPersonStat {
  scanBy: string;
  totalFilesScanned: number;
  totalPagesScanned?: number;
  activeScanDays: number;
  firstScanDate?: string | null;
  lastScanDate?: string | null;
}

export interface ScannedByDateStat {
  scanDate?: string | null;
  scanBy: string;
  filesScanned: number;
  pagesScanned?: number;
}

export interface ScannedByStatsReport {
  byScanner: ScannedByPersonStat[];
  byDateAndScanner: ScannedByDateStat[];
}

export interface ScannedFileItem {
  docIndexId: number;
  fileNumber: string;
  fileName: string;
  pageCount: number;
  scanBy?: string | null;
  scanDate?: string | null;
  zoneId?: number | null;
  zoneName?: string | null;
  wardId?: number | null;
  wardName?: string | null;
  departmentId?: number | null;
  departmentName?: string | null;
  year?: number | null;
  hasDocument?: boolean;
  docId?: number | null;
}

export interface ScannedFilesPagedResponse {
  items: ScannedFileItem[];
  totalCount: number;
  totalPages: number;
  page: number;
  pageSize: number;
}

@Injectable({ providedIn: 'root' })
export class ReportsService {
  private readonly basePath = '/api/v1/reports';

  constructor(private readonly api: ApiService) {}

  getAdminUserProductivityReport(filter: ReportFilter): Observable<AdminUserProductivityItem[]> {
    const params: Record<string, string | number | boolean> = {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
    };
    if (filter.userId) params['userId'] = filter.userId;
    if (filter.roleId) params['roleId'] = filter.roleId;
    if (filter.departmentId) params['departmentId'] = filter.departmentId;
    if (filter.zoneId) params['zoneId'] = filter.zoneId;
    if (filter.isActive !== undefined) params['isActive'] = filter.isActive;
    if (filter.searchText) params['searchText'] = filter.searchText;

    return this.api.get<AdminUserProductivityItem[]>(`${this.basePath}/admin/user-productivity`, params);
  }

  getDepartmentProgressReport(filter: ReportFilter): Observable<DepartmentProgressItem[]> {
    const params: Record<string, string | number | boolean> = {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
    };
    if (filter.zoneId) params['zoneId'] = filter.zoneId;

    return this.api.get<DepartmentProgressItem[]>(`${this.basePath}/department-progress`, params);
  }

  getDailyIntakeVsRejectionReport(filter: ReportFilter): Observable<DailyIntakeVsRejectionItem[]> {
    const params: Record<string, string | number | boolean> = {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
    };
    if (filter.departmentId) params['departmentId'] = filter.departmentId;
    if (filter.zoneId) params['zoneId'] = filter.zoneId;

    return this.api.get<DailyIntakeVsRejectionItem[]>(`${this.basePath}/daily-intake-rejection`, params);
  }

  getUserActivityReport(filter: ReportFilter): Observable<UserActivityReport> {
    return this.api.get<UserActivityReport>(`${this.basePath}/user-activity`, {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
      ...(filter.departmentId && { departmentId: filter.departmentId }),
    });
  }

  getCategoryUsageReport(filter: ReportFilter): Observable<CategoryUsageReport> {
    return this.api.get<CategoryUsageReport>(`${this.basePath}/category-usage`, {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
      ...(filter.categoryId && { categoryId: filter.categoryId }),
    });
  }

  getDepartmentStatsReport(filter: ReportFilter): Observable<DepartmentStatsReport> {
    return this.api.get<DepartmentStatsReport>(`${this.basePath}/department-stats`, {
      fromDate: filter.fromDate,
      toDate: filter.toDate,
      ...(filter.wardId && { wardId: filter.wardId }),
    });
  }

  exportReport(params: ReportExportParams): void {
    const queryParams = new URLSearchParams();
    
    // Map reportType identifier to C# ReportType enum names if needed
    let backendReportType = params.reportType as string;
    if (params.reportType === 'admin-user-productivity') backendReportType = 'AdminUserProductivity';
    else if (params.reportType === 'dept-progress') backendReportType = 'DepartmentProgress';
    else if (params.reportType === 'daily-intake-rejection') backendReportType = 'DailyIntakeVsRejection';
    else if (params.reportType === 'user-activity') backendReportType = 'UserActivity';
    else if (params.reportType === 'category-usage') backendReportType = 'CategoryUsage';
    else if (params.reportType === 'department-stats') backendReportType = 'DepartmentStats';

    queryParams.set('reportType', backendReportType);
    queryParams.set('format', params.format);
    queryParams.set('fromDate', params.fromDate);
    queryParams.set('toDate', params.toDate);
    if (params.departmentId) queryParams.set('departmentId', params.departmentId);
    if (params.wardId) queryParams.set('wardId', params.wardId);
    if (params.categoryId) queryParams.set('categoryId', params.categoryId);

    const url = `${this.basePath}/export?${queryParams.toString()}`;
    window.open(url, '_blank');
  }

  getDocumentAuditReport(filter: {
    fromDate?: string;
    toDate?: string;
    userId?: number | string;
    actionType?: string;
    zoneName?: string;
    departmentName?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  }): Observable<PagedResult<DocumentAuditRecord>> {
    return this.api.get<PagedResult<DocumentAuditRecord>>('/api/v1/reports/document-audit', filter as any);
  }

  exportDocumentAuditExcel(filter: {
    fromDate?: string;
    toDate?: string;
    userId?: number | string;
    actionType?: string;
    zoneName?: string;
    departmentName?: string;
    search?: string;
  }): Observable<Blob> {
    return this.api.getBlob('/api/v1/reports/document-audit/export', filter as any);
  }

  private buildScannedByParams(filter: {
    fromDate?: string;
    toDate?: string;
    search?: string;
    scanDate?: string;
    viewMode?: 'by-person' | 'by-date';
  }): Record<string, string> {
    const params: Record<string, string> = {};
    if (!filter.scanDate) {
      if (filter.fromDate) params['fromDate'] = filter.fromDate;
      if (filter.toDate) params['toDate'] = filter.toDate;
    } else {
      params['scanDate'] = filter.scanDate;
    }
    if (filter.search) params['search'] = filter.search;
    if (filter.viewMode) params['viewMode'] = filter.viewMode;
    return params;
  }

  getScannedByStatsReport(filter: {
    fromDate?: string;
    toDate?: string;
    search?: string;
    scanDate?: string;
  }): Observable<ScannedByStatsReport> {
    return this.api.get<ScannedByStatsReport>(
      `${this.basePath}/scanned-by-stats`,
      this.buildScannedByParams(filter)
    );
  }

  exportScannedByStatsExcel(filter: {
    fromDate?: string;
    toDate?: string;
    search?: string;
    scanDate?: string;
    viewMode?: 'by-person' | 'by-date';
  }): Observable<Blob> {
    return this.api.getBlob(
      `${this.basePath}/scanned-by-stats/export`,
      this.buildScannedByParams(filter)
    );
  }

  getScannedFilesList(filter: {
    scanBy?: string;
    scanDate?: string;
    fromDate?: string;
    toDate?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  }): Observable<ScannedFilesPagedResponse> {
    const params: Record<string, string | number | boolean> = {};
    if (filter.scanBy) params['scanBy'] = filter.scanBy;
    if (filter.scanDate) params['scanDate'] = filter.scanDate;
    if (filter.fromDate) params['fromDate'] = filter.fromDate;
    if (filter.toDate) params['toDate'] = filter.toDate;
    if (filter.search) params['search'] = filter.search;
    if (filter.page) params['page'] = filter.page;
    if (filter.pageSize) params['pageSize'] = filter.pageSize;

    return this.api.get<ScannedFilesPagedResponse>(
      `${this.basePath}/scanned-by-stats/files`,
      params
    );
  }

  exportScannedFilesExcel(filter: {
    scanBy?: string;
    scanDate?: string;
    fromDate?: string;
    toDate?: string;
    search?: string;
  }): Observable<Blob> {
    const params: Record<string, string | number | boolean> = {};
    if (filter.scanBy) params['scanBy'] = filter.scanBy;
    if (filter.scanDate) params['scanDate'] = filter.scanDate;
    if (filter.fromDate) params['fromDate'] = filter.fromDate;
    if (filter.toDate) params['toDate'] = filter.toDate;
    if (filter.search) params['search'] = filter.search;

    return this.api.getBlob(
      `${this.basePath}/scanned-by-stats/files/export`,
      params
    );
  }
}
