import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/services/api.service';

export interface StatusWiseDocument {
  sStatus: string;
  TotalDocuments: number;
}

export interface FileTypeWiseCount {
  sFileType: string;
  TotalDocuments: number;
}

export interface FileTypeWiseSize {
  sFileType: string;
  TotalSize: number;
}

export interface MonthWiseUpload {
  Month: string;
  YearNo: number;
  MonthNo: number;
  TotalUploads: number;
}

export interface UploadsByStaff {
  sRoleName: string;
  TotalUploads: number;
}

export interface DashboardStats {
  totalDocuments: number;
  storageUsedBytes: number;
  activeDocuments: number;
  deedRegister: number;
  categories: number;
  presentToday: number;
  statusWiseDocuments: StatusWiseDocument[] | null;
  fileTypeWiseCount: FileTypeWiseCount[] | null;
  fileTypeWiseSize: FileTypeWiseSize[] | null;
  monthWiseUploads: MonthWiseUpload[] | null;
  uploadsByStaff: UploadsByStaff[] | null;
}

export interface DateRange {
  startDate: string; // 'yyyy-MM-dd'
  endDate: string;
}

export interface DocumentStatusBreakdown {
  active: number;
  pendingReview: number;
  archived: number;
  total: number;
}

export interface FileTypeBreakdown {
  image: number;
  pdf: number;
  text: number;
}

export interface SpaceByType {
  type: string;
  sizeKb: number;
}

export interface MonthlyUpload {
  month: string;
  count: number;
}

export interface StaffUpload {
  staffName: string;
  count: number;
}

export interface ActivityEvent {
  userName: string;
  action: string;
  timestamp: string;
}

export interface MakerCategoryDistribution {
  categoryName: string;
  documentCount: number;
}

export interface MakerMetrics {
  myTotalUploaded: number;
  uploadedByMeToday: number;
  myTotalPages?: number;
  myPagesToday?: number;
  totalUploadedAllMakers: number;
  totalPagesAllMakers?: number;
  pendingAtChecker: number;
  pendingPagesAtChecker?: number;
  approvedCount: number;
  approvedPages?: number;
  rejectedCount: number;
  rejectedPages?: number;
  categoryDistribution: MakerCategoryDistribution[];
}

@Injectable({ providedIn: 'root' })
export class DashboardService {
  constructor(private readonly api: ApiService) {}

  getStats(range?: DateRange): Observable<DashboardStats> {
    const params: Record<string, string> = {};
    if (range?.startDate) params['fromDate'] = range.startDate;
    if (range?.endDate) params['toDate'] = range.endDate;
    return this.api.get<DashboardStats>('/api/v1/dashboard/stats', params);
  }

  getMakerMetrics(fromDate?: string, toDate?: string): Observable<MakerMetrics> {
    const params: Record<string, string> = {};
    if (fromDate) params['fromDate'] = fromDate;
    if (toDate) params['toDate'] = toDate;
    return this.api.get<MakerMetrics>('/api/v1/documents/agency-maker/metrics', params);
  }

  getAgencyMetrics(fromDate?: string, toDate?: string): Observable<any> {
    const params: Record<string, string> = {};
    if (fromDate) params['fromDate'] = fromDate;
    if (toDate) params['toDate'] = toDate;
    return this.api.get<any>('/api/v1/documents/agency-checker/metrics', params);
  }
}