import { Component, OnInit, signal, computed, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { BaseChartDirective } from 'ng2-charts';
import { ChartConfiguration, ChartType } from 'chart.js';
import { AuthService } from '../../core/services/auth.service';
import { UserRole } from '../../core/models/user.model';
import { ExportService, ExportColumn, ExportKpi } from '../../core/services/export.service';
import { ApiService } from '../../core/services/api.service';
import { DocumentIndexService, DocumentIndexRecord } from '../../core/services/document-index.service';
import { DocumentsService, DocumentSummary, DocumentAuditRecord } from '../documents/documents.service';
import {
  ReportsService,
  ReportType,
  ReportFilter,
  AdminUserProductivityItem,
  DepartmentProgressItem,
  DailyIntakeVsRejectionItem,
  UserActivityReport,
  CategoryUsageReport,
  DepartmentStatsReport,
  ScannedByStatsReport,
  ScannedFileItem,
  ScannedFilesPagedResponse,
} from './reports.service';

export interface ReportTabItem {
  value: ReportType;
  label: string;
  icon: string;
  description: string;
  badge?: string;
  adminOnly?: boolean;
}

@Component({
  selector: 'app-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, BaseChartDirective],
  templateUrl: './reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./reports.component.scss'],
})
export class ReportsComponent implements OnInit {
  // State
  loading = signal(false);
  selectedReportType = signal<ReportType>('admin-user-productivity');
  fromDate = signal(this.getDefaultFromDate());
  toDate = signal(this.getDefaultToDate());
  activePreset = signal<'today' | '7days' | '30days' | 'thisMonth' | 'custom'>('30days');

  // Maker Created Documents List State (Pure list report without cards/graphs)
  readonly pageSizeOptions = [10, 20, 50, 100];
  makerDocuments = signal<DocumentSummary[]>([]);
  makerDocTotal = signal<number>(0);
  makerDocPage = signal<number>(1);
  makerDocPageSize = signal<number>(20);
  makerDocSearch = signal<string>('');
  makerDocStatus = signal<string>('all');

