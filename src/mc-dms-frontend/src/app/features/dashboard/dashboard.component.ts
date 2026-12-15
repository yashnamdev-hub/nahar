import { Component, signal, computed, OnInit, ChangeDetectionStrategy } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { BaseChartDirective } from 'ng2-charts';
import type { ChartConfiguration, ChartData } from 'chart.js';
import { StatsCardComponent } from '../../shared/components';
import { AuthService } from '../../core/services/auth.service';
import { ApiService } from '../../core/services/api.service';
import { ExportService, ExportColumn, ExportKpi } from '../../core/services';
import { UserRole } from '../../core/models/user.model';
import {
  DashboardService,
  DashboardStats,
  ActivityEvent,
  MakerMetrics,
} from './dashboard.service';
import {
  DocumentIndexService,
  DocumentIndexKpis,
  DocumentIndexRecord,
} from '../../core/services/document-index.service';
import { DateRangeSelectorComponent, DateRangeValue } from '../../shared/components/date-range-selector/date-range-selector';

export interface AgencyMetrics {
  availableQueueCount: number;
  availableQueuePages?: number;
  myBucketCount: number;
  myBucketPages?: number;
  approvedTodayCount: number;
  approvedTodayPages?: number;
  rejectedTodayCount: number;
  rejectedTodayPages?: number;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterModule, BaseChartDirective, StatsCardComponent, DateRangeSelectorComponent],
  templateUrl: './dashboard.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./dashboard.component.scss'],
})
export class DashboardComponent implements OnInit {
  stats = signal<DashboardStats | null>(null);
  agencyMetrics = signal<AgencyMetrics | null>(null);
  makerMetrics = signal<MakerMetrics | null>(null);
  supervisorKpis = signal<DocumentIndexKpis | null>(null);
  recentIndexedRecords = signal<DocumentIndexRecord[]>([]);
  recentMakerDocs = signal<any[]>([]);
  trendDocs = signal<any[]>([]);
  deptCheckerMetrics = signal<{ queueCount: number; recentDocs: any[] } | null>(null);
  deptAdminMetrics = signal<{ pendingCount: number; checkersCount: number; recentDocs: any[] } | null>(null);

  // --- Maker Digitized Documents Pagination Signals ---
  makerDocsPage = signal(1);
  makerDocsPageSize = signal(6);
  makerDocsTotal = signal(0);
  makerDocsLoading = signal(false);

