import { Component, OnInit, HostListener, ElementRef, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { ReportService } from '../../../core/services/report';
import { TenantService } from '../../../core/services/tenant';
import { formatRelativeTime, resolveTenantPlan } from '../../../core/helpers';
import { Tenant } from '../../../models/tenant.model';

export interface ReportTableRow {
  id: string;
  name: string;
  subtitle: string;
  initials: string;
  billing: string;
  lastUsed: string;
  revenue: number;
  revenueFormatted: string;
  status: string;
  statusType: 'success' | 'info' | 'warning';
  isSelected?: boolean;
}

@Component({
  selector: 'app-reports',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './reports.html',
  styleUrl: './reports.css',
})
export class Reports implements OnInit {
  // Top 3 Factual KPI Metrics from real DB
  tenantsTotalRevenue = '$0';
  tenantsTotalRevenueTrends = '$0 Real MRR';
  topPerformingPlan = 'Basic';
  topPerformingPlanTrends = 'Active Tier';

  // Top Page Filter
  selectedTopFilter = 'All Time';
  topFilterOpen = false;
  topFilterOptions = ['All Time', 'Last 30 Days', 'Last 90 Days', 'This Year'];

  // Real Database Table Data
  reportsRows: ReportTableRow[] = [];
  currentPage = 1;

  // View All toggle (limit to 4 rows by default)
  isViewAll = false;
  pageSize = 4;

  isLoading = true;
  exportError = '';
  exportingFormat: 'PDF' | 'Excel' | null = null;

  private readonly planPriceMap: Record<string, number> = {
    'Basic': 15,
    'Pro': 45,
    'Enterprise': 180,
  };

  constructor(
    private reportService: ReportService,
    private tenantService: TenantService,
    private eRef: ElementRef,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.loadReportsData();
  }

  get totalPages(): number {
    if (!this.reportsRows || this.reportsRows.length === 0) {
      return 1;
    }
    return Math.max(1, Math.ceil(this.reportsRows.length / this.pageSize));
  }

  get displayedRows(): ReportTableRow[] {
    if (this.isViewAll) {
      return this.reportsRows;
    }
    const safePage = Math.min(Math.max(1, this.currentPage), this.totalPages);
    const startIndex = (safePage - 1) * this.pageSize;
    return this.reportsRows.slice(startIndex, startIndex + this.pageSize);
  }

  prevPage() {
    if (!this.isViewAll && this.currentPage > 1) {
      this.currentPage--;
      this.cdr.markForCheck();
    }
  }

  nextPage() {
    if (!this.isViewAll && this.currentPage < this.totalPages) {
      this.currentPage++;
      this.cdr.markForCheck();
    }
  }

  goToPage(page: number) {
    if (!this.isViewAll && page >= 1 && page <= this.totalPages) {
      this.currentPage = page;
      this.cdr.markForCheck();
    }
  }

  toggleViewAll() {
    this.isViewAll = !this.isViewAll;
    this.cdr.markForCheck();
  }

  selectTopFilter(option: string, event: Event) {
    event.stopPropagation();
    this.selectedTopFilter = option;
    this.topFilterOpen = false;
    this.currentPage = 1;
    this.loadReportsData();
  }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent) {
    if (!this.eRef.nativeElement.contains(event.target)) {
      this.topFilterOpen = false;
      this.cdr.markForCheck();
    }
  }

  loadReportsData() {
    this.isLoading = true;
    this.currentPage = 1;
    this.cdr.markForCheck();

    this.tenantService.getAll(1, 100).subscribe({
      next: (tenantsRes: any) => {
        const rawTenants = tenantsRes?.data ?? tenantsRes?.Data ?? (Array.isArray(tenantsRes) ? tenantsRes : []);
        const tenants: Tenant[] = (Array.isArray(rawTenants) ? rawTenants : []).map(t => ({
          ...t,
          plan: resolveTenantPlan(t)
        }));

        // 1. Calculate Real MRR from active subscribed organizations
        const realRev = tenants
          .filter((t) => t.isActive !== false && t.status !== 'Suspended')
          .reduce((sum, t) => {
            const explicit = Number(t.monthlyRevenue) || 0;
            if (explicit > 0) return sum + explicit;
            const planName = t.plan || 'Basic';
            return sum + (this.planPriceMap[planName] || 15);
          }, 0);

        this.tenantsTotalRevenue = `$${realRev.toLocaleString()}`;
        this.tenantsTotalRevenueTrends = `+$${realRev.toLocaleString()} Real MRR`;

        // 2. Real Top-Performing Plan calculation
        const planCounts: Record<string, number> = {};
        tenants.forEach((t) => {
          const p = t.plan || 'Basic';
          planCounts[p] = (planCounts[p] || 0) + 1;
        });
        const sortedPlans = Object.entries(planCounts).sort((a, b) => b[1] - a[1]);
        if (sortedPlans.length > 0) {
          this.topPerformingPlan = `${sortedPlans[0][0]} Plan`;
          this.topPerformingPlanTrends = `${sortedPlans[0][1]} Active Orgs`;
        } else {
          this.topPerformingPlan = 'Basic Plan';
          this.topPerformingPlanTrends = 'Active Tier';
        }

        // 3. Table Rows from Real Tenants
        this.reportsRows = tenants.map((t, idx) => {
          const planName = t.plan || 'Basic';
          const revenue = Number(t.monthlyRevenue) > 0 ? Number(t.monthlyRevenue) : (this.planPriceMap[planName] || 15);
          return {
            id: t.id || `tenant-${idx}`,
            name: t.name,
            subtitle: t.domain ? `${t.domain}.saasapp.com` : 'Workspace Active',
            initials: this.getInitials(t.name),
            billing: `${planName} Plan`,
            lastUsed: this.formatRelativeTime(t.createdAt),
            revenue: revenue,
            revenueFormatted: `$${revenue.toLocaleString()}`,
            status: t.isActive !== false ? 'Active' : 'Suspended',
            statusType: t.isActive !== false ? 'success' : 'warning',
            isSelected: false,
          };
        });

        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      },
      error: () => {
        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      },
    });
  }

  getInitials(name: string): string {
    if (!name) return 'TN';
    const words = name.trim().split(/\s+/);
    if (words.length >= 2) {
      return (words[0][0] + words[1][0]).toUpperCase();
    }
    return name.slice(0, 2).toUpperCase();
  }

  formatRelativeTime(dateStr?: string | Date): string {
    return formatRelativeTime(dateStr);
  }

  get pdfExportUrl(): string {
    return this.reportService.getAdminExportUrl('PDF');
  }

  get excelExportUrl(): string {
    return this.reportService.getAdminExportUrl('Excel');
  }

  onExportClick(format: 'PDF' | 'Excel') {
    this.exportingFormat = format;
    setTimeout(() => {
      this.exportingFormat = null;
      this.cdr.markForCheck();
    }, 1500);
  }
}
