import { Component, OnInit, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { ReportService } from '../../../core/services/report';
import { ProjectService } from '../../../core/services/project';
import { Auth } from '../../../core/services/auth';
import { triggerServerDownload, formatRelativeTime, isDateSet } from '../../../core/helpers';
import { TenantReportData } from '../../../models/report.model';
import { Project } from '../../../models/project.model';

export interface MonthlyStackedBar {
  month: string;
  complete: number;
  active: number;
  pending: number;
  total: number;
  completePercent: number;
  activePercent: number;
  pendingPercent: number;
}

export interface ReportRow {
  id: string;
  name: string;
  avatarText: string;
  subText: string;
  stating: string;
  lastUsed: string;
  progressPercent: number;
  status: string;
  statusType: 'warning' | 'info' | 'success';
  selected?: boolean;
}

@Component({
  selector: 'app-tenant-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './reports.html',
  styleUrl: './reports.css',
})
export class Reports implements OnInit {
  // Top breadcrumb & filters
  dateRangeStart = '';
  dateRangeEnd = '';
  dateRangeDisplay = 'Last 6 Months (Workspace Delivery)';
  showDatePicker = false;

  selectedProjectId = '';
  projectsList: Project[] = [];

  // Export state
  exportingFormat: 'PDF' | 'Excel' | null = null;
  exportError = '';
  exportSuccessToast = '';
  errorMessage = '';
  isLoading = true;

  // Chart data
  monthlyStackedBars: MonthlyStackedBar[] = [];
  productivityScore = '0.0';
  rawProductivity = 0;
  completionRate = 0;

  // Radial Gauges (Circumference calculation for r = 45 -> c = 282.7, semicircle = 141.4)
  readonly gaugeCircumference = 141.4;

  get productivityStrokeDashoffset(): number {
    const fraction = Math.min(Math.max(this.rawProductivity / 10, 0), 1);
    return this.gaugeCircumference * (1 - fraction);
  }

  get completionStrokeDashoffset(): number {
    const fraction = Math.min(Math.max(this.completionRate / 100, 0), 1);
    return this.gaugeCircumference * (1 - fraction);
  }

  // Reports Table (Loaded dynamically from workspace projects)
  reportsTableData: ReportRow[] = [];

  selectAll = false;
  currentPage = 1;
  totalPages = 1;

  constructor(
    private reportService: ReportService,
    private projectService: ProjectService,
    private auth: Auth,
    private cdr: ChangeDetectorRef
  ) {}

  get roleLabel(): string {
    const role = this.auth.currentUser()?.role;
    if (role === 'Member') return 'Tenant Member';
    if (role === 'Manager') return 'Tenant Manager';
    if (role === 'TenantAdmin') return 'Tenant Admin';
    return role || 'Tenant Admin';
  }

  ngOnInit() {
    this.loadProjects();
    this.loadReport();
  }

  loadProjects() {
    this.projectService.getProjects(1, 50).subscribe({
      next: (res) => {
        this.projectsList = res.data || [];
        if (this.projectsList.length > 0) {
          this.reportsTableData = this.projectsList.map((p) => ({
            id: p.id,
            name: p.name,
            avatarText: (p.name || 'PR').substring(0, 2).toUpperCase(),
            subText: p.priority ? `${p.priority} Priority` : 'Workspace Deliverable',
            stating: p.description ? (p.description.length > 30 ? p.description.slice(0, 30) + '...' : p.description) : 'In Progress',
            lastUsed: isDateSet(p.startDate) ? formatRelativeTime(p.startDate) : 'Not set',
            progressPercent: p.progress || 0,
            status: p.status || 'Active',
            statusType: (p.status === 'Completed' ? 'success' : 'info') as 'success' | 'info',
            selected: false
          }));
        } else {
          this.reportsTableData = [];
        }
        this.cdr.markForCheck();
      },
      error: () => {
        this.reportsTableData = [];
        this.cdr.markForCheck();
      }
    });
  }

  loadReport() {
    this.isLoading = true;
    this.errorMessage = '';
    this.cdr.markForCheck();

    this.reportService.getTenantReport().subscribe({
      next: (data: TenantReportData) => {
        this.buildStackedChart(data);
        this.completionRate = Math.round(data.completionRate || 0);
        const avgTasks = data.avgTasksPerMember || 0;
        this.productivityScore = avgTasks.toFixed(1);
        this.rawProductivity = avgTasks;
        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      },
      error: () => {
        this.buildDefaultStackedChart();
        this.completionRate = 0;
        this.productivityScore = '0.0';
        this.rawProductivity = 0;
        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      }
    });
  }

  private buildStackedChart(data: TenantReportData) {
    const now = new Date();
    const months: { name: string; year: number; month: number }[] = [];
    const monthFormatter = new Intl.DateTimeFormat('en-US', { month: 'short' });

    for (let i = 5; i >= 0; i--) {
      const d = new Date(now.getFullYear(), now.getMonth() - i, 1);
      months.push({
        name: monthFormatter.format(d),
        year: d.getFullYear(),
        month: d.getMonth() + 1
      });
    }

    const createdStats = data?.monthlyTasksCreated || [];
    const completedStats = data?.monthlyTasksCompleted || [];
    const projectStats = data?.monthlyProjects || [];

    let maxFound = 10;
    const computedBars = months.map(({ name, year, month }) => {
      const createdItem = createdStats.find(s => s.year === year && s.month === month);
      const completedItem = completedStats.find(s => s.year === year && s.month === month);
      const projItem = projectStats.find(s => s.year === year && s.month === month);

      const complete = completedItem?.count || 0;
      const active = createdItem?.count || 0;
      const pending = projItem?.count || 0;
      const total = complete + active + pending;

      if (total > maxFound) maxFound = total;

      return {
        month: name,
        complete,
        active,
        pending,
        total
      };
    });

    const scaleMax = Math.max(maxFound, 10);

    this.monthlyStackedBars = computedBars.map(b => ({
      ...b,
      completePercent: Math.round((b.complete / scaleMax) * 100),
      activePercent: Math.round((b.active / scaleMax) * 100),
      pendingPercent: Math.round((b.pending / scaleMax) * 100)
    }));
  }

  private buildDefaultStackedChart() {
    this.buildStackedChart({} as any);
  }

  onProjectFilterChange() {
    if (this.selectedProjectId) {
      const selected = this.projectsList.find(p => p.id === this.selectedProjectId);
      if (selected) {
        this.reportsTableData = [
          {
            id: selected.id,
            name: selected.name,
            avatarText: selected.name.slice(0, 2).toUpperCase(),
            subText: selected.priority ? `${selected.priority} Priority` : 'Workspace Deliverable',
            stating: selected.description ? (selected.description.length > 30 ? selected.description.slice(0, 30) + '...' : selected.description) : 'In Progress',
            lastUsed: isDateSet(selected.startDate) ? formatRelativeTime(selected.startDate) : 'Not set',
            progressPercent: selected.progress || 0,
            status: selected.status || 'Active',
            statusType: (selected.status === 'Completed' ? 'success' : 'info') as 'success' | 'info',
            selected: false
          }
        ];
        this.cdr.markForCheck();
        return;
      }
    }
    this.loadProjects();
  }

  applyDateRange(start: string, end: string) {
    this.dateRangeStart = start;
    this.dateRangeEnd = end;
    const sDate = new Date(start);
    const eDate = new Date(end);
    const options: Intl.DateTimeFormatOptions = { month: 'short', day: 'numeric', year: 'numeric' };
    this.dateRangeDisplay = `${sDate.toLocaleDateString('en-US', options)} → ${eDate.toLocaleDateString('en-US', options)}`;
    this.showDatePicker = false;
  }

  toggleDatePicker() {
    this.showDatePicker = !this.showDatePicker;
  }

  toggleAllSelection() {
    this.selectAll = !this.selectAll;
    this.reportsTableData.forEach(item => item.selected = this.selectAll);
  }

  checkSingleSelection() {
    this.selectAll = this.reportsTableData.length > 0 && this.reportsTableData.every(i => i.selected);
  }

  prevPage() {
    if (this.currentPage > 1) {
      this.currentPage--;
    }
  }

  nextPage() {
    if (this.currentPage < this.totalPages) {
      this.currentPage++;
    }
  }

  get pdfExportUrl(): string {
    return this.reportService.getTenantExportUrl('PDF');
  }

  get excelExportUrl(): string {
    return this.reportService.getTenantExportUrl('Excel');
  }

  onExportClick(format: 'PDF' | 'Excel') {
    const extLabel = format === 'PDF' ? 'PDF report (.pdf)' : 'Excel spreadsheet (.xlsx)';
    this.showExportToast(`Downloading ${extLabel}...`);
  }

  exportReport(format: 'PDF' | 'Excel') {
    if (this.exportingFormat) return;

    this.exportError = '';
    this.exportSuccessToast = '';
    this.exportingFormat = format;

    try {
      const downloadUrl = format === 'PDF' ? this.pdfExportUrl : this.excelExportUrl;
      const fileName = format === 'PDF' ? 'workspace-analytics.pdf' : 'workspace-analytics.xlsx';
      triggerServerDownload(downloadUrl, fileName);
      const extLabel = format === 'PDF' ? 'PDF report (.pdf)' : 'Excel spreadsheet (.xlsx)';
      this.showExportToast(`Downloading ${extLabel}...`);
    } catch {
      this.exportError = `Could not initiate ${format} export. Please try again.`;
    } finally {
      setTimeout(() => {
        this.exportingFormat = null;
        this.cdr.markForCheck();
      }, 1500);
    }
  }

  private showExportToast(msg: string) {
    this.exportSuccessToast = msg;
    setTimeout(() => {
      this.exportSuccessToast = '';
      this.cdr.markForCheck();
    }, 4500);
  }

  private async readExportError(err: any, format: string): Promise<string> {
    const fallback = `Could not generate the ${format} report. Please try again.`;
    try {
      if (err?.error instanceof Blob) {
        const parsed = JSON.parse(await err.error.text());
        if (parsed?.message) return parsed.message;
      }
      if (err?.error?.message) return err.error.message;
    } catch {
      // Ignored
    }
    return fallback;
  }
}