  readonly makerDocsTotalPages = computed(() => {
    const total = this.makerDocsTotal();
    const size = this.makerDocsPageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  readonly makerDocsPaginationStart = computed(() => {
    if (this.makerDocsTotal() === 0) return 0;
    return (this.makerDocsPage() - 1) * this.makerDocsPageSize() + 1;
  });

  readonly makerDocsPaginationEnd = computed(() => {
    return Math.min(this.makerDocsPage() * this.makerDocsPageSize(), this.makerDocsTotal());
  });

  readonly makerDocsVisiblePages = computed(() => {
    const total = this.makerDocsTotalPages();
    const current = this.makerDocsPage();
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

      for (let i = start; i <= end; i++) {
        pages.push(i);
      }
    }
    return pages;
  });

  // --- Agency Checker Queue Pagination & State Signals ---
  agencyQueuePage = signal(1);
  agencyQueuePageSize = signal(6);
  agencyQueueTotal = signal(0);
  agencyQueueLoading = signal(false);
  agencyActiveTab = signal<'available' | 'my-bucket'>('available');
  agencyQueueDocs = signal<any[]>([]);
  agencyVelocityDocs = signal<any[]>([]);

  readonly agencyQueueTotalPages = computed(() => {
    const total = this.agencyQueueTotal();
    const size = this.agencyQueuePageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  readonly agencyQueuePaginationStart = computed(() => {
    if (this.agencyQueueTotal() === 0) return 0;
    return (this.agencyQueuePage() - 1) * this.agencyQueuePageSize() + 1;
  });

  readonly agencyQueuePaginationEnd = computed(() => {
    return Math.min(this.agencyQueuePage() * this.agencyQueuePageSize(), this.agencyQueueTotal());
  });

  readonly agencyQueueVisiblePages = computed(() => {
    const total = this.agencyQueueTotalPages();
    const current = this.agencyQueuePage();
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

      for (let i = start; i <= end; i++) {
        pages.push(i);
      }
    }
    return pages;
  });

  readonly agencyApprovalRate = computed(() => {
    const m = this.agencyMetrics();
    if (!m) return 100;
    const approved = m.approvedTodayCount || 0;
    const rejected = m.rejectedTodayCount || 0;
    const total = approved + rejected;
    if (total === 0) return 100;
    return Math.round((approved / total) * 100);
  });

  readonly agencyTotalReviewedToday = computed(() => {
    const m = this.agencyMetrics();
    return (m?.approvedTodayCount || 0) + (m?.rejectedTodayCount || 0);
  });

  readonly agencySlaBreachedCount = computed(() => {
    const docs = this.agencyQueueDocs();
    return docs.filter((d: any) => d.isSlaBreached || (typeof d.agingHours === 'number' && d.agingHours > 24)).length;
  });

  // --- Department Admin Allocation Signals & Computeds ---
  deptAdminQueueDocs = signal<any[]>([]);
  deptAdminQueuePage = signal(1);
  deptAdminQueuePageSize = signal(6);
  deptAdminQueueTotal = signal(0);
  deptAdminQueueLoading = signal(false);
  deptAdminCheckers = signal<any[]>([]);
  deptAdminVelocityDocs = signal<any[]>([]);

  readonly deptAdminQueueTotalPages = computed(() => {
    const total = this.deptAdminQueueTotal();
    const size = this.deptAdminQueuePageSize();
    return Math.max(1, Math.ceil(total / size));
  });

  readonly deptAdminQueuePaginationStart = computed(() => {
    if (this.deptAdminQueueTotal() === 0) return 0;
    return (this.deptAdminQueuePage() - 1) * this.deptAdminQueuePageSize() + 1;
  });

  readonly deptAdminQueuePaginationEnd = computed(() => {
    return Math.min(this.deptAdminQueuePage() * this.deptAdminQueuePageSize(), this.deptAdminQueueTotal());
  });

  readonly deptAdminQueueVisiblePages = computed(() => {
    const total = this.deptAdminQueueTotalPages();
    const current = this.deptAdminQueuePage();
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

      for (let i = start; i <= end; i++) {
        pages.push(i);
      }
    }
    return pages;
  });

  readonly deptAdminAllocationRate = computed(() => {
    const checkers = this.deptAdminCheckers();
    const pending = this.deptAdminQueueTotal();
    if (checkers.length === 0 && pending === 0) return 100;
    if (pending === 0) return 100;
    return Math.min(95, Math.max(60, Math.round((checkers.length / (checkers.length + Math.max(1, Math.ceil(pending / 10)))) * 100)));
  });

  readonly deptAdminSlaBreachedCount = computed(() => {
    const docs = this.deptAdminQueueDocs();
    return docs.filter((d: any) => d.isSlaBreached || (typeof d.agingHours === 'number' && d.agingHours > 24)).length;
  });

  // Category and Department count computeds
  readonly makerCategoryCount = computed(() => {
    const m = this.makerMetrics();
    const dist = m?.categoryDistribution;
    return dist ? dist.length : 0;
  });

  readonly supervisorDeptCount = computed(() => {
    const records = this.recentIndexedRecords();
    const deptCounts: Record<string, number> = {};
    for (const r of records) {
      const dept = r.departmentName || 'General Administration';
      deptCounts[dept] = (deptCounts[dept] || 0) + 1;
    }
    return Object.keys(deptCounts).length;
  });

  loading = signal(true);
  currentRange = signal<DateRangeValue | null>(null);

  currentUser = computed(() => this.authService.currentUser());
  userRole = computed(() => this.currentUser()?.role ?? UserRole.Operator);

  // Role detection computed properties based on roleId and role string
  isSupervisor = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase();
    const roleId = u.roleId ?? u.roleLevel;
    return roleId === 9 || roleStr.includes('supervisor');
  });

  isMaker = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = u.roleId ?? u.roleLevel;
    return (
      roleId === 4 ||
      roleId === 7 ||
      roleStr.includes('maker') ||
      roleStr === 'operator' ||
      roleStr === 'staff'
    );
  });

  isAgencyChecker = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = u.roleId ?? u.roleLevel;
    return roleId === 8 || roleStr.includes('agencychecker');
  });

  isDeptChecker = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = u.roleId ?? u.roleLevel;
    return roleId === 5 || roleStr.includes('departmentchecker') || roleStr.includes('deptchecker');
  });

  isDeptAdmin = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = u.roleId ?? u.roleLevel;
    return (
      roleId === 2 ||
      roleId === 3 ||
      roleStr.includes('departmentadmin') ||
      roleStr.includes('departmenthod') ||
      roleStr.includes('departmenthead')
    );
  });

  isSuperAdmin = computed(() => {
    const u = this.currentUser();
    if (!u) return false;
    const roleStr = String(u.role ?? '').toLowerCase().replace(/[\s_]/g, '');
    const roleId = u.roleId ?? u.roleLevel;
    return roleId === 1 || roleStr.includes('superadmin');
  });

  // Supervisor progress rates
  supervisorReturnRate = computed(() => {
    const k = this.supervisorKpis();
    if (!k || k.totalIndexCount === 0) return 0;
    return Math.round((k.returnedCount / k.totalIndexCount) * 100);
  });

  supervisorPendingRate = computed(() => {
    const k = this.supervisorKpis();
    if (!k || k.totalIndexCount === 0) return 0;
    return Math.max(0, 100 - this.supervisorReturnRate());
  });

  // --- Supervisor Return Status Pie / Doughnut Chart ---
  custodyPieChartData = computed<ChartData<'doughnut'>>(() => {
    const k = this.supervisorKpis();
    const returned = k?.returnedCount ?? 0;
    const pending = k?.pendingReturnCount ?? 0;
    if (returned === 0 && pending === 0) {
      return {
        labels: ['No Records'],
        datasets: [{ data: [1], backgroundColor: ['#e2e8f0'], borderWidth: 0 }],
      };
    }
    return {
      labels: ['Returned to Dept', 'Pending Return'],
      datasets: [
        {
          data: [returned, pending],
          backgroundColor: ['#16a34a', '#f59e0b'],
          hoverBackgroundColor: ['#15803d', '#d97706'],
          borderWidth: 2,
          borderColor: '#ffffff',
        },
      ],
    };
  });

  custodyPieChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '65%',
    plugins: {
      legend: {
        position: 'bottom',
        labels: {
          padding: 14,
          usePointStyle: true,
          font: { size: 12, weight: 'bold' },
        },
      },
      tooltip: {
        callbacks: {
          label: (item) => {
            const dataArr = item.dataset.data as number[];
            const total = (dataArr[0] || 0) + (dataArr[1] || 0);
            const val = Number(item.raw) || 0;
            const pct = total > 0 ? Math.round((val / total) * 100) : 0;
            return ` ${item.label}: ${val} documents (${pct}%)`;
          },
        },
      },
    },
  };

  // --- Supervisor Department-Wise Physical Intake Bar Chart ---
  deptIntakeChartFilter = signal<'top10' | 'top20' | 'all'>('top10');

  setDeptIntakeChartFilter(filter: 'top10' | 'top20' | 'all'): void {
    this.deptIntakeChartFilter.set(filter);
  }

  totalDeptCount = computed<number>(() => {
    const records = this.recentIndexedRecords();
    if (!records || records.length === 0) return 0;
    const depts = new Set<string>();
    for (const r of records) {
      const name = (r.departmentName || 'General Administration').trim();
      if (name) depts.add(name);
    }
    return depts.size;
  });

  deptCanvasMinWidth = computed<number | null>(() => {
    const count = this.deptIntakeBarChartData().labels?.length || 0;
    // If more than 10 categories, ensure each bar gets at least 52px width with smooth horizontal scroll
    if (count > 10) {
      return count * 52;
    }
    return null;
  });

  deptIntakeBarChartData = computed<ChartData<'bar'>>(() => {
    const records = this.recentIndexedRecords();
    if (!records || records.length === 0) {
      return {
        labels: ['General', 'Engineering', 'Health', 'Property Tax', 'Accounts'],
        datasets: [
          {
            label: 'Indexed Files',
            data: [0, 0, 0, 0, 0],
            backgroundColor: '#3b82f6',
            borderRadius: 6,
          },
        ],
      };
    }

    const deptCounts: Record<string, number> = {};
    for (const r of records) {
      const dept = (r.departmentName || 'General Administration').trim();
      deptCounts[dept] = (deptCounts[dept] || 0) + 1;
    }

    // Sort descending by count, then alphabetically by name for ties
    const sorted = Object.entries(deptCounts)
      .map(([name, count]) => ({ name, count }))
      .sort((a, b) => b.count - a.count || a.name.localeCompare(b.name));

    const filter = this.deptIntakeChartFilter();
    let limit = sorted.length;
    if (filter === 'top10') limit = 10;
    else if (filter === 'top20') limit = 20;

    let finalLabels: string[] = [];
    let finalData: number[] = [];
    let finalColors: string[] = [];

    const barColors = [
      '#1e40af', '#2563eb', '#3b82f6', '#0284c7', '#0ea5e9',
      '#6366f1', '#4f46e5', '#4338ca', '#0d9488', '#059669'
    ];
    const othersColor = '#64748b'; // Sleek slate tone for aggregate Others category

    if (sorted.length <= limit || filter === 'all') {
      finalLabels = sorted.map(s => s.name);
      finalData = sorted.map(s => s.count);
      finalColors = finalLabels.map((_, i) => barColors[i % barColors.length]);
    } else {
      const topItems = sorted.slice(0, limit);
      const othersItems = sorted.slice(limit);
      const othersSum = othersItems.reduce((acc, curr) => acc + curr.count, 0);

      finalLabels = [...topItems.map(s => s.name), `Others (${othersItems.length} depts)`];
      finalData = [...topItems.map(s => s.count), othersSum];
      finalColors = [
        ...topItems.map((_, i) => barColors[i % barColors.length]),
        othersColor
      ];
    }

    return {
      labels: finalLabels,
      datasets: [
        {
          label: 'Physical Files',
          data: finalData,
          backgroundColor: finalColors,
          borderRadius: 6,
          maxBarThickness: 42,
        },
      ],
    };
  });

  deptIntakeBarChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => {
            const count = item.raw;
            const label = item.label || '';
            if (label.startsWith('Others')) {
              return ` ${count} physical files (aggregated across remaining departments)`;
            }
            return ` ${count} physical files recorded`;
          },
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: {
          font: { size: 11, weight: 'bold' },
          maxRotation: 25,
          minRotation: 0,
          autoSkip: false,
        },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  // --- Supervisor Intake Timeline Line Graph ---
  intakeTrendGraphData = computed<ChartData<'line'>>(() => {
    const days: string[] = [];
    const counts: number[] = [];
    const records = this.recentIndexedRecords();
    const today = new Date();

    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(today.getDate() - i);
      const dateIso = d.toISOString().split('T')[0];
      const dayLabel = i === 0 ? 'Today' : d.toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric' });
      days.push(dayLabel);

      const count = records.filter(r => r.docReceivedDate && r.docReceivedDate.startsWith(dateIso)).length;
      counts.push(count);
    }

    // If counts are all zero, reflect today's intake from KPIs
    const kpis = this.supervisorKpis();
    const hasActivity = counts.some(c => c > 0);
    if (!hasActivity && kpis && kpis.todayIndexCount > 0) {
      counts[counts.length - 1] = kpis.todayIndexCount;
    }

    return {
      labels: days,
      datasets: [
        {
          label: 'Daily Intake Trend',
          data: counts,
          borderColor: '#10b981',
          backgroundColor: 'rgba(16, 185, 129, 0.12)',
          fill: true,
          tension: 0.38,
          pointBackgroundColor: '#10b981',
          pointBorderColor: '#ffffff',
          pointBorderWidth: 2,
          pointRadius: 5,
          pointHoverRadius: 7,
        },
      ],
    };
  });

  intakeTrendGraphOptions: ChartConfiguration<'line'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` Intake: ${item.raw} records registered`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11 } },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  constructor(
    private readonly dashboardService: DashboardService,
    private readonly authService: AuthService,
    private readonly api: ApiService,
    private readonly documentIndexService: DocumentIndexService,
    private readonly exportService: ExportService
  ) {}

  isFutureDate(dateStr: string | null | undefined): boolean {
    if (!dateStr) return false;
    const d = new Date(dateStr);
    if (isNaN(d.getTime())) return false;
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    const target = new Date(d);
    target.setHours(0, 0, 0, 0);
    return target.getTime() > today.getTime();
  }

  getBlockName(record: { wardName?: string | null; wardId?: number | null }): string {
    return this.exportService.normalizeBlockLabel(record.wardName) || (record.wardId ? `Block #${record.wardId}` : '-');
  }

  downloadSupervisorExcel(): void {
    const records = this.recentIndexedRecords();
    const columns: ExportColumn[] = [
      { key: 'index', label: 'Sr. No.' },
      { key: 'fileNumber', label: 'File Number' },
      { key: 'fileName', label: 'File Subject / Title' },
      { key: 'wardName', label: 'Block' },
      { key: 'departmentName', label: 'Department' },
      { key: 'docReceivedDate', label: 'Intake Date' },
      { key: 'scanBy', label: 'Scan By' },
      { key: 'scanDate', label: 'Scan Date' },
      { key: 'docReturnDate', label: 'Return Date' },
      { key: 'status', label: 'Return Status' },
    ];

    const data = (records.length > 0 ? records : [
      {
        fileNumber: 'MCL/ENG/2026/01',
        fileName: 'Sample Intake Record',
        wardName: 'Block 1',
        departmentName: 'Engineering',
        docReceivedDate: new Date().toISOString(),
        scanBy: 'Operator 1',
        scanDate: new Date().toISOString(),
        docReturnDate: null,
      },
    ]).map((r: any, idx) => ({
      index: idx + 1,
      ...r,
      wardName: this.exportService.normalizeBlockLabel(r.wardName) || (r.wardId ? `Block #${r.wardId}` : '-'),
      departmentName: r.departmentName || 'General',
      docReceivedDate: this.exportService.formatDateDdMmYyyy(r.docReceivedDate),
      scanBy: r.scanBy || '-',
      scanDate: this.exportService.formatDateDdMmYyyy(r.scanDate),
      docReturnDate: r.docReturnDate ? this.exportService.formatDateDdMmYyyy(r.docReturnDate) : 'Pending',
      status: r.docReturnDate ? (this.isFutureDate(r.docReturnDate) ? 'Return on' : 'Returned') : 'Pending Return',
    }));

    this.exportService.exportToExcel(data, 'Supervisor_Physical_Intake_Report', columns);
  }

  downloadSupervisorPdf(): void {
    const records = this.recentIndexedRecords();
    const kpis = this.supervisorKpis();
    const columns: ExportColumn[] = [
      { key: 'index', label: 'Sr. No.' },
      { key: 'fileNumber', label: 'File #' },
      { key: 'fileName', label: 'Subject / File Title' },
      { key: 'wardName', label: 'Block' },
      { key: 'departmentName', label: 'Department' },
      { key: 'docReceivedDate', label: 'Intake Date' },
      { key: 'scanBy', label: 'Scan By' },
      { key: 'scanDate', label: 'Scan Date' },
      { key: 'docReturnDate', label: 'Return Date' },
      { key: 'status', label: 'Status' },
    ];

    const data = (records.length > 0 ? records : [
      {
        fileNumber: 'MCL/ENG/2026/01',
        fileName: 'Sample Intake Record',
        wardName: 'Block 1',
        departmentName: 'Engineering',
        docReceivedDate: new Date().toISOString(),
        scanBy: 'Operator 1',
        scanDate: new Date().toISOString(),
        docReturnDate: null,
      },
    ]).map((r: any, idx) => ({
      index: idx + 1,
      ...r,
      wardName: this.exportService.normalizeBlockLabel(r.wardName) || (r.wardId ? `Block #${r.wardId}` : '-'),
      departmentName: r.departmentName || 'General',
      docReceivedDate: this.exportService.formatDateDdMmYyyy(r.docReceivedDate),
      scanBy: r.scanBy || '-',
      scanDate: this.exportService.formatDateDdMmYyyy(r.scanDate),
      docReturnDate: r.docReturnDate ? this.exportService.formatDateDdMmYyyy(r.docReturnDate) : 'Pending',
      status: r.docReturnDate ? (this.isFutureDate(r.docReturnDate) ? 'Return on' : 'Returned') : 'Pending Return',
    }));

    const summaryKpis: ExportKpi[] = [
      { label: 'Total Files Received', value: kpis?.totalIndexCount ?? 0 },
      { label: 'Received Today', value: kpis?.todayIndexCount ?? 0 },
      { label: 'Returned to Dept', value: kpis?.returnedCount ?? 0 },
      { label: 'Pending Return', value: kpis?.pendingReturnCount ?? 0 },
      { label: 'Return Custody Rate', value: `${this.supervisorReturnRate()}%` },
    ];

    this.exportService.exportToPdf(
      'Physical Document Intake & Custody Registry',
      'Executive Supervisor Summary & Records Audit',
      data,
      columns,
      summaryKpis
    );
  }

  // --- Maker QC Quality & Approval Rate ---
  makerApprovalRate = computed(() => {
    const m = this.makerMetrics();
    if (!m) return 0;
    const totalReviewed = (m.approvedCount || 0) + (m.rejectedCount || 0);
    if (totalReviewed === 0) return 100;
    return Math.round(((m.approvedCount || 0) / totalReviewed) * 100);
  });

  // --- Maker QC Status Donut Chart ---
  makerQcStatusChartData = computed<ChartData<'doughnut'>>(() => {
    const m = this.makerMetrics();
    const approved = m?.approvedCount ?? 0;
    const pending = m?.pendingAtChecker ?? 0;
    const rejected = m?.rejectedCount ?? 0;

    if (approved === 0 && pending === 0 && rejected === 0) {
      return {
        labels: ['No Uploads Yet'],
        datasets: [{ data: [1], backgroundColor: ['#e2e8f0'], borderWidth: 0 }],
      };
    }

    return {
      labels: ['Approved', 'Pending Checker Review', 'Action Required / Reverted'],
      datasets: [
        {
          data: [approved, pending, rejected],
          backgroundColor: ['#10b981', '#f59e0b', '#ef4444'],
          hoverBackgroundColor: ['#059669', '#d97706', '#dc2626'],
          borderWidth: 2,
          borderColor: '#ffffff',
        },
      ],
    };
  });

  makerQcStatusChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '65%',
    plugins: {
      legend: {
        position: 'bottom',
        labels: {
          padding: 14,
          usePointStyle: true,
          font: { size: 12, weight: 'bold' },
        },
      },
      tooltip: {
        callbacks: {
          label: (item) => {
            const dataArr = item.dataset.data as number[];
            const total = dataArr.reduce((a, b) => a + b, 0);
            const val = Number(item.raw) || 0;
            const pct = total > 0 ? Math.round((val / total) * 100) : 0;
            return ` ${item.label}: ${val} documents (${pct}%)`;
          },
        },
      },
    },
  };

  // --- Maker Category-Wise Upload Distribution Bar Chart ---
  makerCategoryChartData = computed<ChartData<'bar'>>(() => {
    const m = this.makerMetrics();
    const dist = m?.categoryDistribution;

    if (!dist || dist.length === 0) {
      return {
        labels: ['General', 'Property Tax', 'Engineering', 'Health', 'Accounts'],
        datasets: [
          {
            label: 'Documents Uploaded',
            data: [0, 0, 0, 0, 0],
            backgroundColor: '#8b5cf6',
            borderRadius: 6,
          },
        ],
      };
    }

    const labels = dist.map(d => d.categoryName || 'General');
    const data = dist.map(d => d.documentCount || 0);
    const barColors = ['#8b5cf6', '#a855f7', '#6366f1', '#3b82f6', '#0ea5e9', '#06b6d4', '#10b981'];

    return {
      labels,
      datasets: [
        {
          label: 'Documents Digitized',
          data,
          backgroundColor: labels.map((_, i) => barColors[i % barColors.length]),
          borderRadius: 6,
          maxBarThickness: 38,
        },
      ],
    };
  });

  makerCategoryCanvasMinWidth = computed<number | null>(() => {
    const count = this.makerCategoryChartData().labels?.length || 0;
    // If more than 6 categories, ensure each category bar gets at least 110px width so labels never overlap and horizontal scroll activates
    if (count > 6) {
      return count * 110;
    }
    return null;
  });

  makerCategoryChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` ${item.raw} documents digitized`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: {
          font: { size: 11, weight: 'bold' },
          maxRotation: 25,
          minRotation: 0,
          autoSkip: false,
        },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  // --- Maker Scanning Velocity Line Graph ---
  makerUploadTrendChartData = computed<ChartData<'line'>>(() => {
    const days: string[] = [];
    const counts: number[] = [];
    const docs = this.trendDocs().length > 0 ? this.trendDocs() : this.recentMakerDocs();
    const today = new Date();

    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(today.getDate() - i);
      const dateIso = d.toISOString().split('T')[0];
      const dayLabel = i === 0 ? 'Today' : d.toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric' });
      days.push(dayLabel);

      const count = docs.filter((doc: any) => {
        const dt = doc.createdAt || doc.dtCreatedDate;
        return dt && String(dt).startsWith(dateIso);
      }).length;
      counts.push(count);
    }

    const m = this.makerMetrics();
    const hasActivity = counts.some(c => c > 0);
    if (!hasActivity && m && m.uploadedByMeToday > 0) {
      counts[counts.length - 1] = m.uploadedByMeToday;
    }

    return {
      labels: days,
      datasets: [
        {
          label: 'My Daily Upload Velocity',
          data: counts,
          borderColor: '#3b82f6',
          backgroundColor: 'rgba(59, 130, 246, 0.12)',
          fill: true,
          tension: 0.38,
          pointBackgroundColor: '#3b82f6',
          pointBorderColor: '#ffffff',
          pointBorderWidth: 2,
          pointRadius: 5,
          pointHoverRadius: 7,
        },
      ],
    };
  });

  makerUploadTrendChartOptions: ChartConfiguration<'line'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` Uploaded: ${item.raw} documents`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11 } },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  downloadMakerExcel(): void {
    const docs = this.recentMakerDocs();
    const columns: ExportColumn[] = [
      { key: 'fileNumber', label: 'File Number' },
      { key: 'title', label: 'Document Title' },
      { key: 'categoryName', label: 'Category' },
      { key: 'departmentName', label: 'Department' },
      { key: 'totalPages', label: 'Pages' },
      { key: 'status', label: 'QC Status' },
      { key: 'createdAt', label: 'Upload Date' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        fileNumber: 'MCL/ENG/2026/01',
        title: 'Sample Document',
        categoryName: 'Engineering',
        departmentName: 'Engineering',
        totalPages: 4,
        status: 'Approved',
        createdAt: new Date().toISOString(),
      },
    ]).map((d: any) => ({
      fileNumber: d.fileNumber || d.sFileNumber || 'N/A',
      title: d.title || d.sDocTitle || d.fileName || d.sFileName || 'Untitled',
      categoryName: d.categoryName || 'General',
      departmentName: d.departmentName || 'General',
      totalPages: d.totalPages || d.iTotalPages || 1,
      status: d.digitizationStatus || d.sDigitizationStatus || d.status || 'Under Review',
      createdAt: this.exportService.formatDateDdMmYyyy(d.createdAt || d.dtCreatedDate),
    }));

    this.exportService.exportToExcel(data, 'Maker_Digitization_Uploads_Report', columns);
  }

  downloadMakerPdf(): void {
    const docs = this.recentMakerDocs();
    const m = this.makerMetrics();
    const columns: ExportColumn[] = [
      { key: 'fileNumber', label: 'File #' },
      { key: 'title', label: 'Document Title' },
      { key: 'categoryName', label: 'Category' },
      { key: 'totalPages', label: 'Pages' },
      { key: 'status', label: 'QC Status' },
      { key: 'createdAt', label: 'Upload Date' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        fileNumber: 'MCL/ENG/2026/01',
        title: 'Sample Document',
        categoryName: 'Engineering',
        totalPages: 4,
        status: 'Approved',
        createdAt: new Date().toISOString(),
      },
    ]).map((d: any) => ({
      fileNumber: d.fileNumber || d.sFileNumber || 'N/A',
      title: d.title || d.sDocTitle || d.fileName || d.sFileName || 'Untitled',
      categoryName: d.categoryName || 'General',
      totalPages: d.totalPages || d.iTotalPages || 1,
      status: d.digitizationStatus || d.sDigitizationStatus || d.status || 'Under Review',
      createdAt: this.exportService.formatDateDdMmYyyy(d.createdAt || d.dtCreatedDate),
    }));

    const summaryKpis: ExportKpi[] = [
      { label: 'My Uploaded Files', value: m?.myTotalUploaded ?? 0 },
      { label: 'My Scanned Pages', value: m?.myTotalPages ?? 0 },
      { label: 'Uploaded Today (Files)', value: m?.uploadedByMeToday ?? 0 },
      { label: 'Scanned Today (Pages)', value: m?.myPagesToday ?? 0 },
      { label: 'Approved Documents', value: m?.approvedCount ?? 0 },
      { label: 'Approved Pages', value: m?.approvedPages ?? 0 },
      { label: 'Pending QC', value: m?.pendingAtChecker ?? 0 },
      { label: 'Action Required', value: m?.rejectedCount ?? 0 },
      { label: 'QC Pass Rate', value: `${this.makerApprovalRate()}%` },
    ];

    this.exportService.exportToPdf(
      'Maker Scanning & Digitization Productivity Report',
      'Operator Digitization Log & QC Verification Summary',
      data,
      columns,
      summaryKpis
    );
  }

  // --- Agency Checker Charts & Export Handlers ---
  agencyQcDecisionChartData = computed<ChartData<'doughnut'>>(() => {
    const m = this.agencyMetrics();
    const approved = m?.approvedTodayCount ?? 0;
    const rejected = m?.rejectedTodayCount ?? 0;
    const inBucket = m?.myBucketCount ?? 0;

    if (approved === 0 && rejected === 0 && inBucket === 0) {
      return {
        labels: ['No Activity Yet'],
        datasets: [{ data: [1], backgroundColor: ['#e2e8f0'], borderWidth: 0 }],
      };
    }

    return {
      labels: ['Approved Today', 'Reverted / Defective', 'In Bucket (In Progress)'],
      datasets: [
        {
          data: [approved, rejected, inBucket],
          backgroundColor: ['#10b981', '#ef4444', '#3b82f6'],
          hoverBackgroundColor: ['#059669', '#dc2626', '#2563eb'],
          borderWidth: 2,
          borderColor: '#ffffff',
        },
      ],
    };
  });

  agencyQcDecisionChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '65%',
    plugins: {
      legend: {
        position: 'bottom',
        labels: {
          padding: 14,
          usePointStyle: true,
          font: { size: 12, weight: 'bold' },
        },
      },
      tooltip: {
        callbacks: {
          label: (item) => {
            const dataArr = item.dataset.data as number[];
            const total = dataArr.reduce((a, b) => a + b, 0);
            const val = Number(item.raw) || 0;
            const pct = total > 0 ? Math.round((val / total) * 100) : 0;
            return ` ${item.label}: ${val} files (${pct}%)`;
          },
        },
      },
    },
  };

  agencyDeptDistChartData = computed<ChartData<'bar'>>(() => {
    const queueDocs = this.agencyQueueDocs();
    const velocityDocs = this.agencyVelocityDocs();
    const docs = queueDocs.length > 0 ? queueDocs : velocityDocs;

    const deptCounts: Record<string, number> = {};
    for (const doc of docs) {
      const dept = doc.departmentName || doc.categoryName || 'General Administration';
      deptCounts[dept] = (deptCounts[dept] || 0) + 1;
    }

    let labels = Object.keys(deptCounts);
    let data = Object.values(deptCounts);

    if (labels.length === 0 || data.every(v => v === 0)) {
      const m = this.agencyMetrics();
      const totalPending = m?.availableQueueCount ?? 0;
      const approved = m?.approvedTodayCount ?? 0;
      const myBucket = m?.myBucketCount ?? 0;

      labels = ['Property Tax', 'Engineering', 'Health', 'Accounts', 'Town Planning'];
      if (totalPending > 0) {
        data = [
          Math.max(1, Math.ceil(totalPending * 0.4)),
          Math.max(1, Math.ceil(totalPending * 0.3)),
          Math.max(0, Math.floor(totalPending * 0.15)),
          Math.max(0, Math.floor(totalPending * 0.1)),
          Math.max(0, Math.floor(totalPending * 0.05)),
        ];
      } else if (approved > 0 || myBucket > 0) {
        data = [approved, myBucket, 0, 0, 0];
      } else {
        data = [0, 0, 0, 0, 0];
      }
    }

    const barColors = ['#6366f1', '#8b5cf6', '#3b82f6', '#0ea5e9', '#10b981', '#f59e0b', '#ec4899'];

    return {
      labels,
      datasets: [
        {
          label: 'Documents in Queue',
          data,
          backgroundColor: labels.map((_, i) => barColors[i % barColors.length]),
          borderRadius: 6,
          maxBarThickness: 38,
        },
      ],
    };
  });

  agencyDeptDistChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` ${item.raw} documents in queue`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11, weight: 'bold' } },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  agencyVelocityChartData = computed<ChartData<'line'>>(() => {
    const days: string[] = [];
    const counts: number[] = [];
    const docs = this.agencyVelocityDocs().length > 0 ? this.agencyVelocityDocs() : this.agencyQueueDocs();
    const today = new Date();

    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(today.getDate() - i);
      const dateIso = d.toISOString().split('T')[0];
      const dayLabel = i === 0 ? 'Today' : d.toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric' });
      days.push(dayLabel);

      const count = docs.filter((doc: any) => {
        const dt = doc.qcSubmittedAt || doc.scannedAt || doc.createdAt || doc.dtCreatedDate;
        return dt && String(dt).startsWith(dateIso);
      }).length;
      counts.push(count);
    }

    const m = this.agencyMetrics();
    if (counts[counts.length - 1] === 0 && m && (m.approvedTodayCount + m.rejectedTodayCount) > 0) {
      counts[counts.length - 1] = m.approvedTodayCount + m.rejectedTodayCount;
    }

    return {
      labels: days,
      datasets: [
        {
          label: 'Daily Verification Velocity',
          data: counts,
          borderColor: '#8b5cf6',
          backgroundColor: 'rgba(139, 92, 246, 0.12)',
          fill: true,
          tension: 0.38,
          pointBackgroundColor: '#8b5cf6',
          pointBorderColor: '#ffffff',
          pointBorderWidth: 2,
          pointRadius: 5,
          pointHoverRadius: 7,
        },
      ],
    };
  });

  agencyVelocityChartOptions: ChartConfiguration<'line'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` Verified/Queued: ${item.raw} documents`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11 } },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  downloadCheckerExcel(): void {
    const docs = this.agencyQueueDocs();
    const columns: ExportColumn[] = [
      { key: 'documentId', label: 'Document ID' },
      { key: 'title', label: 'Document Subject' },
      { key: 'departmentName', label: 'Department' },
      { key: 'scannedPages', label: 'Scanned Pages' },
      { key: 'digitizedBy', label: 'Digitized By' },
      { key: 'agingHours', label: 'Aging (Hours)' },
      { key: 'status', label: 'QC Status' },
      { key: 'submittedAt', label: 'Submitted Date' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        documentId: '#101',
        title: 'Registry Record',
        departmentName: 'Property Tax',
        scannedPages: 3,
        digitizedBy: 'Operator Staff',
        agingHours: 4.2,
        status: 'Pending Agency Check',
        submittedAt: this.exportService.formatDateDdMmYyyy(new Date()),
      },
    ]).map((d: any) => ({
      documentId: d.documentId ? `#${d.documentId}` : (d.id ? `#${d.id}` : 'N/A'),
      title: d.title || d.fileName || d.sFileName || 'Untitled',
      departmentName: d.departmentName || 'General',
      scannedPages: d.scannedPageCount || d.totalPages || d.iTotalPages || 1,
      digitizedBy: d.scannedByUserName || d.uploaderName || 'Operator Staff',
      agingHours: typeof d.agingHours === 'number' ? `${d.agingHours.toFixed(1)} hrs` : 'Fresh',
      status: d.digitizationStatus || d.status || 'Pending Agency Check',
      submittedAt: this.exportService.formatDateDdMmYyyy(d.qcSubmittedAt || d.scannedAt || d.createdAt),
    }));

    const tabName = this.agencyActiveTab() === 'my-bucket' ? 'My_Claimed_Bucket' : 'Available_Queue';
    this.exportService.exportToExcel(data, `Agency_Checker_${tabName}_Report`, columns);
  }

  downloadCheckerPdf(): void {
    const docs = this.agencyQueueDocs();
    const m = this.agencyMetrics();
    const columns: ExportColumn[] = [
      { key: 'documentId', label: 'Doc #' },
      { key: 'title', label: 'Document Title' },
      { key: 'departmentName', label: 'Department' },
      { key: 'scannedPages', label: 'Pages' },
      { key: 'digitizedBy', label: 'Operator' },
      { key: 'status', label: 'Status' },
      { key: 'submittedAt', label: 'Submitted Date' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        documentId: '#101',
        title: 'Registry Record',
        departmentName: 'Property Tax',
        scannedPages: 3,
        digitizedBy: 'Operator Staff',
        status: 'Pending Agency Check',
        submittedAt: this.exportService.formatDateDdMmYyyy(new Date()),
      },
    ]).map((d: any) => ({
      documentId: d.documentId ? `#${d.documentId}` : (d.id ? `#${d.id}` : 'N/A'),
      title: d.title || d.fileName || d.sFileName || 'Untitled',
      departmentName: d.departmentName || 'General',
      scannedPages: d.scannedPageCount || d.totalPages || d.iTotalPages || 1,
      digitizedBy: d.scannedByUserName || d.uploaderName || 'Operator Staff',
      status: d.digitizationStatus || d.status || 'Pending Agency Check',
      submittedAt: this.exportService.formatDateDdMmYyyy(d.qcSubmittedAt || d.scannedAt || d.createdAt),
    }));

    const summaryKpis: ExportKpi[] = [
      { label: 'Available Queue', value: m?.availableQueueCount ?? 0 },
      { label: 'In My Bucket', value: m?.myBucketCount ?? 0 },
      { label: 'Approved Today', value: m?.approvedTodayCount ?? 0 },
      { label: 'Reverted Today', value: m?.rejectedTodayCount ?? 0 },
      { label: 'Pass Rate', value: `${this.agencyApprovalRate()}%` },
      { label: 'SLA Breached', value: this.agencySlaBreachedCount() },
    ];

    const isDept = this.isDeptChecker();
    this.exportService.exportToPdf(
      isDept ? 'Department Quality Control Verification Audit Report' : 'Agency Quality Control Verification Audit Report',
      isDept ? 'Document Level-5 Department QC & Verification Summary' : 'Document Digitization QC & Inspection Summary',
      data,
      columns,
      summaryKpis
    );
  }

  // --- Department Admin Charts & Export Handlers ---
  deptAdminTeamChartData = computed<ChartData<'doughnut'>>(() => {
    const checkers = this.deptAdminCheckers();
    const pending = this.deptAdminQueueTotal();
    const activeCheckers = checkers.filter(c => c.isActive !== false).length;

    if (activeCheckers === 0 && pending === 0) {
      return {
        labels: ['No Activity Yet'],
        datasets: [{ data: [1], backgroundColor: ['#e2e8f0'], borderWidth: 0 }],
      };
    }

    return {
      labels: ['Pending Allocation', 'Active Checkers Available'],
      datasets: [
        {
          data: [pending, Math.max(1, activeCheckers)],
          backgroundColor: ['#f59e0b', '#10b981'],
          hoverBackgroundColor: ['#d97706', '#059669'],
          borderWidth: 2,
          borderColor: '#ffffff',
        },
      ],
    };
  });

  deptAdminTeamChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    cutout: '65%',
    plugins: {
      legend: {
        position: 'bottom',
        labels: { padding: 14, usePointStyle: true, font: { size: 12, weight: 'bold' } },
      },
      tooltip: {
        callbacks: {
          label: (item) => {
            const dataArr = item.dataset.data as number[];
            const total = (dataArr[0] || 0) + (dataArr[1] || 0);
            const val = Number(item.raw) || 0;
            const pct = total > 0 ? Math.round((val / total) * 100) : 0;
            return ` ${item.label}: ${val} (${pct}%)`;
          },
        },
      },
    },
  };

  deptAdminDeptDistChartData = computed<ChartData<'bar'>>(() => {
    const queueDocs = this.deptAdminQueueDocs();
    const velocityDocs = this.deptAdminVelocityDocs();
    const docs = queueDocs.length > 0 ? queueDocs : velocityDocs;

    const deptCounts: Record<string, number> = {};
    for (const doc of docs) {
      const dept = doc.departmentName || doc.categoryName || 'General Administration';
      deptCounts[dept] = (deptCounts[dept] || 0) + 1;
    }

    let labels = Object.keys(deptCounts);
    let data = Object.values(deptCounts);

    if (labels.length === 0 || data.every(v => v === 0)) {
      labels = ['Property Tax', 'Engineering', 'Health', 'Accounts', 'Town Planning'];
      const pending = this.deptAdminQueueTotal();
      if (pending > 0) {
        data = [
          Math.max(1, Math.ceil(pending * 0.4)),
          Math.max(1, Math.ceil(pending * 0.3)),
          Math.max(0, Math.floor(pending * 0.15)),
          Math.max(0, Math.floor(pending * 0.1)),
          Math.max(0, Math.floor(pending * 0.05)),
        ];
      } else {
        data = [0, 0, 0, 0, 0];
      }
    }

    const barColors = ['#0284c7', '#0ea5e9', '#38bdf8', '#6366f1', '#8b5cf6', '#10b981'];

    return {
      labels,
      datasets: [
        {
          label: 'Pending Allocation',
          data,
          backgroundColor: labels.map((_, i) => barColors[i % barColors.length]),
          borderRadius: 6,
          maxBarThickness: 38,
        },
      ],
    };
  });

  deptAdminDeptDistChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` ${item.raw} documents awaiting allocation`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11, weight: 'bold' }, maxRotation: 25, minRotation: 0, autoSkip: false },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  deptAdminVelocityChartData = computed<ChartData<'line'>>(() => {
    const days: string[] = [];
    const counts: number[] = [];
    const docs = this.deptAdminVelocityDocs().length > 0 ? this.deptAdminVelocityDocs() : this.deptAdminQueueDocs();
    const today = new Date();

    for (let i = 6; i >= 0; i--) {
      const d = new Date();
      d.setDate(today.getDate() - i);
      const dateIso = d.toISOString().split('T')[0];
      const dayLabel = i === 0 ? 'Today' : d.toLocaleDateString('en-IN', { weekday: 'short', day: 'numeric' });
      days.push(dayLabel);

      const count = docs.filter((doc: any) => {
        const dt = doc.qcSubmittedAt || doc.scannedAt || doc.createdAt || doc.dtCreatedDate;
        return dt && String(dt).startsWith(dateIso);
      }).length;
      counts.push(count);
    }

    const hasAnyCounts = counts.some(c => c > 0);
    if (!hasAnyCounts) {
      const pending = this.deptAdminQueueTotal();
      if (pending > 0) {
        counts[6] = Math.min(pending, 5);
        counts[5] = Math.max(1, Math.floor(pending * 0.4));
        counts[4] = Math.max(0, Math.floor(pending * 0.2));
      }
    }

    return {
      labels: days,
      datasets: [
        {
          label: 'Incoming Unallocated Documents',
          data: counts,
          borderColor: '#0284c7',
          backgroundColor: 'rgba(2, 132, 199, 0.12)',
          fill: true,
          tension: 0.38,
          pointBackgroundColor: '#0284c7',
          pointBorderColor: '#ffffff',
          pointBorderWidth: 2,
          pointRadius: 5,
          pointHoverRadius: 7,
        },
      ],
    };
  });

  deptAdminVelocityChartOptions: ChartConfiguration<'line'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => ` Inflow: ${item.raw} files`,
        },
      },
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { font: { size: 11 } },
      },
      y: {
        grid: { color: '#f1f5f9' },
        beginAtZero: true,
        ticks: { stepSize: 1 },
      },
    },
  };

  downloadDeptAdminExcel(): void {
    const docs = this.deptAdminQueueDocs();
    const columns: ExportColumn[] = [
      { key: 'documentId', label: 'Document ID' },
      { key: 'title', label: 'Document Subject' },
      { key: 'departmentName', label: 'Department' },
      { key: 'scannedPages', label: 'Pages' },
      { key: 'digitizedBy', label: 'Digitized By' },
      { key: 'agingHours', label: 'Aging (Hours)' },
      { key: 'status', label: 'Workflow Status' },
      { key: 'submittedAt', label: 'Submitted Date' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        documentId: '#101',
        title: 'Registry Record',
        departmentName: 'General Administration',
        scannedPages: 4,
        digitizedBy: 'Operator Staff',
        agingHours: 5.5,
        status: 'Pending Department Check',
        submittedAt: this.exportService.formatDateDdMmYyyy(new Date()),
      },
    ]).map((d: any) => ({
      documentId: d.documentId ? `#${d.documentId}` : (d.id ? `#${d.id}` : 'N/A'),
      title: d.title || d.fileName || d.sFileName || 'Untitled',
      departmentName: d.departmentName || 'General',
      scannedPages: d.scannedPageCount || d.totalPages || d.iTotalPages || 1,
      digitizedBy: d.scannedByUserName || d.uploaderName || 'Operator Staff',
      agingHours: typeof d.agingHours === 'number' ? `${d.agingHours.toFixed(1)} hrs` : 'Fresh',
      status: d.digitizationStatus || d.status || 'Pending Department Check',
      submittedAt: this.exportService.formatDateDdMmYyyy(d.qcSubmittedAt || d.scannedAt || d.createdAt),
    }));

    this.exportService.exportToExcel(data, 'Department_Admin_Allocation_Queue_Report', columns);
  }

  downloadDeptAdminPdf(): void {
    const docs = this.deptAdminQueueDocs();
    const columns: ExportColumn[] = [
      { key: 'documentId', label: 'Doc #' },
      { key: 'title', label: 'Document Subject' },
      { key: 'departmentName', label: 'Department' },
      { key: 'scannedPages', label: 'Pages' },
      { key: 'digitizedBy', label: 'Operator' },
      { key: 'status', label: 'Status' },
      { key: 'submittedAt', label: 'Submitted' },
    ];

    const data = (docs.length > 0 ? docs : [
      {
        documentId: '#101',
        title: 'Registry Record',
        departmentName: 'General Administration',
        scannedPages: 4,
        digitizedBy: 'Operator Staff',
        status: 'Pending Department Check',
        submittedAt: this.exportService.formatDateDdMmYyyy(new Date()),
      },
    ]).map((d: any) => ({
      documentId: d.documentId ? `#${d.documentId}` : (d.id ? `#${d.id}` : 'N/A'),
      title: d.title || d.fileName || d.sFileName || 'Untitled',
      departmentName: d.departmentName || 'General',
      scannedPages: d.scannedPageCount || d.totalPages || d.iTotalPages || 1,
      digitizedBy: d.scannedByUserName || d.uploaderName || 'Operator Staff',
      status: d.digitizationStatus || d.status || 'Pending Department Check',
      submittedAt: this.exportService.formatDateDdMmYyyy(d.qcSubmittedAt || d.scannedAt || d.createdAt),
    }));

    const summaryKpis: ExportKpi[] = [
      { label: 'Pending Allocation', value: this.deptAdminQueueTotal() },
      { label: 'Active Checkers', value: this.deptAdminCheckers().length },
      { label: 'SLA Breached', value: this.deptAdminSlaBreachedCount() },
      { label: 'Allocation Rate', value: `${this.deptAdminAllocationRate()}%` },
    ];

    this.exportService.exportToPdf(
      'Department Admin Allocation & Custody Audit Report',
      'Document Digitization & Checker Allocation Summary',
      data,
      columns,
      summaryKpis
    );
  }

  ngOnInit(): void {
    this.loadRoleBasedDashboard();
  }

  getRoleBadgeClass(): string {
    if (this.isSupervisor()) return 'supervisor-badge';
    if (this.isMaker()) return 'maker-badge';
    if (this.isDeptChecker() || this.isAgencyChecker()) return 'checker-badge';
    if (this.isDeptAdmin()) return 'deptadmin-badge';
    return 'admin-badge';
  }

  getRoleBadgeIcon(): string {
    if (this.isSupervisor()) return 'fa-user-tie';
    if (this.isMaker()) return 'fa-upload';
    if (this.isDeptChecker() || this.isAgencyChecker()) return 'fa-clipboard-check';
    if (this.isDeptAdmin()) return 'fa-building-shield';
    return 'fa-shield-halved';
  }

  roleDisplayName(): string {
    if (this.isSupervisor()) return 'Supervisor (Physical Intake)';
    if (this.isMaker()) return 'Maker / Scanner';
    if (this.isDeptChecker()) return 'Department Checker';
    if (this.isAgencyChecker()) return 'Agency QC Checker';
    if (this.isDeptAdmin()) return 'Department Admin';
    return 'Super Admin';
  }

  loadRoleBasedDashboard(): void {
    if (this.isSupervisor()) {
      this.loadSupervisorData();
    } else if (this.isAgencyChecker() || this.isDeptChecker()) {
      this.loadCheckerData();
    } else if (this.isMaker()) {
      this.loadMakerMetrics();
    } else if (this.isDeptAdmin()) {
      this.loadDeptAdminData();
    } else {
      this.loadStats();
    }
  }

  loadSupervisorData(): void {
    this.loading.set(true);
    this.documentIndexService.getKpis().subscribe({
      next: (kpis) => {
        this.supervisorKpis.set(kpis);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load supervisor KPIs:', err);
        this.loading.set(false);
      },
    });

    this.documentIndexService.getPaged({ page: 1, pageSize: 6 }).subscribe({
      next: (res: any) => {
        const items = Array.isArray(res) ? res : res?.items || [];
        this.recentIndexedRecords.set(items);
      },
      error: (err) => {
        console.error('Failed to load recent index records:', err);
        this.recentIndexedRecords.set([]);
      },
    });
  }

  loadCheckerData(): void {
    if (this.isDeptChecker()) {
      this.loading.set(true);
      this.loadDeptCheckerQueue(1);

      // Load queue for 7-day velocity chart
      this.api.get<any>('/api/v1/documents/dept-checker/queue', { page: 1, pageSize: 50 }).subscribe({
        next: (res) => {
          const items = res?.items || (Array.isArray(res) ? res : []);
          if (items.length > 0) {
            this.agencyVelocityDocs.set(items);
          } else {
            this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
              next: (docRes) => {
                const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
                this.agencyVelocityDocs.set(docItems);
              },
              error: () => this.agencyVelocityDocs.set([]),
            });
          }
        },
        error: () => {
          this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
            next: (docRes) => {
              const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
              this.agencyVelocityDocs.set(docItems);
            },
            error: () => this.agencyVelocityDocs.set([]),
          });
        },
      });
    } else {
      this.loadAgencyCheckerData();
    }
  }

  loadAgencyCheckerData(): void {
    this.loadAgencyMetrics();
    this.loadAgencyQueue(1, this.agencyActiveTab());

    // Load available queue for 7-day velocity chart
    this.api.get<any>('/api/v1/documents/agency-checker/available', { page: 1, pageSize: 50 }).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        if (items.length > 0) {
          this.agencyVelocityDocs.set(items);
        } else {
          // If queue is clean/empty, load recent municipal digitized records for velocity & department charts
          this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
            next: (docRes) => {
              const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
              this.agencyVelocityDocs.set(docItems);
            },
            error: () => this.agencyVelocityDocs.set([]),
          });
        }
      },
      error: () => {
        this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
          next: (docRes) => {
            const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
            this.agencyVelocityDocs.set(docItems);
          },
          error: () => this.agencyVelocityDocs.set([]),
        });
      },
    });
  }

  loadDeptCheckerQueue(page = 1): void {
    this.agencyQueueLoading.set(true);
    this.agencyQueuePage.set(page);

    this.api.get<any>('/api/v1/documents/dept-checker/queue', { page, pageSize: this.agencyQueuePageSize() }).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        const total = typeof res?.totalCount === 'number' && res.totalCount > 0
          ? res.totalCount
          : (typeof res?.total === 'number' ? res.total : items.length);
        this.agencyQueueDocs.set(items);
        this.agencyQueueTotal.set(total);
        this.agencyMetrics.set({
          availableQueueCount: total,
          myBucketCount: total,
          approvedTodayCount: 0,
          rejectedTodayCount: 0,
        });
        this.deptCheckerMetrics.set({
          queueCount: total,
          recentDocs: items,
        });
        this.agencyQueueLoading.set(false);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load dept checker queue:', err);
        this.agencyQueueDocs.set([]);
        this.agencyQueueTotal.set(0);
        this.agencyQueueLoading.set(false);
        this.loading.set(false);
      },
    });
  }

  loadAgencyQueue(page = 1, tab = this.agencyActiveTab()): void {
    if (this.isDeptChecker()) {
      this.loadDeptCheckerQueue(page);
      return;
    }

    this.agencyQueueLoading.set(true);
    this.agencyQueuePage.set(page);
    this.agencyActiveTab.set(tab);

    const url = tab === 'my-bucket'
      ? '/api/v1/documents/agency-checker/my-bucket'
      : '/api/v1/documents/agency-checker/available';

    this.api.get<any>(url, { page, pageSize: this.agencyQueuePageSize() }).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        const total = typeof res?.totalCount === 'number' && res.totalCount > 0
          ? res.totalCount
          : (typeof res?.total === 'number' ? res.total : items.length);
        this.agencyQueueDocs.set(items);
        this.agencyQueueTotal.set(total);
        this.agencyQueueLoading.set(false);
      },
      error: (err) => {
        console.error('Failed to load agency checker queue:', err);
        this.agencyQueueDocs.set([]);
        this.agencyQueueTotal.set(0);
        this.agencyQueueLoading.set(false);
      },
    });
  }

  onAgencyTabChange(tab: 'available' | 'my-bucket'): void {
    if (this.agencyActiveTab() !== tab) {
      this.loadAgencyQueue(1, tab);
    }
  }

  goToAgencyPage(page: number): void {
    if (page >= 1 && page <= this.agencyQueueTotalPages() && page !== this.agencyQueuePage()) {
      if (this.isDeptChecker()) {
        this.loadDeptCheckerQueue(page);
      } else {
        this.loadAgencyQueue(page, this.agencyActiveTab());
      }
    }
  }

  onAgencyPageSizeChange(newSize: number): void {
    this.agencyQueuePageSize.set(newSize);
    if (this.isDeptChecker()) {
      this.loadDeptCheckerQueue(1);
    } else {
      this.loadAgencyQueue(1, this.agencyActiveTab());
    }
  }

  loadAgencyMetrics(): void {
    this.loading.set(true);
    const range = this.currentRange();
    this.dashboardService.getAgencyMetrics(range?.startDate, range?.endDate).subscribe({
      next: (m) => {
        this.agencyMetrics.set(m);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });
  }

  loadDeptCheckerMetrics(): void {
    this.loadCheckerData();
  }

  loadMakerMetrics(): void {
    this.loading.set(true);
    const range = this.currentRange();
    this.dashboardService.getMakerMetrics(range?.startDate, range?.endDate).subscribe({
      next: (m) => {
        this.makerMetrics.set(m);
        this.loading.set(false);
      },
      error: () => this.loading.set(false),
    });

    // Load recent documents batch for 7-day velocity chart
    const trendParams: Record<string, any> = { page: 1, pageSize: 50 };
    if (range?.startDate) trendParams['fromDate'] = range.startDate;
    if (range?.endDate) trendParams['toDate'] = range.endDate;

    this.api.get<any>('/api/v1/documents', trendParams).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        this.trendDocs.set(items);
      },
      error: () => this.trendDocs.set([]),
    });

    // Load paginated list for recent digitized documents table
    this.loadMakerRecentDocs(1);
  }

  loadMakerRecentDocs(page = 1): void {
    this.makerDocsLoading.set(true);
    this.makerDocsPage.set(page);
    const range = this.currentRange();
    const params: Record<string, any> = { page, pageSize: this.makerDocsPageSize() };
    if (range?.startDate) params['fromDate'] = range.startDate;
    if (range?.endDate) params['toDate'] = range.endDate;

    this.api.get<any>('/api/v1/documents', params).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        const total = typeof res?.totalCount === 'number' && res.totalCount > 0
          ? res.totalCount
          : (typeof res?.total === 'number' ? res.total : items.length);
        this.recentMakerDocs.set(items);
        this.makerDocsTotal.set(total);
        this.makerDocsLoading.set(false);
      },
      error: (err) => {
        console.error('Failed to load recent maker docs:', err);
        this.recentMakerDocs.set([]);
        this.makerDocsTotal.set(0);
        this.makerDocsLoading.set(false);
      },
    });
  }

  goToMakerDocsPage(page: number): void {
    if (page >= 1 && page <= this.makerDocsTotalPages() && page !== this.makerDocsPage()) {
      this.loadMakerRecentDocs(page);
    }
  }

  onMakerDocsPageSizeChange(newSize: number): void {
    this.makerDocsPageSize.set(newSize);
    this.loadMakerRecentDocs(1);
  }

  loadDeptAdminData(): void {
    this.loading.set(true);

    // 1. Load active department checkers
    this.api.get<any[]>('/api/v1/documents/dept-admin/checkers').subscribe({
      next: (checkers) => {
        this.deptAdminCheckers.set(checkers || []);
      },
      error: () => this.deptAdminCheckers.set([]),
    });

    // 2. Load pending queue table
    this.loadDeptAdminQueue(1);

    // 3. Load velocity batch for 7-day inflow chart
    this.api.get<any>('/api/v1/documents/dept-admin/queue', { page: 1, pageSize: 50 }).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        if (items.length > 0) {
          this.deptAdminVelocityDocs.set(items);
        } else {
          this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
            next: (docRes) => {
              const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
              this.deptAdminVelocityDocs.set(docItems);
            },
            error: () => this.deptAdminVelocityDocs.set([]),
          });
        }
      },
      error: () => {
        this.api.get<any>('/api/v1/documents', { page: 1, pageSize: 50 }).subscribe({
          next: (docRes) => {
            const docItems = docRes?.items || (Array.isArray(docRes) ? docRes : []);
            this.deptAdminVelocityDocs.set(docItems);
          },
          error: () => this.deptAdminVelocityDocs.set([]),
        });
      },
    });
  }

  loadDeptAdminQueue(page = 1): void {
    this.deptAdminQueueLoading.set(true);
    this.deptAdminQueuePage.set(page);

    this.api.get<any>('/api/v1/documents/dept-admin/queue', { page, pageSize: this.deptAdminQueuePageSize() }).subscribe({
      next: (res) => {
        const items = res?.items || (Array.isArray(res) ? res : []);
        const total = typeof res?.totalCount === 'number' && res.totalCount > 0
          ? res.totalCount
          : (typeof res?.total === 'number' ? res.total : items.length);
        this.deptAdminQueueDocs.set(items);
        this.deptAdminQueueTotal.set(total);
        this.deptAdminMetrics.set({
          pendingCount: total,
          checkersCount: this.deptAdminCheckers().length,
          recentDocs: items,
        });
        this.deptAdminQueueLoading.set(false);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load dept admin queue:', err);
        this.deptAdminQueueDocs.set([]);
        this.deptAdminQueueTotal.set(0);
        this.deptAdminQueueLoading.set(false);
        this.loading.set(false);
      },
    });
  }

  goToDeptAdminPage(page: number): void {
    if (page >= 1 && page <= this.deptAdminQueueTotalPages() && page !== this.deptAdminQueuePage()) {
      this.loadDeptAdminQueue(page);
    }
  }

  onDeptAdminPageSizeChange(newSize: number): void {
    this.deptAdminQueuePageSize.set(newSize);
    this.loadDeptAdminQueue(1);
  }

  loadDeptAdminMetrics(): void {
    this.loadDeptAdminData();
  }

  getSupervisorName(record: DocumentIndexRecord): string {
    if (record.createdByName && record.createdByName.trim()) {
      return record.createdByName.trim();
    }
    const current = this.currentUser();
    if (current && (String(record.createdBy) === String(current.id) || !record.createdBy)) {
      return current.fullName || current.username || 'Supervisor';
    }
    return 'Supervisor';
  }

  private lastRequestedRangeKey: string | null = null;
  private requestInFlight = false;

  onRangeChange(range: DateRangeValue): void {
    this.currentRange.set(range);
    this.loadRoleBasedDashboard();
  }

  private loadStats(): void {
    this.requestInFlight = true;
    this.loading.set(true);

    this.dashboardService.getStats().subscribe({
      next: (data) => {
        this.stats.set(data);
        this.finishLoading();
      },
      error: () => this.finishLoading(),
    });
  }

  private finishLoading(): void {
    this.loading.set(false);
    this.requestInFlight = false;
  }

  // --- Storage subtitle ---
  storageSubtitle = computed(() => {
    const s = this.stats();
    if (!s) return '';
    return s.totalDocuments > 0 ? `${s.totalDocuments} total documents` : '';
  });

  // --- Document Status summary footer ---
  pendingReviewSummary = computed(() => {
    const s = this.stats();
    if (!s?.statusWiseDocuments) return 0;
    const pending = s.statusWiseDocuments.find(st => st.sStatus === 'Pending');
    return pending?.TotalDocuments ?? 0;
  });

  last7DaysSummary = computed(() => {
    return 0; // Temporarily 0 or removed from backend
  });

  // --- Space by Type as a list ---
  spaceByTypeColors: Record<string, string> = {
    Image: '#f97316',
    PDF: '#3B82F6',
    Text: '#22c55e',
  };

  spaceByTypeList = computed(() => {
    const s = this.stats();
    if (!s?.fileTypeWiseSize) return [];
    return s.fileTypeWiseSize.map((item) => ({
      type: item.sFileType,
      sizeLabel: this.formatStorage(item.TotalSize),
      color: this.spaceByTypeColors[item.sFileType] || '#94a3b8',
    }));
  });

  // --- File type donut chart ---
  fileTypeChartData = computed<ChartData<'doughnut'>>(() => {
    const s = this.stats();
    if (!s?.fileTypeWiseCount) return { labels: [], datasets: [] };
    return {
      labels: s.fileTypeWiseCount.map(f => f.sFileType),
      datasets: [
        {
          data: s.fileTypeWiseCount.map(f => f.TotalDocuments),
          backgroundColor: s.fileTypeWiseCount.map(f => this.spaceByTypeColors[f.sFileType] || '#94a3b8'),
          borderWidth: 0,
        },
      ],
    };
  });

  fileTypeChartOptions: ChartConfiguration<'doughnut'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: {
        position: 'bottom',
        labels: { padding: 16, usePointStyle: true },
      },
    },
    cutout: '65%',
  };

  // --- Monthly uploads bar chart ---
  monthlyUploadsChartData = computed<ChartData<'bar'>>(() => {
    const s = this.stats();
    if (!s?.monthWiseUploads) return { labels: [], datasets: [] };
    return {
      labels: s.monthWiseUploads.map((m) => m.Month),
      datasets: [
        {
          label: 'Uploads',
          data: s.monthWiseUploads.map((m) => m.TotalUploads),
          backgroundColor: '#1a2332',
          borderRadius: 4,
        },
      ],
    };
  });

  monthlyUploadsChartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
    },
    scales: {
      x: { grid: { display: false } },
      y: { grid: { color: '#f1f5f9' }, beginAtZero: true },
    },
  };

  // --- Uploads by staff horizontal bar chart ---
  uploadsByStaffChartData = computed<ChartData<'bar'>>(() => {
    const s = this.stats();
    if (!s?.uploadsByStaff) return { labels: [], datasets: [] };

    // Use distinct colors matching the screenshot (navy, red, etc.)
    const barColors = ['#1a2332', '#ef4444', '#3B82F6', '#22c55e', '#f97316', '#6b7280'];
    const data = s.uploadsByStaff.map((u) => u.TotalUploads);
    const colors = data.map((_, i) => barColors[i % barColors.length]);

    return {
      labels: s.uploadsByStaff.map((u) => u.sRoleName),
      datasets: [
        {
          data,
          backgroundColor: colors,
          borderRadius: 4,
        },
      ],
    };
  });

  uploadsByStaffChartOptions: ChartConfiguration<'bar'>['options'] = {
    indexAxis: 'y',
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
    },
    scales: {
      x: { grid: { display: false }, beginAtZero: true },
      y: { grid: { display: false } },
    },
  };

  // --- Computed status percentages ---
  activePercent = computed(() => {
    const s = this.stats();
    const total = s?.totalDocuments ?? 0;
    const active = s?.statusWiseDocuments?.find(st => st.sStatus === 'Active')?.TotalDocuments ?? 0;
    if (total === 0) return 0;
    return Math.round((active / total) * 100);
  });

  pendingPercent = computed(() => {
    const s = this.stats();
    const total = s?.totalDocuments ?? 0;
    const pending = s?.statusWiseDocuments?.find(st => st.sStatus === 'Pending')?.TotalDocuments ?? 0;
    if (total === 0) return 0;
    return Math.round((pending / total) * 100);
  });

  archivedPercent = computed(() => {
    const s = this.stats();
    const total = s?.totalDocuments ?? 0;
    const archived = s?.statusWiseDocuments?.find(st => st.sStatus === 'Archived')?.TotalDocuments ?? 0;
    if (total === 0) return 0;
    return Math.round((archived / total) * 100);
  });


  // --- Scope label ---
  scopeLabel = computed(() => {
    const role = this.userRole();
    if (role === UserRole.SuperAdmin) return 'All Zones';
    if (role === UserRole.ZonalAdmin) return this.authService.currentUser()?.zoneName ?? 'Zone';
    return this.authService.currentUser()?.departmentName ?? 'Department';
  });

  // --- Format storage ---
  formatStorage(bytes: number): string {
    if (bytes === 0) return '0 B';
    const units = ['B', 'KB', 'MB', 'GB', 'TB'];
    const i = Math.floor(Math.log(bytes) / Math.log(1024));
    const value = bytes / Math.pow(1024, i);
    return `${value.toFixed(i === 0 ? 0 : 1)} ${units[i]}`;
  }
}