  totalMakerPages = computed(() => {
    const total = this.makerDocTotal();
    const size = this.makerDocPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  makerPaginationStart = computed(() => {
    if (this.makerDocTotal() === 0) return 0;
    return (this.makerDocPage() - 1) * this.makerDocPageSize() + 1;
  });

  makerPaginationEnd = computed(() => {
    return Math.min(this.makerDocPage() * this.makerDocPageSize(), this.makerDocTotal());
  });

  makerVisiblePages = computed(() => {
    const total = this.totalMakerPages();
    const current = this.makerDocPage();
    const pages: number[] = [];

    if (total <= 7) {
      for (let i = 1; i <= total; i++) pages.push(i);
    } else {
      let start = Math.max(1, current - 2);
      let end = Math.min(total, current + 2);

      if (current <= 3) {
        start = 1;
        end = 5;
      } else if (current >= total - 2) {
        start = total - 4;
        end = total;
      }

      for (let i = start; i <= end; i++) pages.push(i);
    }
    return pages;
  });

  makerTotalPagesSum = computed(() => {
    return this.makerDocuments().reduce((acc, d) => acc + (d.totalPages || d.processedPages || 1), 0);
  });

  // Filter signals for Admin User Productivity
  searchUserText = signal('');
  selectedRole = signal<string>('all');
  selectedDept = signal<string>('all');
  selectedActiveStatus = signal<string>('all');

  // Report datasets
  adminUserProductivityData = signal<AdminUserProductivityItem[] | null>(null);
  deptProgressData = signal<DepartmentProgressItem[] | null>(null);
  dailyIntakeVsRejectionData = signal<DailyIntakeVsRejectionItem[] | null>(null);
  userActivityData = signal<UserActivityReport | null>(null);
  categoryUsageData = signal<CategoryUsageReport | null>(null);
  departmentStatsData = signal<DepartmentStatsReport | null>(null);

  // Document Audit Trail State
  auditTrailData = signal<DocumentAuditRecord[]>([]);
  auditTotalCount = signal<number>(0);
  auditPage = signal<number>(1);
  auditPageSize = signal<number>(20);
  auditSearch = signal<string>('');
  auditActionType = signal<string>('all');

  totalAuditPages = computed(() => {
    const total = this.auditTotalCount();
    const size = this.auditPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  // Physical Intake & Scan Report State
  intakeScanRecords = signal<DocumentIndexRecord[]>([]);
  intakeScanTotal = signal<number>(0);
  intakeScanPage = signal<number>(1);
  intakeScanPageSize = signal<number>(20);
  intakeScanSearch = signal<string>('');
  intakeScanWardId = signal<string>('all');
  intakeScanDeptId = signal<string>('all');
  intakeBlockOptions = signal<{ id: number; name: string }[]>([]);
  intakeDeptOptions = signal<{ id: number; name: string }[]>([]);

  totalIntakeScanPages = computed(() => {
    const total = this.intakeScanTotal();
    const size = this.intakeScanPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  // Scanned By & Date Stats Report State
  scannedByStatsData = signal<ScannedByStatsReport | null>(null);
  scannedByViewMode = signal<'by-person' | 'by-date'>('by-person');
  scannedBySearch = signal<string>('');
  scannedByExactDate = signal<string>('');

  totalScannedFilesStat = computed(() =>
    (this.scannedByStatsData()?.byScanner || []).reduce((acc, s) => acc + (s.totalFilesScanned || 0), 0)
  );
  totalScannedPagesStat = computed(() =>
    (this.scannedByStatsData()?.byScanner || []).reduce(
      (acc, s) => acc + (s.totalPagesScanned ?? s.totalFilesScanned ?? 0),
      0
    )
  );
  totalScannerPersonsStat = computed(() => (this.scannedByStatsData()?.byScanner || []).length);
  distinctScanDatesStat = computed(() => {
    const set = new Set<string>();
    (this.scannedByStatsData()?.byDateAndScanner || []).forEach((d) => {
      if (d.scanDate) set.add(d.scanDate);
    });
    return set.size;
  });
  topScannerStat = computed(() => {
    const list = this.scannedByStatsData()?.byScanner || [];
    return list.length > 0 ? list[0] : null;
  });

  // Scanned Files Modal State (Drill-down to itemized files)
  scannedFilesModalOpen = signal<boolean>(false);
  scannedFilesModalTitle = signal<string>('Scanned Files');
  scannedFilesTargetScanBy = signal<string | null>(null);
  scannedFilesTargetDate = signal<string | null>(null);
  scannedFilesSearch = signal<string>('');
  scannedFilesPage = signal<number>(1);
  scannedFilesPageSize = signal<number>(20);
  scannedFilesLoading = signal<boolean>(false);
  scannedFilesData = signal<ScannedFilesPagedResponse | null>(null);

  totalScannedFilesModalPages = computed(() => {
    const total = this.scannedFilesData()?.totalCount || 0;
    const size = this.scannedFilesPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  scannedFilesStartRecord = computed(() => {
    const total = this.scannedFilesData()?.totalCount || 0;
    if (total === 0) return 0;
    return (this.scannedFilesPage() - 1) * this.scannedFilesPageSize() + 1;
  });

  scannedFilesEndRecord = computed(() => {
    const total = this.scannedFilesData()?.totalCount || 0;
    return Math.min(this.scannedFilesPage() * this.scannedFilesPageSize(), total);
  });

  // Scanned By Pagination
  scannedByPage = signal<number>(1);
  scannedByPageSize = signal<number>(25);

  scannedByCurrentListLength = computed(() => {
    if (this.scannedByViewMode() === 'by-person') {
      return (this.scannedByStatsData()?.byScanner || []).length;
    }
    return (this.scannedByStatsData()?.byDateAndScanner || []).length;
  });

  totalScannedByPages = computed(() => {
    const total = this.scannedByCurrentListLength();
    const size = this.scannedByPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  paginatedScannedByPerson = computed(() => {
    const list = this.scannedByStatsData()?.byScanner || [];
    const page = this.scannedByPage();
    const size = this.scannedByPageSize();
    const start = (page - 1) * size;
    return list.slice(start, start + size);
  });

  paginatedScannedByDate = computed(() => {
    const list = this.scannedByStatsData()?.byDateAndScanner || [];
    const page = this.scannedByPage();
    const size = this.scannedByPageSize();
    const start = (page - 1) * size;
    return list.slice(start, start + size);
  });

  scannedByStartRecord = computed(() => {
    const total = this.scannedByCurrentListLength();
    if (total === 0) return 0;
    return (this.scannedByPage() - 1) * this.scannedByPageSize() + 1;
  });

  scannedByEndRecord = computed(() => {
    const total = this.scannedByCurrentListLength();
    return Math.min(this.scannedByPage() * this.scannedByPageSize(), total);
  });

  goToScannedByPage(page: number): void {
    if (page < 1 || page > this.totalScannedByPages()) return;
    this.scannedByPage.set(page);
  }

  onScannedByPageSizeChange(size: number): void {
    this.scannedByPageSize.set(Number(size));
    this.scannedByPage.set(1);
  }

  setScannedByViewMode(mode: 'by-person' | 'by-date'): void {
    this.scannedByViewMode.set(mode);
    this.scannedByPage.set(1);
  }

  // Chart configurations
  barChartData = signal<ChartConfiguration<'bar'>['data'] | null>(null);
  pieChartData = signal<ChartConfiguration<'pie'>['data'] | null>(null);

  barChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: true, position: 'top' },
    },
    scales: {
      y: { beginAtZero: true },
    },
  };

  pieChartOptions: ChartConfiguration<'pie'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: true, position: 'right' },
    },
  };

  barChartType: ChartType = 'bar';
  pieChartType: ChartType = 'pie';

  /** Role-based scoping */
  currentUser = computed(() => this.authService.currentUser());
  isSuperAdmin = computed(() => {
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return this.authService.hasRole(UserRole.SuperAdmin) || roleStr === 'superadmin' || roleStr === 'admin' || roleId === 1;
  });
  isDepartmentHead = computed(() => this.authService.hasRole(UserRole.DepartmentHead));
  
  isSupervisor = computed(() => {
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return this.authService.hasRole(UserRole.Supervisor) || roleStr.includes('supervis') || roleId === 9;
  });

  isAdmin = computed(() => {
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return (
      this.isSuperAdmin() ||
      this.isSupervisor() ||
      this.authService.hasRole(UserRole.DepartmentAdmin) ||
      this.authService.hasRole(UserRole.AgencyAdmin) ||
      this.authService.hasRole(UserRole.Supervisor) ||
      roleStr.includes('admin') ||
      roleStr.includes('supervis') ||
      roleId === 1 || roleId === 2 || roleId === 3 || roleId === 6 || roleId === 9
    );
  });

  isMaker = computed(() => {
    if (this.isAdmin() || this.isSupervisor() || this.isSuperAdmin()) return false;
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return roleStr.includes('maker') || roleStr === 'operator' || roleStr === 'staff' || roleId === 7 || roleId === 4;
  });

  isAgencyChecker = computed(() => {
    if (this.isAdmin() || this.isSupervisor() || this.isSuperAdmin()) return false;
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return roleStr === 'agencychecker' || roleId === 8;
  });

  isDeptChecker = computed(() => {
    if (this.isAdmin() || this.isSupervisor() || this.isSuperAdmin()) return false;
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return roleStr === 'departmentchecker' || roleId === 5;
  });

  isDeptAdmin = computed(() => {
    const user = this.currentUser();
    if (!user) return false;
    const roleStr = String(user.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = user.roleId;
    return roleStr.includes('departmentadmin') || roleStr.includes('hod') || roleId === 2 || roleId === 3;
  });

  roleDisplayName = computed(() => {
    const user = this.currentUser();
    if (!user) return 'User';
    if (this.isSuperAdmin()) return 'System Super Administrator';
    if (this.isSupervisor()) return 'Agency Supervisor';
    if (this.isDeptAdmin()) return 'Department Administrator';
    if (this.isAdmin()) return 'Administrator';
    if (this.isMaker()) return 'Digitization Operator / Maker';
    if (this.isAgencyChecker()) return 'Agency Quality Checker';
    if (this.isDeptChecker()) return 'Department Quality Checker';
    return user.roleName || user.role || 'Staff';
  });

  todayFormatted = computed(() => {
    return new Date().toLocaleDateString('en-IN', {
      day: '2-digit',
      month: 'short',
      year: 'numeric',
      hour: '2-digit',
      minute: '2-digit',
    });
  });

  visibleReportTabs = computed<ReportTabItem[]>(() => {
    if (this.isAdmin() || this.isSupervisor() || this.isSuperAdmin()) {
      return [
        {
          value: 'admin-user-productivity',
          label: 'Admin User Productivity',
          icon: '👤',
          description: 'User details, mobile numbers, roles, and digitized page counts so far',
          badge: 'Admin',
        },
        {
          value: 'dept-progress',
          label: 'Department Progress',
          icon: '🏢',
          description: 'Department-wise digitized files, scanned pages, and completion rates',
        },
        {
          value: 'daily-intake-rejection',
          label: 'Daily Intake vs Rejection',
          icon: '📈',
          description: 'Daily upload volume, approval/rejection trends, and rejection rates',
        },
        {
          value: 'user-activity',
          label: 'User Activity Breakdown',
          icon: '📊',
          description: 'Department breakdown, role distribution, and active user metrics',
        },
        {
          value: 'category-usage',
          label: 'Category Usage',
          icon: '📑',
          description: 'Documents scanned per category, page distribution, and percentage share',
        },
        {
          value: 'department-stats',
          label: 'Department Overview',
          icon: '🏢',
          description: 'Scanned, indexed, and uploaded breakdown across all departments',
        },
        {
          value: 'document-audit',
          label: 'Document Audit Trail & Access Log',
          icon: '🛡️',
          description: 'Non-repudiable audit log: who accessed, edited, viewed, or deleted documents with IP and location details',
          badge: 'Compliance',
        },
        {
          value: 'physical-intake-scan',
          label: 'Physical Intake & Scan Report',
          icon: '🖨️',
          description: 'Physical file intake register with Block, Scan By, and Scan Date tracking',
        },
        {
          value: 'scanned-by-report',
          label: 'Scanned By Stats',
          icon: '🧾',
          description: 'Scanner person-wise file counts & date-wise scan breakdown',
        },
      ];
    }

    if (this.isMaker()) {
      return [
        {
          value: 'admin-user-productivity',
          label: 'My Created Documents List',
          icon: '📄',
          description: 'Itemized list of all documents uploaded & scanned by you with date filters',
        },
      ];
    }

    if (this.isAgencyChecker() || this.isDeptChecker()) {
      return [
        {
          value: 'admin-user-productivity',
          label: 'QA Verification & Quality Statement',
          icon: '📋',
          description: 'Official verified files, approval/rejection rates, and accuracy statement',
        },
        {
          value: 'daily-intake-rejection',
          label: 'Daily Intake & Rejection Trends',
          icon: '📈',
          description: 'Daily upload volume, approval/rejection trends, and rejection rates',
        },
      ];
    }

    if (this.isDeptAdmin()) {
      return [
        {
          value: 'dept-progress',
          label: 'Department Progress',
          icon: '🏢',
          description: 'Department-wise digitized files, scanned pages, and completion rates',
        },
        {
          value: 'admin-user-productivity',
          label: 'Department Staff Productivity',
          icon: '👥',
          description: 'Performance and page counts for staff in your department',
        },
        {
          value: 'daily-intake-rejection',
          label: 'Daily Intake vs Rejection',
          icon: '📈',
          description: 'Department daily upload volume, approval/rejection trends',
        },
        {
          value: 'department-stats',
          label: 'Department Overview',
          icon: '📊',
          description: 'Scanned, indexed, and uploaded breakdown for your department',
        },
        {
          value: 'physical-intake-scan',
          label: 'Physical Intake & Scan Report',
          icon: '🖨️',
          description: 'Physical file intake register with Block, Scan By, and Scan Date tracking',
        },
        {
          value: 'scanned-by-report',
          label: 'Scanned By Stats',
          icon: '🧾',
          description: 'Scanner person-wise file counts & date-wise scan breakdown',
        },
      ];
    }

    // Default Fallback
    return [
      {
        value: 'admin-user-productivity',
        label: 'Admin User Productivity',
        icon: '👤',
        description: 'User details, mobile numbers, roles, and digitized page counts so far',
        badge: 'Admin',
      },
      {
        value: 'dept-progress',
        label: 'Department Progress',
        icon: '🏢',
        description: 'Department-wise digitized files, scanned pages, and completion rates',
      },
      {
        value: 'daily-intake-rejection',
        label: 'Daily Intake vs Rejection',
        icon: '📈',
        description: 'Daily upload volume, approval/rejection trends, and rejection rates',
      },
      {
        value: 'physical-intake-scan',
        label: 'Physical Intake & Scan Report',
        icon: '🖨️',
        description: 'Physical file intake register with Block, Scan By, and Scan Date tracking',
      },
      {
        value: 'scanned-by-report',
        label: 'Scanned By Stats',
        icon: '🧾',
        description: 'Scanner person-wise file counts & date-wise scan breakdown',
      },
    ];
  });

  // Dynamic dropdown lists for filters
  availableRoles = computed(() => {
    const data = this.adminUserProductivityData() || [];
    const set = new Set<string>();
    data.forEach((d) => {
      if (d.roleName) set.add(d.roleName);
    });
    return Array.from(set).sort();
  });

  availableDepts = computed(() => {
    const data = this.adminUserProductivityData() || [];
    const set = new Set<string>();
    data.forEach((d) => {
      if (d.departmentName) set.add(d.departmentName);
    });
    return Array.from(set).sort();
  });

  // Filtered Admin User Productivity List
  filteredAdminUsers = computed(() => {
    let items = this.adminUserProductivityData() || [];

    // Strictly enforce personal scoping ONLY for pure Maker / Checker roles
    if (!this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin() && (this.isMaker() || this.isAgencyChecker() || this.isDeptChecker())) {
      const curUser = this.currentUser();
      if (curUser) {
        const uId = curUser.id || curUser.userId;
        items = items.filter(
          (u) =>
            (uId && String(u.userId) === String(uId)) ||
            (curUser.username && u.username?.toLowerCase() === curUser.username.toLowerCase())
        );
      }
    }

    const search = this.searchUserText().toLowerCase().trim();
    const role = this.selectedRole();
    const dept = this.selectedDept();
    const active = this.selectedActiveStatus();

    if (search) {
      items = items.filter(
        (u) =>
          u.fullName?.toLowerCase().includes(search) ||
          u.username?.toLowerCase().includes(search) ||
          u.phone?.toLowerCase().includes(search) ||
          u.whatsappNumber?.toLowerCase().includes(search) ||
          u.email?.toLowerCase().includes(search) ||
          u.roleName?.toLowerCase().includes(search) ||
          u.departmentName?.toLowerCase().includes(search) ||
          u.zoneName?.toLowerCase().includes(search)
      );
    }
    if (role !== 'all') {
      items = items.filter((u) => u.roleName?.toLowerCase() === role.toLowerCase());
    }
    if (dept !== 'all') {
      items = items.filter((u) => u.departmentName?.toLowerCase() === dept.toLowerCase());
    }
    if (active === 'active') {
      items = items.filter((u) => u.isActive);
    } else if (active === 'inactive') {
      items = items.filter((u) => !u.isActive);
    }
    return items;
  });

  // User Work & Page Audit Directory Pagination
  userAuditPage = signal<number>(1);
  userAuditPageSize = signal<number>(25);

  totalUserAuditPages = computed(() => {
    const total = this.filteredAdminUsers().length;
    const size = this.userAuditPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  paginatedAdminUsers = computed(() => {
    const items = this.filteredAdminUsers();
    const page = this.userAuditPage();
    const size = this.userAuditPageSize();
    const start = (page - 1) * size;
    return items.slice(start, start + size);
  });

  userAuditStartRecord = computed(() => {
    const total = this.filteredAdminUsers().length;
    if (total === 0) return 0;
    return (this.userAuditPage() - 1) * this.userAuditPageSize() + 1;
  });

  userAuditEndRecord = computed(() => {
    const total = this.filteredAdminUsers().length;
    return Math.min(this.userAuditPage() * this.userAuditPageSize(), total);
  });

  goToUserAuditPage(page: number): void {
    if (page < 1 || page > this.totalUserAuditPages()) return;
    this.userAuditPage.set(page);
  }

  onUserAuditPageSizeChange(size: number): void {
    this.userAuditPageSize.set(Number(size));
    this.userAuditPage.set(1);
  }

  // KPI Metrics Computed
  totalUsersCount = computed(() => (this.adminUserProductivityData() || []).length);
  totalActiveUsers = computed(() => (this.adminUserProductivityData() || []).filter((u) => u.isActive).length);
  totalScannedPagesAllUsers = computed(() =>
    (this.adminUserProductivityData() || []).reduce((acc, u) => acc + (u.totalScannedPages || 0), 0)
  );
  totalPagesTodayAllUsers = computed(() =>
    (this.adminUserProductivityData() || []).reduce((acc, u) => acc + (u.pagesToday || 0), 0)
  );
  totalApprovedPagesAllUsers = computed(() =>
    (this.adminUserProductivityData() || []).reduce((acc, u) => acc + (u.approvedPages || 0), 0)
  );
  totalRejectedPagesAllUsers = computed(() =>
    (this.adminUserProductivityData() || []).reduce((acc, u) => acc + (u.rejectedPages || 0), 0)
  );
  totalPendingPagesAllUsers = computed(() =>
    (this.adminUserProductivityData() || []).reduce((acc, u) => acc + (u.pendingPages || 0), 0)
  );

  // Department Progress KPIs
  totalDeptFiles = computed(() =>
    (this.deptProgressData() || []).reduce((acc, d) => acc + (d.totalFiles || 0), 0)
  );
  totalDeptPages = computed(() =>
    (this.deptProgressData() || []).reduce((acc, d) => acc + (d.totalPages || 0), 0)
  );
  totalDeptApprovedPages = computed(() =>
    (this.deptProgressData() || []).reduce((acc, d) => acc + (d.approvedPages || 0), 0)
  );
  totalDeptRejectedPages = computed(() =>
    (this.deptProgressData() || []).reduce((acc, d) => acc + (d.rejectedPages || 0), 0)
  );
  totalDeptPendingPages = computed(() =>
    (this.deptProgressData() || []).reduce((acc, d) => acc + (d.pendingPages || 0), 0)
  );
  overallCompletionRate = computed(() => {
    const total = this.totalDeptFiles();
    if (!total) return 0;
    const approved = (this.deptProgressData() || []).reduce((acc, d) => acc + (d.approvedFiles || 0), 0);
    return Math.round((approved / total) * 100);
  });

  // Daily Intake KPIs
  totalDailyIntakePages = computed(() =>
    (this.dailyIntakeVsRejectionData() || []).reduce((acc, d) => acc + (d.intakePages || 0), 0)
  );
  totalDailyApprovedPages = computed(() =>
    (this.dailyIntakeVsRejectionData() || []).reduce((acc, d) => acc + (d.approvedPages || 0), 0)
  );
  totalDailyRejectedPages = computed(() =>
    (this.dailyIntakeVsRejectionData() || []).reduce((acc, d) => acc + (d.rejectedPages || 0), 0)
  );
  avgRejectionRate = computed(() => {
    const data = this.dailyIntakeVsRejectionData() || [];
    if (!data.length) return 0;
    const totalIntake = data.reduce((acc, d) => acc + d.intakeFiles, 0);
    const totalRej = data.reduce((acc, d) => acc + d.rejectedFiles, 0);
    return totalIntake > 0 ? Number(((totalRej / totalIntake) * 100).toFixed(1)) : 0;
  });

  constructor(
    private readonly reportsService: ReportsService,
    private readonly authService: AuthService,
    private readonly exportService: ExportService,
    private readonly documentsService: DocumentsService,
    private readonly documentIndexService: DocumentIndexService,
    private readonly api: ApiService
  ) {}

  ngOnInit(): void {
    if (this.isMaker() || this.isAgencyChecker() || this.isDeptChecker()) {
      this.selectedReportType.set('admin-user-productivity');
    } else if (this.isDeptAdmin()) {
      this.selectedReportType.set('dept-progress');
    } else {
      this.selectedReportType.set('admin-user-productivity');
    }
    this.loadReport();
  }

  onReportTypeChange(type: ReportType): void {
    this.selectedReportType.set(type);
    if (type === 'physical-intake-scan' || type === 'scanned-by-report') {
      this.intakeScanPage.set(1);
    }
    this.loadReport();
  }

  onDateChange(): void {
    this.makerDocPage.set(1);
    this.intakeScanPage.set(1);
    this.loadReport();
  }

  onFromDateChange(val: string): void {
    this.fromDate.set(val);
    this.scannedByExactDate.set('');
    this.activePreset.set('custom');
    this.makerDocPage.set(1);
    this.intakeScanPage.set(1);
    this.loadReport();
  }

  onToDateChange(val: string): void {
    this.toDate.set(val);
    this.scannedByExactDate.set('');
    this.activePreset.set('custom');
    this.makerDocPage.set(1);
    this.intakeScanPage.set(1);
    this.loadReport();
  }

  setDatePreset(preset: 'today' | '7days' | '30days' | 'thisMonth'): void {
    this.activePreset.set(preset);
    this.scannedByExactDate.set('');
    const now = new Date();
    const to = this.formatDate(now);
    let from = to;

    if (preset === 'today') {
      from = to;
    } else if (preset === '7days') {
      const d = new Date();
      d.setDate(d.getDate() - 7);
      from = this.formatDate(d);
    } else if (preset === '30days') {
      const d = new Date();
      d.setDate(d.getDate() - 30);
      from = this.formatDate(d);
    } else if (preset === 'thisMonth') {
      const d = new Date(now.getFullYear(), now.getMonth(), 1);
      from = this.formatDate(d);
    }

    this.fromDate.set(from);
    this.toDate.set(to);
    this.makerDocPage.set(1);
    this.intakeScanPage.set(1);
    this.loadReport();
  }

  loadMakerDocuments(): void {
    this.loading.set(true);
    const curUser = this.currentUser();
    const uId = curUser?.id || curUser?.userId;
    this.documentsService
      .getDocuments({
        page: this.makerDocPage(),
        pageSize: this.makerDocPageSize(),
        fromDate: this.fromDate(),
        toDate: this.toDate(),
        search: this.makerDocSearch().trim() || undefined,
        status: this.makerDocStatus() !== 'all' ? this.makerDocStatus() : undefined,
        uploadedBy: uId,
      })
      .subscribe({
        next: (res) => {
          this.makerDocuments.set(res.items || []);
          this.makerDocTotal.set(res.totalCount || 0);
          this.loading.set(false);
        },
        error: () => this.loading.set(false),
      });
  }

  goToMakerPage(newPage: number): void {
    if (newPage < 1 || newPage > this.totalMakerPages()) return;
    this.makerDocPage.set(newPage);
    this.loadMakerDocuments();
  }

  onMakerPageChange(newPage: number): void {
    this.goToMakerPage(newPage);
  }

  onMakerPageSizeChange(newSize: number | Event): void {
    const size = typeof newSize === 'number' ? newSize : Number((newSize.target as HTMLSelectElement).value);
    if (!isNaN(size) && size > 0) {
      this.makerDocPageSize.set(size);
      this.makerDocPage.set(1);
      this.loadMakerDocuments();
    }
  }

  onMakerSearch(): void {
    this.makerDocPage.set(1);
    this.loadMakerDocuments();
  }

  onMakerStatusChange(status: string): void {
    this.makerDocStatus.set(status);
    this.makerDocPage.set(1);
    this.loadMakerDocuments();
  }

  downloadDoc(doc: DocumentSummary): void {
    this.documentsService.downloadDocument(doc.id, doc.filename || doc.title || `Document_${doc.id}.pdf`);
  }

  mathMin(a: number, b: number): number {
    return Math.min(a, b);
  }

  onExportPdf(): void {
    if (this.isMaker() && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      this.exportMakerDocumentsPdf();
      return;
    }
    const type = this.selectedReportType();
    switch (type) {
      case 'admin-user-productivity':
        this.exportAdminUserProductivityPdf();
        break;
      case 'dept-progress':
        this.exportDeptProgressPdf();
        break;
      case 'daily-intake-rejection':
        this.exportDailyIntakePdf();
        break;
      case 'user-activity':
        this.exportUserActivityPdf();
        break;
      case 'category-usage':
        this.exportCategoryUsagePdf();
        break;
      case 'department-stats':
        this.exportDepartmentStatsPdf();
        break;
      case 'document-audit':
        this.exportDocumentAuditExcel();
        break;
      case 'physical-intake-scan':
        this.exportPhysicalIntakeScanPdf();
        break;
      case 'scanned-by-report':
        this.exportScannedByStatsPdf();
        break;
    }
  }

  onExportExcel(): void {
    if (this.isMaker() && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      this.exportMakerDocumentsExcel();
      return;
    }
    const type = this.selectedReportType();
    switch (type) {
      case 'admin-user-productivity':
        this.exportAdminUserProductivityExcel();
        break;
      case 'dept-progress':
        this.exportDeptProgressExcel();
        break;
      case 'daily-intake-rejection':
        this.exportDailyIntakeExcel();
        break;
      case 'user-activity':
        this.exportUserActivityExcel();
        break;
      case 'category-usage':
        this.exportCategoryUsageExcel();
        break;
      case 'department-stats':
        this.exportDepartmentStatsExcel();
        break;
      case 'document-audit':
        this.exportDocumentAuditExcel();
        break;
      case 'physical-intake-scan':
        this.exportPhysicalIntakeScanExcel();
        break;
      case 'scanned-by-report':
        this.exportScannedByStatsExcel();
        break;
    }
  }

  onExportXml(): void {
    const type = this.selectedReportType();
    if (this.isMaker() && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      const rawData = this.makerDocuments();
      if (!rawData || rawData.length === 0) {
        alert('No documents available to export for the selected date range.');
        return;
      }
      this.exportService.exportToXml(rawData, 'Maker_Created_Documents_MDDS', 'DocumentRegisterExport', 'Document');
      return;
    }

    switch (type) {
      case 'category-usage': {
        const data = this.categoryUsageData();
        if (!data || !data.categories || data.categories.length === 0) {
          alert('No category usage data to export.');
          return;
        }
        this.exportService.exportToXml(data.categories, 'Category_Usage_MDDS', 'CategoryUsageExport', 'Category');
        break;
      }
      case 'dept-progress': {
        const rawData = this.deptProgressData();
        if (!rawData || rawData.length === 0) {
          alert('No department progress data to export.');
          return;
        }
        this.exportService.exportToXml(rawData, 'Department_Progress_MDDS', 'DepartmentProgressExport', 'Department');
        break;
      }
      case 'daily-intake-rejection': {
        const rawData = this.dailyIntakeVsRejectionData();
        if (!rawData || rawData.length === 0) {
          alert('No daily intake data to export.');
          return;
        }
        this.exportService.exportToXml(rawData, 'Daily_Intake_Rejection_MDDS', 'DailyIntakeExport', 'DailyRecord');
        break;
      }
      case 'user-activity': {
        const data = this.userActivityData();
        if (!data || !data.users || data.users.length === 0) {
          alert('No user activity data to export.');
          return;
        }
        this.exportService.exportToXml(data.users, 'User_Activity_MDDS', 'UserActivityExport', 'UserActivity');
        break;
      }
      case 'department-stats': {
        const data = this.departmentStatsData();
        if (!data || !data.departments || data.departments.length === 0) {
          alert('No department stats data to export.');
          return;
        }
        this.exportService.exportToXml(data.departments, 'Department_Statistics_MDDS', 'DepartmentStatsExport', 'Department');
        break;
      }
      case 'admin-user-productivity': {
        const rawData = this.filteredAdminUsers();
        if (!rawData || rawData.length === 0) {
          alert('No user productivity data available to export.');
          return;
        }
        this.exportService.exportToXml(rawData, 'User_Productivity_MDDS', 'UserProductivityExport', 'User');
        break;
      }
      case 'physical-intake-scan': {
        const rawData = this.intakeScanRecords();
        if (!rawData || rawData.length === 0) {
          alert('No physical intake records available to export.');
          return;
        }
        this.exportService.exportToXml(rawData, 'Physical_Intake_Scan_MDDS', 'PhysicalIntakeScanExport', 'IntakeRecord');
        break;
      }
      case 'scanned-by-report': {
        const stats = this.scannedByStatsData();
        if (!stats || (stats.byScanner.length === 0 && stats.byDateAndScanner.length === 0)) {
          alert('No scanner statistics available to export.');
          return;
        }
        if (this.scannedByViewMode() === 'by-date') {
          const rows = stats.byDateAndScanner.map((d, idx) => ({
            sNo: idx + 1,
            scanDate: this.exportService.formatDateDdMmYyyy(d.scanDate),
            scanBy: d.scanBy,
            filesScanned: d.filesScanned,
          }));
          this.exportService.exportToXml(rows, 'Scanned_By_Date_Stats_MDDS', 'ScannedByDateStatsExport', 'DateScanStat');
        } else {
          const rows = stats.byScanner.map((s, idx) => ({
            sNo: idx + 1,
            scanBy: s.scanBy,
            totalFilesScanned: s.totalFilesScanned,
            activeScanDays: s.activeScanDays,
            firstScanDate: this.exportService.formatDateDdMmYyyy(s.firstScanDate),
            lastScanDate: this.exportService.formatDateDdMmYyyy(s.lastScanDate),
          }));
          this.exportService.exportToXml(rows, 'Scanned_By_Person_Stats_MDDS', 'ScannedByPersonStatsExport', 'ScannerStat');
        }
        break;
      }
      default: {
        alert('XML export completed for current view.');
        break;
      }
    }
  }

  // --- Export Implementations ---

  exportMakerDocumentsExcel(): void {
    const rawData = this.makerDocuments();
    if (!rawData || rawData.length === 0) {
      alert('No documents available to export for the selected date range.');
      return;
    }

    const exportRows = rawData.map((d, index) => ({
      index: index + 1,
      docId: d.id,
      title: d.title || '-',
      fileNumber: d.fileNumber || '-',
      category: d.categoryName || '-',
      pages: d.totalPages || d.processedPages || 1,
      status: d.digitizationStatus || d.status || 'Active',
      createdAt: this.exportService.formatDateDdMmYyyy(d.createdAt),
      fileSizeKb: d.fileSizeBytes ? Math.round(d.fileSizeBytes / 1024) + ' KB' : '-',
    }));

    const columns: ExportColumn[] = [
      { key: 'index', label: 'Sr. No.' },
      { key: 'docId', label: 'Document ID' },
      { key: 'title', label: 'Document Title' },
      { key: 'fileNumber', label: 'File / Deed Number' },
      { key: 'category', label: 'Category' },
      { key: 'pages', label: 'Total Pages' },
      { key: 'status', label: 'Status' },
      { key: 'createdAt', label: 'Created / Upload Date' },
      { key: 'fileSizeKb', label: 'File Size' },
    ];

    this.exportService.exportToExcel(exportRows, 'Maker_Created_Documents_Report', columns);
  }

  exportMakerDocumentsPdf(): void {
    const rawData = this.makerDocuments();
    if (!rawData || rawData.length === 0) {
      alert('No documents available to export for the selected date range.');
      return;
    }

    const curUser = this.currentUser();
    const exportRows = rawData.map((d, index) => ({
      index: index + 1,
      doc: `${d.title || 'Untitled'}${d.fileNumber ? ' (' + d.fileNumber + ')' : ''}`,
      category: d.categoryName || '-',
      pages: (d.totalPages || d.processedPages || 1).toString(),
      status: d.digitizationStatus || d.status || 'Active',
      uploadedAt: this.exportService.formatDateDdMmYyyy(d.createdAt),
    }));

    const columns: ExportColumn[] = [
      { key: 'index', label: '#' },
      { key: 'doc', label: 'Document & File No.' },
      { key: 'category', label: 'Category' },
      { key: 'pages', label: 'Pages' },
      { key: 'status', label: 'Status' },
      { key: 'uploadedAt', label: 'Upload Date' },
    ];

    const kpis: ExportKpi[] = [
      { label: 'Total Documents', value: this.makerDocTotal() },
      { label: 'Total Scanned Pages (In Page)', value: this.makerTotalPagesSum() },
      { label: 'Operator', value: curUser?.fullName || curUser?.username || 'Maker' },
    ];

    this.exportService.exportToPdf(
      'Maker Created Documents Report',
      `Operator: ${curUser?.fullName || curUser?.username} | Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns,
      kpis
    );
  }

  exportAdminUserProductivityExcel(): void {
    const rawData = this.filteredAdminUsers();
    if (!rawData || rawData.length === 0) {
      alert('No user productivity data available to export.');
      return;
    }

    const exportRows = rawData.map((u) => ({
      userId: u.userId,
      fullName: u.fullName || 'Unnamed',
      username: u.username,
      roleName: u.roleName,
      departmentName: u.departmentName || 'All Departments',
      zoneName: u.zoneName || 'City Wide',
      phone: u.phone || '-',
      whatsappNumber: u.whatsappNumber || '-',
      email: u.email || '-',
      status: u.isActive ? 'Active' : 'Inactive',
      lastLogin: u.lastLoginAt ? this.exportService.formatDateDdMmYyyy(u.lastLoginAt) : 'Never logged in',
      uploadedFilesCount: u.uploadedFilesCount || 0,
      totalScannedPages: u.totalScannedPages || 0,
      pagesToday: u.pagesToday || 0,
      approvedFilesCount: u.approvedFilesCount || 0,
      approvedPages: u.approvedPages || 0,
      pendingFilesCount: u.pendingFilesCount || 0,
      pendingPages: u.pendingPages || 0,
      rejectedFilesCount: u.rejectedFilesCount || 0,
      rejectedPages: u.rejectedPages || 0,
      checkerReviewedFiles: u.checkerReviewedFiles || 0,
      checkerReviewedPages: u.checkerReviewedPages || 0,
    }));

    const columns: ExportColumn[] = [
      { key: 'userId', label: 'User ID' },
      { key: 'fullName', label: 'Full Name' },
      { key: 'username', label: 'Username' },
      { key: 'roleName', label: 'Role' },
      { key: 'departmentName', label: 'Department' },
      { key: 'zoneName', label: 'Zone' },
      { key: 'phone', label: 'Mobile Number' },
      { key: 'whatsappNumber', label: 'WhatsApp Number' },
      { key: 'email', label: 'Email Address' },
      { key: 'status', label: 'Status' },
      { key: 'lastLogin', label: 'Last Login' },
      { key: 'uploadedFilesCount', label: 'Files Uploaded' },
      { key: 'totalScannedPages', label: 'Total Pages Scanned' },
      { key: 'pagesToday', label: 'Pages Done Today' },
      { key: 'approvedFilesCount', label: 'Approved Files' },
      { key: 'approvedPages', label: 'Approved Pages' },
      { key: 'pendingFilesCount', label: 'Pending Files' },
      { key: 'pendingPages', label: 'Pending Pages' },
      { key: 'rejectedFilesCount', label: 'Rejected Files' },
      { key: 'rejectedPages', label: 'Rejected Pages' },
      { key: 'checkerReviewedFiles', label: 'Checker Reviewed Files' },
      { key: 'checkerReviewedPages', label: 'Checker Reviewed Pages' },
    ];

    const fileName = this.isMaker()
      ? 'Maker_Digitization_Billing_Statement'
      : this.isAgencyChecker() || this.isDeptChecker()
      ? 'Checker_QA_Verification_Statement'
      : 'User_Work_and_Page_Audit_Directory';

    this.exportService.exportToExcel(exportRows, fileName, columns);
  }

  exportAdminUserProductivityPdf(): void {
    const rawData = this.filteredAdminUsers();
    if (!rawData || rawData.length === 0) {
      alert('No user productivity data available to export.');
      return;
    }

    const curUser = this.currentUser();
    const exportRows = rawData.map((u) => ({
      user: `${u.fullName || 'Unnamed'} (@${u.username})`,
      roleDept: `${u.roleName} - ${u.departmentName || 'All Depts'}`,
      contact: u.phone ? `${u.phone}${u.whatsappNumber ? ' (WA: ' + u.whatsappNumber + ')' : ''}` : u.email || '-',
      status: u.isActive ? 'Active' : 'Inactive',
      lastLogin: u.lastLoginAt ? this.exportService.formatDateDdMmYyyy(u.lastLoginAt) : 'Never',
      files: (u.uploadedFilesCount || 0).toLocaleString('en-IN'),
      scannedPages: (u.totalScannedPages || 0).toLocaleString('en-IN'),
      todayPages: (u.pagesToday || 0).toLocaleString('en-IN'),
      approved: `${u.approvedFilesCount} Files / ${u.approvedPages} Pages`,
      pending: `${u.pendingFilesCount} Files / ${u.pendingPages} Pages`,
      rejected: `${u.rejectedFilesCount} Files / ${u.rejectedPages} Pages`,
      checker: u.checkerReviewedFiles > 0 ? `${u.checkerReviewedFiles} Files (${u.checkerReviewedPages} Pages)` : '-',
    }));

    const columns: ExportColumn[] = [
      { key: 'user', label: 'User Details' },
      { key: 'roleDept', label: 'Role & Department' },
      { key: 'contact', label: 'Contact' },
      { key: 'status', label: 'Status' },
      { key: 'lastLogin', label: 'Last Login' },
      { key: 'files', label: 'Files' },
      { key: 'scannedPages', label: 'Scanned Pages' },
      { key: 'todayPages', label: 'Today' },
      { key: 'approved', label: 'Approved (Files / Pages)' },
      { key: 'pending', label: 'Pending (Files / Pages)' },
      { key: 'rejected', label: 'Rejected (Files / Pages)' },
      { key: 'checker', label: 'Checker Reviews (Files / Pages)' },
    ];

    let reportTitle = 'User Work & Page Audit Directory';
    let reportSubtitle = `Audit Period: ${this.fromDate()} to ${this.toDate()}`;

    if (this.isMaker() && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      reportTitle = 'Official Digitization Work & Billing Audit Statement';
      reportSubtitle = `Operator: ${curUser?.fullName || curUser?.username} | Dept: ${curUser?.departmentName || 'Nahar Developers'} | Period: ${this.fromDate()} to ${this.toDate()}`;
    } else if ((this.isAgencyChecker() || this.isDeptChecker()) && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      reportTitle = 'Official Quality Assurance & Verification Audit Statement';
      reportSubtitle = `QA Auditor: ${curUser?.fullName || curUser?.username} | Dept: ${curUser?.departmentName || 'Nahar Developers'} | Period: ${this.fromDate()} to ${this.toDate()}`;
    }

    const firstUser = rawData[0];
    const kpis: ExportKpi[] = (!this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin() && (this.isMaker() || this.isAgencyChecker() || this.isDeptChecker())) && firstUser
      ? [
          { label: 'Scanned Pages (Gross Billing)', value: (firstUser.totalScannedPages || 0).toLocaleString('en-IN') },
          { label: 'Approved Output Pages', value: (firstUser.approvedPages || 0).toLocaleString('en-IN') },
          { label: 'Under QC Review Pages', value: (firstUser.pendingPages || 0).toLocaleString('en-IN') },
          { label: 'Rejected / Correction Pages', value: (firstUser.rejectedPages || 0).toLocaleString('en-IN') },
          { label: 'Total Files Digitized', value: (firstUser.uploadedFilesCount || 0).toLocaleString('en-IN') },
        ]
      : [
          { label: 'Total Users', value: this.totalUsersCount() },
          { label: 'Active Users', value: this.totalActiveUsers() },
          { label: 'Total Scanned Pages', value: (this.totalScannedPagesAllUsers() || 0).toLocaleString('en-IN') },
          { label: 'Pages Done Today', value: (this.totalPagesTodayAllUsers() || 0).toLocaleString('en-IN') },
          { label: 'Approved Pages', value: (this.totalApprovedPagesAllUsers() || 0).toLocaleString('en-IN') },
          { label: 'Pending Pages', value: (this.totalPendingPagesAllUsers() || 0).toLocaleString('en-IN') },
          { label: 'Rejected Pages', value: (this.totalRejectedPagesAllUsers() || 0).toLocaleString('en-IN') },
        ];

    this.exportService.exportToPdf(
      reportTitle,
      reportSubtitle,
      exportRows,
      columns,
      kpis
    );
  }

  exportDeptProgressExcel(): void {
    const rawData = this.deptProgressData();
    if (!rawData || rawData.length === 0) {
      alert('No department progress data available to export.');
      return;
    }

    const exportRows = rawData.map((d) => ({
      departmentName: d.departmentName,
      zoneName: d.zoneName || 'City Wide',
      totalFiles: d.totalFiles,
      totalPages: d.totalPages,
      approvedFiles: d.approvedFiles,
      approvedPages: d.approvedPages,
      rejectedFiles: d.rejectedFiles,
      rejectedPages: d.rejectedPages,
      pendingFiles: d.pendingFiles,
      pendingPages: d.pendingPages,
      activeMakers: d.activeMakers,
      activeCheckers: d.activeCheckers,
      completionRate: `${d.completionRate}%`,
    }));

    const columns: ExportColumn[] = [
      { key: 'departmentName', label: 'Department' },
      { key: 'zoneName', label: 'Zone' },
      { key: 'totalFiles', label: 'Total Files' },
      { key: 'totalPages', label: 'Total Scanned Pages' },
      { key: 'approvedFiles', label: 'Approved Files' },
      { key: 'approvedPages', label: 'Approved Pages' },
      { key: 'rejectedFiles', label: 'Rejected Files' },
      { key: 'rejectedPages', label: 'Rejected Pages' },
      { key: 'pendingFiles', label: 'Pending Files' },
      { key: 'pendingPages', label: 'Pending Pages' },
      { key: 'activeMakers', label: 'Active Makers' },
      { key: 'activeCheckers', label: 'Active Checkers' },
      { key: 'completionRate', label: 'Completion Rate' },
    ];

    this.exportService.exportToExcel(exportRows, 'Department_Digitization_Progress_Report', columns);
  }

  exportDeptProgressPdf(): void {
    const rawData = this.deptProgressData();
    if (!rawData || rawData.length === 0) {
      alert('No department progress data available to export.');
      return;
    }

    const exportRows = rawData.map((d) => ({
      departmentName: d.departmentName,
      zoneName: d.zoneName || 'City Wide',
      totalFiles: (d.totalFiles || 0).toLocaleString('en-IN'),
      totalPages: (d.totalPages || 0).toLocaleString('en-IN'),
      approved: `${d.approvedFiles} Files / ${d.approvedPages} Pages`,
      rejected: `${d.rejectedFiles} Files / ${d.rejectedPages} Pages`,
      pending: `${d.pendingFiles} Files / ${d.pendingPages} Pages`,
      staff: `${d.activeMakers} Makers / ${d.activeCheckers} Checkers`,
      completionRate: `${d.completionRate}%`,
    }));

    const columns: ExportColumn[] = [
      { key: 'departmentName', label: 'Department' },
      { key: 'zoneName', label: 'Zone' },
      { key: 'totalFiles', label: 'Total Files' },
      { key: 'totalPages', label: 'Scanned Pages' },
      { key: 'approved', label: 'Approved (Files / Pages)' },
      { key: 'rejected', label: 'Rejected (Files / Pages)' },
      { key: 'pending', label: 'Pending (Files / Pages)' },
      { key: 'staff', label: 'Active Staff (Makers / Checkers)' },
      { key: 'completionRate', label: 'Completion Rate' },
    ];

    const kpis: ExportKpi[] = [
      { label: 'Total Departments', value: rawData.length },
      { label: 'Total Files', value: (this.totalDeptFiles() || 0).toLocaleString('en-IN') },
      { label: 'Total Scanned Pages', value: (this.totalDeptPages() || 0).toLocaleString('en-IN') },
      { label: 'Approved Pages', value: (this.totalDeptApprovedPages() || 0).toLocaleString('en-IN') },
      { label: 'Overall Completion Rate', value: `${this.overallCompletionRate()}%` },
    ];

    this.exportService.exportToPdf(
      'Department Digitization Progress & Completion Directory',
      `Audit Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns,
      kpis
    );
  }

  exportDailyIntakeExcel(): void {
    const rawData = this.dailyIntakeVsRejectionData();
    if (!rawData || rawData.length === 0) {
      alert('No daily intake data available to export.');
      return;
    }

    const exportRows = rawData.map((r) => ({
      date: this.exportService.formatDateDdMmYyyy(r.date),
      intakeFiles: r.intakeFiles,
      intakePages: r.intakePages,
      approvedFiles: r.approvedFiles,
      approvedPages: r.approvedPages,
      rejectedFiles: r.rejectedFiles,
      rejectedPages: r.rejectedPages,
      pendingFiles: r.pendingFiles,
      pendingPages: r.pendingPages,
      rejectionRate: `${r.rejectionRate}%`,
    }));

    const columns: ExportColumn[] = [
      { key: 'date', label: 'Date' },
      { key: 'intakeFiles', label: 'Intake Files' },
      { key: 'intakePages', label: 'Intake Pages' },
      { key: 'approvedFiles', label: 'Approved Files' },
      { key: 'approvedPages', label: 'Approved Pages' },
      { key: 'rejectedFiles', label: 'Rejected Files' },
      { key: 'rejectedPages', label: 'Rejected Pages' },
      { key: 'pendingFiles', label: 'Pending Files' },
      { key: 'pendingPages', label: 'Pending Pages' },
      { key: 'rejectionRate', label: 'Rejection Rate' },
    ];

    this.exportService.exportToExcel(exportRows, 'Daily_Intake_vs_Rejection_Report', columns);
  }

  exportDailyIntakePdf(): void {
    const rawData = this.dailyIntakeVsRejectionData();
    if (!rawData || rawData.length === 0) {
      alert('No daily intake data available to export.');
      return;
    }

    const exportRows = rawData.map((r) => ({
      date: this.exportService.formatDateDdMmYyyy(r.date),
      intake: `${r.intakeFiles} Files / ${r.intakePages} Pages`,
      approved: `${r.approvedFiles} Files / ${r.approvedPages} Pages`,
      rejected: `${r.rejectedFiles} Files / ${r.rejectedPages} Pages`,
      pending: `${r.pendingFiles} Files / ${r.pendingPages} Pages`,
      rejectionRate: `${r.rejectionRate}%`,
    }));

    const columns: ExportColumn[] = [
      { key: 'date', label: 'Date' },
      { key: 'intake', label: 'Intake (Files / Pages)' },
      { key: 'approved', label: 'Approved (Files / Pages)' },
      { key: 'rejected', label: 'Rejected (Files / Pages)' },
      { key: 'pending', label: 'Pending (Files / Pages)' },
      { key: 'rejectionRate', label: 'Rejection Rate' },
    ];

    const kpis: ExportKpi[] = [
      { label: 'Intake Scanned Pages', value: (this.totalDailyIntakePages() || 0).toLocaleString('en-IN') },
      { label: 'Approved Pages', value: (this.totalDailyApprovedPages() || 0).toLocaleString('en-IN') },
      { label: 'Rejected Pages', value: (this.totalDailyRejectedPages() || 0).toLocaleString('en-IN') },
      { label: 'Avg Rejection Rate', value: `${this.avgRejectionRate()}%` },
    ];

    this.exportService.exportToPdf(
      'Daily Intake vs Quality Trend Log',
      `Audit Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns,
      kpis
    );
  }

  exportUserActivityExcel(): void {
    const data = this.userActivityData();
    if (!data || !data.users || data.users.length === 0) {
      alert('No user activity data to export.');
      return;
    }
    const exportRows = data.users.map((u) => ({
      userId: u.userId,
      fullName: u.fullName,
      department: u.department,
      loginCount: u.loginCount,
      documentsAccessed: u.documentsAccessed,
      documentsUploaded: u.documentsUploaded,
      lastActive: this.exportService.formatDateDdMmYyyy(u.lastActive),
    }));
    const columns: ExportColumn[] = [
      { key: 'userId', label: 'User ID' },
      { key: 'fullName', label: 'Full Name' },
      { key: 'department', label: 'Department' },
      { key: 'loginCount', label: 'Logins' },
      { key: 'documentsAccessed', label: 'Documents Accessed' },
      { key: 'documentsUploaded', label: 'Documents Uploaded' },
      { key: 'lastActive', label: 'Last Active' },
    ];
    this.exportService.exportToExcel(exportRows, 'User_Activity_Report', columns);
  }

  exportUserActivityPdf(): void {
    const data = this.userActivityData();
    if (!data || !data.users || data.users.length === 0) {
      alert('No user activity data to export.');
      return;
    }
    const exportRows = data.users.map((u) => ({
      fullName: u.fullName,
      department: u.department,
      loginCount: u.loginCount,
      documentsAccessed: u.documentsAccessed,
      documentsUploaded: u.documentsUploaded,
      lastActive: this.exportService.formatDateDdMmYyyy(u.lastActive),
    }));
    const columns: ExportColumn[] = [
      { key: 'fullName', label: 'User' },
      { key: 'department', label: 'Department' },
      { key: 'loginCount', label: 'Logins' },
      { key: 'documentsAccessed', label: 'Docs Accessed' },
      { key: 'documentsUploaded', label: 'Docs Uploaded' },
      { key: 'lastActive', label: 'Last Active' },
    ];
    this.exportService.exportToPdf(
      'User Activity Report',
      `Audit Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns
    );
  }

  exportCategoryUsageExcel(): void {
    const data = this.categoryUsageData();
    if (!data || !data.categories || data.categories.length === 0) {
      alert('No category usage data to export.');
      return;
    }
    const exportRows = data.categories.map((c) => ({
      categoryName: c.categoryName,
      documentCount: c.documentCount,
      viewCount: c.viewCount,
      percentage: `${c.percentage.toFixed(1)}%`,
    }));
    const columns: ExportColumn[] = [
      { key: 'categoryName', label: 'Category' },
      { key: 'documentCount', label: 'Document Count' },
      { key: 'viewCount', label: 'Views' },
      { key: 'percentage', label: 'Share (%)' },
    ];
    this.exportService.exportToExcel(exportRows, 'Category_Usage_Report', columns);
  }

  exportCategoryUsagePdf(): void {
    const data = this.categoryUsageData();
    if (!data || !data.categories || data.categories.length === 0) {
      alert('No category usage data to export.');
      return;
    }
    const exportRows = data.categories.map((c) => ({
      categoryName: c.categoryName,
      documentCount: c.documentCount,
      viewCount: c.viewCount,
      percentage: `${c.percentage.toFixed(1)}%`,
    }));
    const columns: ExportColumn[] = [
      { key: 'categoryName', label: 'Category' },
      { key: 'documentCount', label: 'Documents' },
      { key: 'viewCount', label: 'Views' },
      { key: 'percentage', label: 'Share (%)' },
    ];
    const kpis: ExportKpi[] = [{ label: 'Total Documents', value: data.totalDocuments }];
    this.exportService.exportToPdf(
      'Category Usage Report',
      `Audit Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns,
      kpis
    );
  }

  exportDepartmentStatsExcel(): void {
    const data = this.departmentStatsData();
    if (!data || !data.departments || data.departments.length === 0) {
      alert('No department stats data to export.');
      return;
    }
    const exportRows = data.departments.map((d) => ({
      departmentName: d.departmentName,
      zone: d.zone,
      scannedCount: d.scannedCount,
      indexedCount: d.indexedCount,
      uploadedCount: d.uploadedCount,
    }));
    const columns: ExportColumn[] = [
      { key: 'departmentName', label: 'Department' },
      { key: 'zone', label: 'Zone' },
      { key: 'scannedCount', label: 'Scanned' },
      { key: 'indexedCount', label: 'Indexed' },
      { key: 'uploadedCount', label: 'Uploaded' },
    ];
    this.exportService.exportToExcel(exportRows, 'Department_Overview_Report', columns);
  }

  exportDepartmentStatsPdf(): void {
    const data = this.departmentStatsData();
    if (!data || !data.departments || data.departments.length === 0) {
      alert('No department stats data to export.');
      return;
    }
    const exportRows = data.departments.map((d) => ({
      departmentName: d.departmentName,
      zone: d.zone,
      scannedCount: d.scannedCount,
      indexedCount: d.indexedCount,
      uploadedCount: d.uploadedCount,
    }));
    const columns: ExportColumn[] = [
      { key: 'departmentName', label: 'Department' },
      { key: 'zone', label: 'Zone' },
      { key: 'scannedCount', label: 'Scanned' },
      { key: 'indexedCount', label: 'Indexed' },
      { key: 'uploadedCount', label: 'Uploaded' },
    ];
    const kpis: ExportKpi[] = [{ label: 'Total Uploads', value: data.totalUploaded }];
    this.exportService.exportToPdf(
      'Department Overview Statistics',
      `Audit Period: ${this.fromDate()} to ${this.toDate()}`,
      exportRows,
      columns,
      kpis
    );
  }

  loadReport(): void {
    if (this.isMaker() && !this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin()) {
      this.loadMakerDocuments();
      return;
    }

    this.loading.set(true);

    const filter: ReportFilter = {
      reportType: this.selectedReportType(),
      fromDate: this.fromDate(),
      toDate: this.toDate(),
    };

    if (!this.isAdmin() && !this.isSupervisor() && !this.isSuperAdmin() && (this.isAgencyChecker() || this.isDeptChecker())) {
      const curUser = this.currentUser();
      const uId = curUser?.id || curUser?.userId;
      if (uId) {
        filter.userId = uId;
      }
    }

    switch (this.selectedReportType()) {
      case 'admin-user-productivity':
        this.reportsService.getAdminUserProductivityReport(filter).subscribe({
          next: (data) => {
            this.adminUserProductivityData.set(data);
            this.deptProgressData.set(null);
            this.dailyIntakeVsRejectionData.set(null);
            this.userActivityData.set(null);
            this.categoryUsageData.set(null);
            this.departmentStatsData.set(null);
            this.buildAdminProductivityCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'dept-progress':
        this.reportsService.getDepartmentProgressReport(filter).subscribe({
          next: (data) => {
            this.deptProgressData.set(data);
            this.adminUserProductivityData.set(null);
            this.dailyIntakeVsRejectionData.set(null);
            this.userActivityData.set(null);
            this.categoryUsageData.set(null);
            this.departmentStatsData.set(null);
            this.buildDeptProgressCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'daily-intake-rejection':
        this.reportsService.getDailyIntakeVsRejectionReport(filter).subscribe({
          next: (data) => {
            this.dailyIntakeVsRejectionData.set(data);
            this.adminUserProductivityData.set(null);
            this.deptProgressData.set(null);
            this.userActivityData.set(null);
            this.categoryUsageData.set(null);
            this.departmentStatsData.set(null);
            this.buildDailyIntakeCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'user-activity':
        this.reportsService.getUserActivityReport(filter).subscribe({
          next: (data) => {
            this.userActivityData.set(data);
            this.adminUserProductivityData.set(null);
            this.deptProgressData.set(null);
            this.dailyIntakeVsRejectionData.set(null);
            this.categoryUsageData.set(null);
            this.departmentStatsData.set(null);
            this.buildUserActivityCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'category-usage':
        this.reportsService.getCategoryUsageReport(filter).subscribe({
          next: (data) => {
            this.categoryUsageData.set(data);
            this.adminUserProductivityData.set(null);
            this.deptProgressData.set(null);
            this.dailyIntakeVsRejectionData.set(null);
            this.userActivityData.set(null);
            this.departmentStatsData.set(null);
            this.buildCategoryUsageCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'department-stats':
        this.reportsService.getDepartmentStatsReport(filter).subscribe({
          next: (data) => {
            this.departmentStatsData.set(data);
            this.adminUserProductivityData.set(null);
            this.deptProgressData.set(null);
            this.dailyIntakeVsRejectionData.set(null);
            this.userActivityData.set(null);
            this.categoryUsageData.set(null);
            this.buildDepartmentStatsCharts(data);
            this.loading.set(false);
          },
          error: () => this.loading.set(false),
        });
        break;

      case 'document-audit':
        this.loadDocumentAuditReport();
        break;

      case 'physical-intake-scan':
        this.loadPhysicalIntakeScanReport();
        break;

      case 'scanned-by-report':
        this.loadScannedByStatsReport();
        break;
    }
  }

  loadDocumentAuditReport(): void {
    this.loading.set(true);
    this.reportsService.getDocumentAuditReport({
      fromDate: this.fromDate(),
      toDate: this.toDate(),
      actionType: this.auditActionType() !== 'all' ? this.auditActionType() : undefined,
      search: this.auditSearch().trim() || undefined,
      page: this.auditPage(),
      pageSize: this.auditPageSize()
    }).subscribe({
      next: (res) => {
        this.auditTrailData.set(res.items || []);
        this.auditTotalCount.set(res.totalCount || 0);
        this.adminUserProductivityData.set(null);
        this.deptProgressData.set(null);
        this.dailyIntakeVsRejectionData.set(null);
        this.userActivityData.set(null);
        this.categoryUsageData.set(null);
        this.departmentStatsData.set(null);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  onAuditSearch(): void {
    this.auditPage.set(1);
    this.loadDocumentAuditReport();
  }

  onAuditActionTypeChange(action: string): void {
    this.auditActionType.set(action);
    this.auditPage.set(1);
    this.loadDocumentAuditReport();
  }

  goToAuditPage(newPage: number): void {
    if (newPage < 1 || newPage > this.totalAuditPages()) return;
    this.auditPage.set(newPage);
    this.loadDocumentAuditReport();
  }

  exportDocumentAuditExcel(): void {
    this.reportsService.exportDocumentAuditExcel({
      fromDate: this.fromDate(),
      toDate: this.toDate(),
      actionType: this.auditActionType() !== 'all' ? this.auditActionType() : undefined,
      search: this.auditSearch().trim() || undefined
    }).subscribe({
      next: (blob) => this.triggerBlobDownload(blob, `Nahar_Document_Audit_Report_${this.fromDate()}_to_${this.toDate()}.xlsx`),
      error: () => alert('Failed to export audit trail report to Excel.')
    });
  }

  private ensureIntakeFilterOptionsLoaded(): void {
    if (this.intakeBlockOptions().length === 0) {
      this.api.get<any[]>('/api/v1/master/getWards').subscribe({
        next: (rows) => {
          if (!Array.isArray(rows)) return;
          this.intakeBlockOptions.set(
            rows.map((w: any) => ({
              id: Number(w.id ?? w.iWardId ?? w.Id),
              name: this.exportService.normalizeBlockLabel(String(w.name ?? w.sWardName ?? w.Name ?? '')),
            }))
          );
        },
        error: () => {},
      });
    }
    if (this.intakeDeptOptions().length === 0) {
      this.api.get<any[]>('/api/v1/master/getDepartments').subscribe({
        next: (rows) => {
          if (!Array.isArray(rows)) return;
          this.intakeDeptOptions.set(
            rows.map((d: any) => ({
              id: Number(d.id ?? d.iDepartmentId ?? d.Id),
              name: String(d.name ?? d.sDepartmentName ?? d.Name ?? ''),
            }))
          );
        },
        error: () => {},
      });
    }
  }

  loadPhysicalIntakeScanReport(): void {
    const isSimple = this.selectedReportType() === 'scanned-by-report';
    if (!isSimple) {
      this.ensureIntakeFilterOptionsLoaded();
    }
    this.loading.set(true);

    const wardId = !isSimple && this.intakeScanWardId() !== 'all' ? Number(this.intakeScanWardId()) : undefined;
    const deptId = !isSimple && this.intakeScanDeptId() !== 'all' ? Number(this.intakeScanDeptId()) : undefined;

    this.documentIndexService.getPaged({
      page: this.intakeScanPage(),
      pageSize: this.intakeScanPageSize(),
      search: this.intakeScanSearch().trim() || undefined,
      departmentId: deptId,
      wardId,
      fromDate: this.fromDate(),
      toDate: this.toDate(),
    }).subscribe({
      next: (res) => {
        const items = (res.items || []).map((r) => ({
          ...r,
          wardName: r.wardName ? this.exportService.normalizeBlockLabel(r.wardName) : r.wardName,
        }));
        this.intakeScanRecords.set(items);
        this.intakeScanTotal.set(res.totalCount || 0);
        this.adminUserProductivityData.set(null);
        this.deptProgressData.set(null);
        this.dailyIntakeVsRejectionData.set(null);
        this.userActivityData.set(null);
        this.categoryUsageData.set(null);
        this.departmentStatsData.set(null);
        this.barChartData.set(null);
        this.pieChartData.set(null);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  onIntakeScanFilterChange(): void {
    this.intakeScanPage.set(1);
    this.loadPhysicalIntakeScanReport();
  }

  goToIntakeScanPage(newPage: number): void {
    if (newPage < 1 || newPage > this.totalIntakeScanPages()) return;
    this.intakeScanPage.set(newPage);
    this.loadPhysicalIntakeScanReport();
  }

  getIntakeBlockDisplay(record: DocumentIndexRecord): string {
    return this.exportService.normalizeBlockLabel(record.wardName) || (record.wardId ? `Block #${record.wardId}` : '-');
  }

  formatDdMmYyyy(value: string | Date | null | undefined): string {
    return this.exportService.formatDateDdMmYyyy(value);
  }

  exportPhysicalIntakeScanExcel(): void {
    const wardId = this.intakeScanWardId() !== 'all' ? Number(this.intakeScanWardId()) : undefined;
    const deptId = this.intakeScanDeptId() !== 'all' ? Number(this.intakeScanDeptId()) : undefined;
    const now = new Date();
    const dd = String(now.getDate()).padStart(2, '0');
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const yyyy = now.getFullYear();

    this.documentIndexService.exportExcel({
      search: this.intakeScanSearch().trim() || undefined,
      departmentId: deptId,
      wardId,
      fromDate: this.fromDate(),
      toDate: this.toDate(),
    }).subscribe({
      next: (blob) => this.triggerBlobDownload(blob, `Physical_Intake_Scan_Report_${dd}-${mm}-${yyyy}.xlsx`),
      error: () => alert('Failed to export Physical Intake & Scan Report to Excel.'),
    });
  }

  exportPhysicalIntakeScanPdf(): void {
    const rawData = this.intakeScanRecords();
    if (!rawData || rawData.length === 0) {
      alert('No physical intake records available to export.');
      return;
    }

    const kpis: ExportKpi[] = [
      { label: 'Total Records', value: this.intakeScanTotal() },
      { label: 'Scanned Recorded', value: rawData.filter((r) => !!r.scanBy || !!r.scanDate).length },
    ];
    const subtitle = `Audit Period: ${this.exportService.formatDateDdMmYyyy(this.fromDate())} to ${this.exportService.formatDateDdMmYyyy(this.toDate())}`;

    const exportRows = rawData.map((r, index) => ({
      sNo: (this.intakeScanPage() - 1) * this.intakeScanPageSize() + index + 1,
      fileNumber: r.fileNumber,
      fileName: r.fileName || '-',
      zoneName: r.zoneName || '-',
      blockName: this.getIntakeBlockDisplay(r),
      departmentName: r.departmentName || '-',
      categoryName: r.categoryName || '-',
      docReceivedDate: this.exportService.formatDateDdMmYyyy(r.docReceivedDate),
      scanBy: r.scanBy || '-',
      scanDate: this.exportService.formatDateDdMmYyyy(r.scanDate),
      docReturnDate: r.docReturnDate ? this.exportService.formatDateDdMmYyyy(r.docReturnDate) : 'Pending',
    }));

    const columns: ExportColumn[] = [
      { key: 'sNo', label: 'S.No' },
      { key: 'fileNumber', label: 'File Number' },
      { key: 'fileName', label: 'File Title' },
      { key: 'zoneName', label: 'Zone' },
      { key: 'blockName', label: 'Block' },
      { key: 'departmentName', label: 'Department' },
      { key: 'categoryName', label: 'Category' },
      { key: 'docReceivedDate', label: 'Received Date' },
      { key: 'scanBy', label: 'Scan By' },
      { key: 'scanDate', label: 'Scan Date' },
      { key: 'docReturnDate', label: 'Return Date' },
    ];

    this.exportService.exportToPdf(
      'Physical Intake & Scan Report',
      subtitle,
      exportRows,
      columns,
      kpis
    );
  }

  loadScannedByStatsReport(): void {
    this.loading.set(true);
    this.scannedByPage.set(1);
    const exactDate = this.scannedByExactDate().trim() || undefined;
    this.reportsService.getScannedByStatsReport({
      fromDate: this.fromDate(),
      toDate: this.toDate(),
      search: this.scannedBySearch().trim() || undefined,
      scanDate: exactDate,
    }).subscribe({
      next: (res) => {
        this.scannedByStatsData.set(res);
        this.adminUserProductivityData.set(null);
        this.deptProgressData.set(null);
        this.dailyIntakeVsRejectionData.set(null);
        this.userActivityData.set(null);
        this.categoryUsageData.set(null);
        this.departmentStatsData.set(null);
        this.buildScannedByStatsCharts(res);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  onScannedByFilterChange(): void {
    this.loadScannedByStatsReport();
  }

  onSelectScannerDrilldown(scanBy: string): void {
    this.scannedBySearch.set(scanBy === 'Not Specified' ? '' : scanBy);
    this.scannedByViewMode.set('by-date');
    this.loadScannedByStatsReport();
  }

  onSelectDateDrilldown(scanDate: string | null | undefined): void {
    if (!scanDate) return;
    const isoDate = scanDate.slice(0, 10);
    this.scannedByExactDate.set('');
    this.fromDate.set(isoDate);
    this.toDate.set(isoDate);
    this.activePreset.set('custom');
    this.scannedByViewMode.set('by-date');
    this.loadScannedByStatsReport();
  }

  exportScannedByStatsExcel(): void {
    const exactDate = this.scannedByExactDate().trim() || undefined;
    const viewMode = this.scannedByViewMode();
    const now = new Date();
    const dd = String(now.getDate()).padStart(2, '0');
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const yyyy = now.getFullYear();
    const filePrefix =
      viewMode === 'by-date' ? 'Scanned_By_Date_Wise_Report' : 'Scanned_By_Person_Report';

    this.reportsService.exportScannedByStatsExcel({
      fromDate: this.fromDate(),
      toDate: this.toDate(),
      search: this.scannedBySearch().trim() || undefined,
      scanDate: exactDate,
      viewMode,
    }).subscribe({
      next: (blob) => this.triggerBlobDownload(blob, `${filePrefix}_${dd}-${mm}-${yyyy}.xlsx`),
      error: () => alert('Failed to export Scanned By Stats Report to Excel.'),
    });
  }

  exportScannedByStatsPdf(): void {
    const stats = this.scannedByStatsData();
    if (!stats || (stats.byScanner.length === 0 && stats.byDateAndScanner.length === 0)) {
      alert('No scanner statistics available to export.');
      return;
    }

    const exactDate = this.scannedByExactDate().trim();
    const periodLabel = exactDate
      ? `Scan Date: ${this.exportService.formatDateDdMmYyyy(exactDate)}`
      : `Audit Period: ${this.exportService.formatDateDdMmYyyy(this.fromDate())} to ${this.exportService.formatDateDdMmYyyy(this.toDate())}`;

    const kpis: ExportKpi[] = [
      { label: 'Total Files Scanned', value: this.totalScannedFilesStat() },
      { label: 'Total Pages Scanned', value: this.totalScannedPagesStat() },
      { label: 'Scanner Persons', value: this.totalScannerPersonsStat() },
      { label: 'Active Scan Dates', value: this.distinctScanDatesStat() },
    ];

    if (this.scannedByViewMode() === 'by-date') {
      const rows = stats.byDateAndScanner.map((d, idx) => ({
        sNo: idx + 1,
        scanDate: this.exportService.formatDateDdMmYyyy(d.scanDate),
        scanBy: d.scanBy,
        filesScanned: d.filesScanned,
        pagesScanned: d.pagesScanned ?? d.filesScanned,
      }));
      const columns: ExportColumn[] = [
        { key: 'sNo', label: 'S.No' },
        { key: 'scanDate', label: 'Scan Date' },
        { key: 'scanBy', label: 'Scanned By' },
        { key: 'filesScanned', label: 'Files Scanned' },
        { key: 'pagesScanned', label: 'Pages Scanned' },
      ];
      this.exportService.exportToPdf('Scanned By Date Report', periodLabel, rows, columns, kpis);
      return;
    }

    const rows = stats.byScanner.map((s, idx) => ({
      sNo: idx + 1,
      scanBy: s.scanBy,
      totalFilesScanned: s.totalFilesScanned,
      totalPagesScanned: s.totalPagesScanned ?? s.totalFilesScanned,
      activeScanDays: s.activeScanDays,
      firstScanDate: this.exportService.formatDateDdMmYyyy(s.firstScanDate),
      lastScanDate: this.exportService.formatDateDdMmYyyy(s.lastScanDate),
    }));
    const columns: ExportColumn[] = [
      { key: 'sNo', label: 'S.No' },
      { key: 'scanBy', label: 'Scanned By' },
      { key: 'totalFilesScanned', label: 'Total Files Scanned' },
      { key: 'totalPagesScanned', label: 'Total Pages Scanned' },
      { key: 'activeScanDays', label: 'Active Scan Days' },
      { key: 'firstScanDate', label: 'First Scan Date' },
      { key: 'lastScanDate', label: 'Last Scan Date' },
    ];
    this.exportService.exportToPdf('Scanned By Person Stats Report', periodLabel, rows, columns, kpis);
  }

  private buildScannedByStatsCharts(data: ScannedByStatsReport): void {
    const top = (data.byScanner || []).slice(0, 10);
    if (top.length === 0) {
      this.barChartData.set(null);
      this.pieChartData.set(null);
      return;
    }
    this.barChartData.set({
      labels: top.map((s) => s.scanBy),
      datasets: [
        {
          data: top.map((s) => s.totalFilesScanned),
          label: 'Files Scanned',
          backgroundColor: 'rgba(37, 99, 235, 0.78)',
          borderColor: '#2563EB',
          borderWidth: 1.5,
        },
      ],
    });
    this.pieChartData.set(null);
  }

  openScannedFilesModal(scanBy?: string | null, scanDate?: string | null): void {
    const person = scanBy && scanBy !== 'all' ? scanBy : null;
    const date = scanDate ? scanDate.slice(0, 10) : null;
    this.scannedFilesTargetScanBy.set(person);
    this.scannedFilesTargetDate.set(date);
    this.scannedFilesSearch.set('');
    this.scannedFilesPage.set(1);

    if (person && date) {
      this.scannedFilesModalTitle.set(`Scanned Files — ${person} (${this.exportService.formatDateDdMmYyyy(date)})`);
    } else if (person) {
      this.scannedFilesModalTitle.set(`Scanned Files — ${person}`);
    } else if (date) {
      this.scannedFilesModalTitle.set(`Scanned Files — Date: ${this.exportService.formatDateDdMmYyyy(date)}`);
    } else {
      this.scannedFilesModalTitle.set('All Scanned Files');
    }

    this.scannedFilesModalOpen.set(true);
    this.loadScannedFilesModalData();
  }

  closeScannedFilesModal(): void {
    this.scannedFilesModalOpen.set(false);
  }

  loadScannedFilesModalData(): void {
    this.scannedFilesLoading.set(true);
    const date = this.scannedFilesTargetDate();
    this.reportsService.getScannedFilesList({
      scanBy: this.scannedFilesTargetScanBy() || undefined,
      scanDate: date || undefined,
      fromDate: !date ? this.fromDate() : undefined,
      toDate: !date ? this.toDate() : undefined,
      search: this.scannedFilesSearch().trim() || undefined,
      page: this.scannedFilesPage(),
      pageSize: this.scannedFilesPageSize(),
    }).subscribe({
      next: (res) => {
        this.scannedFilesData.set(res);
        this.scannedFilesLoading.set(false);
      },
      error: () => {
        this.scannedFilesLoading.set(false);
      }
    });
  }

  onScannedFilesSearch(): void {
    this.scannedFilesPage.set(1);
    this.loadScannedFilesModalData();
  }

  goToScannedFilesPage(page: number): void {
    if (page < 1 || page > this.totalScannedFilesModalPages()) return;
    this.scannedFilesPage.set(page);
    this.loadScannedFilesModalData();
  }

  onScannedFilesPageSizeChange(size: number): void {
    this.scannedFilesPageSize.set(Number(size));
    this.scannedFilesPage.set(1);
    this.loadScannedFilesModalData();
  }

  exportScannedFilesListExcel(): void {
    const scanBy = this.scannedFilesTargetScanBy();
    const date = this.scannedFilesTargetDate();
    const now = new Date();
    const dd = String(now.getDate()).padStart(2, '0');
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const yyyy = now.getFullYear();

    this.reportsService.exportScannedFilesExcel({
      scanBy: scanBy || undefined,
      scanDate: date || undefined,
      fromDate: !date ? this.fromDate() : undefined,
      toDate: !date ? this.toDate() : undefined,
      search: this.scannedFilesSearch().trim() || undefined,
    }).subscribe({
      next: (blob) => {
        const prefix = scanBy ? scanBy.replace(/\s+/g, '_') : 'All';
        this.triggerBlobDownload(blob, `Scanned_Files_${prefix}_${dd}-${mm}-${yyyy}.xlsx`);
      },
      error: () => alert('Failed to export scanned files list to Excel.')
    });
  }

  private triggerBlobDownload(blob: Blob, fileName: string): void {
    const url = window.URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    window.URL.revokeObjectURL(url);
  }

  // --- Chart Building Methods ---

  private buildAdminProductivityCharts(data: AdminUserProductivityItem[]): void {
    // Top 8 users by pages scanned
    const sorted = [...data].sort((a, b) => (b.totalScannedPages || 0) - (a.totalScannedPages || 0)).slice(0, 8);
    const labels = sorted.map((u) => u.fullName || u.username);

    this.barChartData.set({
      labels,
      datasets: [
        {
          data: sorted.map((u) => u.totalScannedPages),
          label: 'Total Scanned Pages',
          backgroundColor: 'rgba(59, 130, 246, 0.75)',
          borderColor: '#3B82F6',
          borderWidth: 1.5,
        },
        {
          data: sorted.map((u) => u.pagesToday),
          label: "Today's Pages",
          backgroundColor: 'rgba(16, 185, 129, 0.75)',
          borderColor: '#10B981',
          borderWidth: 1.5,
        },
      ],
    });

    // Doughnut/Pie: Distribution of Pages (Approved, Rejected, Pending Review)
    const approved = data.reduce((acc, u) => acc + (u.approvedPages || 0), 0);
    const rejected = data.reduce((acc, u) => acc + (u.rejectedPages || 0), 0);
    const pending = data.reduce((acc, u) => acc + (u.pendingPages || 0), 0);

    this.pieChartData.set({
      labels: ['Approved Pages', 'Pending Pages', 'Rejected Pages'],
      datasets: [
        {
          data: [approved, pending, rejected],
          backgroundColor: ['#10B981', '#F59E0B', '#EF4444'],
        },
      ],
    });
  }

  private buildDeptProgressCharts(data: DepartmentProgressItem[]): void {
    const sorted = [...data].sort((a, b) => (b.totalPages || 0) - (a.totalPages || 0)).slice(0, 8);
    const labels = sorted.map((d) => d.departmentName);

    this.barChartData.set({
      labels,
      datasets: [
        {
          data: sorted.map((d) => d.totalPages),
          label: 'Total Scanned Pages',
          backgroundColor: 'rgba(59, 130, 246, 0.75)',
          borderColor: '#3B82F6',
          borderWidth: 1.5,
        },
        {
          data: sorted.map((d) => d.approvedPages),
          label: 'Approved Pages',
          backgroundColor: 'rgba(16, 185, 129, 0.75)',
          borderColor: '#10B981',
          borderWidth: 1.5,
        },
      ],
    });

    this.pieChartData.set({
      labels: sorted.map((d) => d.departmentName),
      datasets: [
        {
          data: sorted.map((d) => d.totalFiles),
          backgroundColor: this.generateColors(sorted.length),
        },
      ],
    });
  }

  private buildDailyIntakeCharts(data: DailyIntakeVsRejectionItem[]): void {
    const recent = [...data].slice(0, 14).reverse();
    const labels = recent.map((d) => {
      const dt = new Date(d.date);
      return dt.toLocaleDateString(undefined, { month: 'short', day: 'numeric' });
    });

    this.barChartData.set({
      labels,
      datasets: [
        {
          data: recent.map((d) => d.intakePages),
          label: 'Intake Pages',
          backgroundColor: 'rgba(59, 130, 246, 0.75)',
          borderColor: '#3B82F6',
          borderWidth: 1.5,
        },
        {
          data: recent.map((d) => d.approvedPages),
          label: 'Approved Pages',
          backgroundColor: 'rgba(16, 185, 129, 0.75)',
          borderColor: '#10B981',
          borderWidth: 1.5,
        },
        {
          data: recent.map((d) => d.rejectedPages),
          label: 'Rejected Pages',
          backgroundColor: 'rgba(239, 68, 68, 0.75)',
          borderColor: '#EF4444',
          borderWidth: 1.5,
        },
      ],
    });

    const totalApproved = data.reduce((acc, d) => acc + d.approvedPages, 0);
    const totalRejected = data.reduce((acc, d) => acc + d.rejectedPages, 0);
    const totalPending = data.reduce((acc, d) => acc + d.pendingPages, 0);

    this.pieChartData.set({
      labels: ['Approved Pages', 'Pending Pages', 'Rejected Pages'],
      datasets: [
        {
          data: [totalApproved, totalPending, totalRejected],
          backgroundColor: ['#10B981', '#F59E0B', '#EF4444'],
        },
      ],
    });
  }

  private buildUserActivityCharts(data: UserActivityReport): void {
    const labels = data.users.map((u) => u.fullName);
    this.barChartData.set({
      labels,
      datasets: [
        {
          data: data.users.map((u) => u.loginCount),
          label: 'Logins',
          backgroundColor: 'rgba(59, 130, 246, 0.7)',
          borderColor: '#3B82F6',
          borderWidth: 1,
        },
        {
          data: data.users.map((u) => u.documentsUploaded),
          label: 'Uploads',
          backgroundColor: 'rgba(34, 197, 94, 0.7)',
          borderColor: '#22c55e',
          borderWidth: 1,
        },
      ],
    });

    this.pieChartData.set({
      labels,
      datasets: [
        {
          data: data.users.map((u) => u.documentsAccessed),
          backgroundColor: this.generateColors(data.users.length),
        },
      ],
    });
  }

  private buildCategoryUsageCharts(data: CategoryUsageReport): void {
    const labels = data.categories.map((c) => c.categoryName);
    this.barChartData.set({
      labels,
      datasets: [
        {
          data: data.categories.map((c) => c.viewCount),
          label: 'Views',
          backgroundColor: 'rgba(59, 130, 246, 0.7)',
          borderColor: '#3B82F6',
          borderWidth: 1,
        },
        {
          data: data.categories.map((c) => c.documentCount),
          label: 'Documents',
          backgroundColor: 'rgba(249, 115, 22, 0.7)',
          borderColor: '#f97316',
          borderWidth: 1,
        },
      ],
    });

    this.pieChartData.set({
      labels,
      datasets: [
        {
          data: data.categories.map((c) => c.percentage),
          backgroundColor: this.generateColors(data.categories.length),
        },
      ],
    });
  }

  private buildDepartmentStatsCharts(data: DepartmentStatsReport): void {
    const labels = data.departments.map((d) => d.departmentName);
    this.barChartData.set({
      labels,
      datasets: [
        {
          data: data.departments.map((d) => d.scannedCount),
          label: 'Scanned',
          backgroundColor: 'rgba(59, 130, 246, 0.7)',
          borderColor: '#3B82F6',
          borderWidth: 1,
        },
        {
          data: data.departments.map((d) => d.indexedCount),
          label: 'Indexed',
          backgroundColor: 'rgba(34, 197, 94, 0.7)',
          borderColor: '#22c55e',
          borderWidth: 1,
        },
        {
          data: data.departments.map((d) => d.uploadedCount),
          label: 'Uploaded',
          backgroundColor: 'rgba(249, 115, 22, 0.7)',
          borderColor: '#f97316',
          borderWidth: 1,
        },
      ],
    });

    this.pieChartData.set({
      labels,
      datasets: [
        {
          data: data.departments.map((d) => d.uploadedCount),
          backgroundColor: this.generateColors(data.departments.length),
        },
      ],
    });
  }

  private generateColors(count: number): string[] {
    const palette = [
      '#3B82F6', '#10B981', '#F59E0B', '#EF4444', '#8B5CF6',
      '#06B6D4', '#EC4899', '#6366F1', '#14B8A6', '#F97316',
      '#84CC16', '#0EA5E9', '#D946EF', '#EAB308', '#64748B',
    ];
    const colors: string[] = [];
    for (let i = 0; i < count; i++) {
      colors.push(palette[i % palette.length]);
    }
    return colors;
  }

  private formatDate(d: Date): string {
    const year = d.getFullYear();
    const month = String(d.getMonth() + 1).padStart(2, '0');
    const day = String(d.getDate()).padStart(2, '0');
    return `${year}-${month}-${day}`;
  }

  private getDefaultFromDate(): string {
    const date = new Date();
    date.setDate(date.getDate() - 30);
    return this.formatDate(date);
  }

  private getDefaultToDate(): string {
    return this.formatDate(new Date());
  }
}
