import { Component, OnInit, OnDestroy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule, Router } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { TenantService } from '../../../core/services/tenant';
import { UserService } from '../../../core/services/user';
import { SystemLogService } from '../../../core/services/system-log';
import { ReportService } from '../../../core/services/report';
import { Tenant } from '../../../models/tenant.model';
import { User } from '../../../models/user.model';
import { SystemLog } from '../../../models/system-log.model';
import { formatRelativeTime, resolveTenantPlan } from '../../../core/helpers';

export interface ActivityFeedItem {
  id: string;
  icon: string;
  iconBg: string;
  iconColor: string;
  title: string;
  subtitle: string;
  timeAgo: string;
  createdAt?: string | Date;
}

export interface TenantTableItem {
  id: string;
  name: string;
  subtitle: string;
  initials: string;
  plan: string;
  registeredDate: string;
  revenue: number;
  status: string;
  isActive: boolean;
}

export interface PlanDistributionItem {
  plan: string;
  count: number;
  percentage: number;
  color: string;
  badgeClass: string;
}

export interface MonthlyGrowthPoint {
  month: string;
  tenantCount: number;
  userCount: number;
  x: number;
  y: number;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class Dashboard implements OnInit, OnDestroy {
  // Core Platform Metrics
  totalTenants = 0;
  totalUsers = 0;
  totalProjects = 0;
  monthlyRevenue = 0;
  activeTenants = 0;
  suspendedTenants = 0;
  avgUsersPerTenant = 0;

  // Filter & Search states
  searchQuery = '';
  isLoading = true;
  lastSyncedAt: Date = new Date();

  // Dynamic Real-Time Activity Feed
  activityFeed: ActivityFeedItem[] = [];
  isRefreshingActivity = false;
  private pollTimer: any = null;

  // Tenant Table Data
  tenantRows: TenantTableItem[] = [];
  rawTenants: Tenant[] = [];

  // Interactive Chart Filter states
  selectedFilterMonth: string | null = null;
  selectedFilterPlan: string | null = null;

  // Subscription Plan Distribution
  planDistribution: PlanDistributionItem[] = [];

  // Monthly Onboarding Growth Timeline
  growthPoints: MonthlyGrowthPoint[] = [];
  growthSvgPath = '';
  growthSvgArea = '';
  chartMonths: string[] = [];
  chartYMax = 10;
  chartY1 = 10;
  chartY2 = 7;
  chartY3 = 5;
  chartY4 = 2;

  // Cache key
  private readonly CACHE_KEY = 'saas_superadmin_dashboard_cache';

  // Standard plan pricing for estimated MRR calculation
  private readonly planPriceMap: Record<string, number> = {
    'Basic': 15,
    'Pro': 45,
    'Enterprise': 180
  };

  constructor(
    private tenantService: TenantService,
    private userService: UserService,
    private systemLogService: SystemLogService,
    private reportService: ReportService,
    private router: Router,
    private cdr: ChangeDetectorRef
  ) {
    this.restoreCachedData();
  }

  get filteredTenantRows(): TenantTableItem[] {
    let rows = this.tenantRows;

    if (this.selectedFilterPlan) {
      rows = rows.filter(t => t.plan.toLowerCase() === this.selectedFilterPlan!.toLowerCase());
    }

    if (this.selectedFilterMonth) {
      rows = rows.filter(t => {
        const raw = this.rawTenants.find(r => r.id === t.id);
        if (!raw?.createdAt) return false;
        const d = new Date(raw.createdAt);
        const m = d.toLocaleString('en-US', { month: 'short' });
        return m.toLowerCase() === this.selectedFilterMonth!.toLowerCase();
      });
    }

    if (!this.searchQuery.trim()) {
      return rows;
    }
    const query = this.searchQuery.toLowerCase().trim();
    return rows.filter(t =>
      t.name.toLowerCase().includes(query) ||
      t.subtitle.toLowerCase().includes(query) ||
      t.plan.toLowerCase().includes(query) ||
      t.status.toLowerCase().includes(query)
    );
  }

  filterByMonth(month: string) {
    if (this.selectedFilterMonth === month) {
      this.selectedFilterMonth = null;
    } else {
      this.selectedFilterMonth = month;
    }
    this.cdr.markForCheck();
  }

  filterByPlan(plan: string) {
    if (this.selectedFilterPlan === plan) {
      this.selectedFilterPlan = null;
    } else {
      this.selectedFilterPlan = plan;
    }
    this.cdr.markForCheck();
  }

  clearChartFilter() {
    this.selectedFilterMonth = null;
    this.selectedFilterPlan = null;
    this.searchQuery = '';
    this.cdr.markForCheck();
  }

  scrollToWorkspaces() {
    if (typeof document !== 'undefined') {
      const el = document.getElementById('workspaces-section');
      if (el) {
        el.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }
    }
  }

  private restoreCachedData() {
    if (typeof window === 'undefined') return;
    try {
      const cachedStr = sessionStorage.getItem(this.CACHE_KEY) || localStorage.getItem(this.CACHE_KEY);
      if (cachedStr) {
        const cached = JSON.parse(cachedStr);
        if (cached && typeof cached === 'object') {
          if (cached.totalTenants !== undefined) this.totalTenants = cached.totalTenants;
          if (cached.totalUsers !== undefined) this.totalUsers = cached.totalUsers;
          if (cached.totalProjects !== undefined) this.totalProjects = cached.totalProjects;
          if (cached.monthlyRevenue !== undefined) this.monthlyRevenue = cached.monthlyRevenue;
          if (cached.activeTenants !== undefined) this.activeTenants = cached.activeTenants;
          if (cached.suspendedTenants !== undefined) this.suspendedTenants = cached.suspendedTenants;
          if (Array.isArray(cached.tenantRows)) this.tenantRows = cached.tenantRows;
          if (Array.isArray(cached.planDistribution)) this.planDistribution = cached.planDistribution;
          if (Array.isArray(cached.activityFeed)) {
            // Re-calculate real-time relative time dynamically from actual timestamp, avoiding stale cached strings
            this.activityFeed = cached.activityFeed.map((item: any) => ({
              ...item,
              timeAgo: item.createdAt ? this.formatRelativeTime(item.createdAt) : (item.timeAgo || 'just now')
            }));
          }
          this.isLoading = false;
        }
      }
    } catch {
      // Fallback cleanly
    }
  }

  private persistCache() {
    if (typeof window === 'undefined') return;
    try {
      const payload = {
        totalTenants: this.totalTenants,
        totalUsers: this.totalUsers,
        totalProjects: this.totalProjects,
        monthlyRevenue: this.monthlyRevenue,
        activeTenants: this.activeTenants,
        suspendedTenants: this.suspendedTenants,
        tenantRows: this.tenantRows,
        planDistribution: this.planDistribution,
        activityFeed: this.activityFeed.map(item => ({
          ...item,
          createdAt: item.createdAt
        }))
      };
      sessionStorage.setItem(this.CACHE_KEY, JSON.stringify(payload));
      localStorage.setItem(this.CACHE_KEY, JSON.stringify(payload));
    } catch {}
  }

  ngOnInit() {
    this.loadDashboardData();
    this.startRealtimePolling();
  }

  ngOnDestroy() {
    if (this.pollTimer) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
  }

  startRealtimePolling() {
    // Poll logs every 15 seconds to ensure live events appear immediately without stale cache
    this.pollTimer = setInterval(() => {
      this.pollRecentActivity();
      this.refreshFeedTimeLabels();
    }, 15000);
  }

  private refreshFeedTimeLabels() {
    if (!this.activityFeed || this.activityFeed.length === 0) return;
    let changed = false;
    for (const item of this.activityFeed) {
      if (item.createdAt) {
        const updated = this.formatRelativeTime(item.createdAt);
        if (item.timeAgo !== updated) {
          item.timeAgo = updated;
          changed = true;
        }
      }
    }
    if (changed) {
      this.cdr.markForCheck();
    }
  }

  pollRecentActivity() {
    this.systemLogService.getLogs(undefined, undefined, undefined, undefined, 1, 10).pipe(
      catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 10 }))
    ).subscribe((logRes) => {
      const rawLogs = (logRes as any)?.data ?? (logRes as any)?.Data ?? (Array.isArray(logRes) ? logRes : []);
      const logs: SystemLog[] = Array.isArray(rawLogs) ? rawLogs : [];
      if (logs.length > 0) {
        this.updateActivityFeedFromLogs(logs);
      }
    });
  }

  refreshActivityFeed() {
    this.isRefreshingActivity = true;
    this.cdr.markForCheck();
    this.systemLogService.getLogs(undefined, undefined, undefined, undefined, 1, 10).pipe(
      catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 10 }))
    ).subscribe((logRes) => {
      const rawLogs = (logRes as any)?.data ?? (logRes as any)?.Data ?? (Array.isArray(logRes) ? logRes : []);
      const logs: SystemLog[] = Array.isArray(rawLogs) ? rawLogs : [];
      this.updateActivityFeedFromLogs(logs);
      this.isRefreshingActivity = false;
      this.lastSyncedAt = new Date();
      this.cdr.markForCheck();
    });
  }

  updateActivityFeedFromLogs(logs: SystemLog[]) {
    if (!logs || logs.length === 0) {
      this.activityFeed = [];
      this.cdr.markForCheck();
      return;
    }

    this.activityFeed = logs.slice(0, 8).map(log => {
      const style = this.getLogStyle(log.action);
      return {
        id: log.id,
        icon: style.icon,
        iconBg: style.bg,
        iconColor: style.color,
        title: this.formatActionTitle(log.action),
        subtitle: log.description || 'Platform activity recorded',
        timeAgo: this.formatRelativeTime(log.createdAt),
        createdAt: log.createdAt
      };
    });
    this.cdr.markForCheck();
  }

  loadDashboardData() {
    this.isLoading = true;

    forkJoin({
      tenantRes: this.tenantService.getAll(1, 100).pipe(
        catchError((err) => {
          console.error('Failed to load tenants:', err);
          return of({ data: [], totalCount: 0, page: 1, pageSize: 100 });
        })
      ),
      userRes: this.userService.getUsers(1, 100).pipe(
        catchError((err) => {
          console.error('Failed to load users:', err);
          return of({ data: [], totalCount: 0, page: 1, pageSize: 100 });
        })
      ),
      logRes: this.systemLogService.getLogs(undefined, undefined, undefined, undefined, 1, 10).pipe(
        catchError((err) => {
          console.error('Failed to load logs:', err);
          return of({ data: [], totalCount: 0, page: 1, pageSize: 10 });
        })
      ),
      adminDashRes: this.reportService.getAdminDashboard().pipe(
        catchError((err) => {
          console.error('Failed to load admin dashboard stats:', err);
          return of(null);
        })
      )
    }).subscribe({
      next: ({ tenantRes, userRes, logRes, adminDashRes }) => {
        try {
          const rawList: any[] = Array.isArray(tenantRes?.data) ? tenantRes.data : [];
          const tenants: Tenant[] = rawList.map(t => ({
            ...t,
            plan: resolveTenantPlan(t)
          }));
          this.rawTenants = tenants;
          const rawUsers: any = (userRes as any)?.data ?? userRes;
          const users: User[] = Array.isArray(rawUsers) ? rawUsers : [];
          const logs: SystemLog[] = Array.isArray(logRes?.data) ? logRes.data : [];

          // 1. Accurate KPI Metrics
          this.totalTenants = tenantRes?.totalCount > 0 ? tenantRes.totalCount : tenants.length;
          this.totalUsers = userRes?.totalCount > 0 ? userRes.totalCount : users.length;
          
          this.activeTenants = tenants.filter(t => t.isActive !== false && t.status !== 'Suspended').length;
          this.suspendedTenants = Math.max(0, this.totalTenants - this.activeTenants);

          // Projects Count: Real sum of projects across all organizations from backend
          const projectsCount = adminDashRes?.totalProjects ?? adminDashRes?.TotalProjects;
          if (projectsCount !== undefined && projectsCount !== null) {
            this.totalProjects = Number(projectsCount);
          } else {
            this.totalProjects = tenants.reduce((sum, t) => sum + (Number(t.projectsCount) || 0), 0);
          }

          // Average users per tenant
          this.avgUsersPerTenant = this.totalTenants > 0 ? Math.round((this.totalUsers / this.totalTenants) * 10) / 10 : 0;

          // Monthly Revenue: dynamic calculation strictly from active tenants and their plan tier
          this.monthlyRevenue = tenants
            .filter(t => t.isActive !== false && t.status !== 'Suspended')
            .reduce((sum, t) => {
              const explicitRev = Number(t.monthlyRevenue);
              if (explicitRev > 0) return sum + explicitRev;
              const planPrice = this.planPriceMap[t.plan || 'Basic'] || 15;
              return sum + planPrice;
            }, 0);

          // 2. Dynamic Plan Distribution (Basic, Pro, Enterprise)
          this.calculatePlanDistribution(tenants);

          // 3. Dynamic Monthly Onboarding Growth Chart
          this.calculateGrowthTimeline(tenants, users);

          // 4. Dynamic Tenant Management Table
          if (tenants.length > 0) {
            this.tenantRows = tenants.map((t, idx) => {
              const planName = t.plan || 'Basic';
              const revenue = Number(t.monthlyRevenue) > 0 ? Number(t.monthlyRevenue) : (this.planPriceMap[planName] || 15);
              let cleanDomain = t.domain || 'workspace';
              if (cleanDomain.includes('.saasapp.com')) {
                // already formatted
              } else if (!cleanDomain.includes('.')) {
                cleanDomain = `${cleanDomain}.saasapp.com`;
              }
              const isActive = t.isActive !== false && t.status !== 'Suspended';
              return {
                id: t.id || `${idx + 1}`,
                name: t.name,
                subtitle: cleanDomain,
                initials: this.getInitials(t.name),
                plan: planName,
                registeredDate: t.createdAt ? this.formatRelativeTime(t.createdAt) : 'Recently',
                revenue: revenue,
                status: isActive ? 'Active' : 'Suspended',
                isActive: isActive
              };
            });
          }

          // 5. Activity Feed from System Logs
          if (logs.length > 0) {
            this.updateActivityFeedFromLogs(logs);
          }

          this.lastSyncedAt = new Date();
          this.persistCache();
        } catch (e) {
          console.error('Error processing dashboard data:', e);
        } finally {
          this.isLoading = false;
          this.cdr.markForCheck();
        }
      },
      error: () => {
        this.isLoading = false;
        this.cdr.markForCheck();
      }
    });
  }

  private calculatePlanDistribution(tenants: Tenant[]) {
    const total = tenants.length;
    if (total === 0) {
      this.planDistribution = [];
      return;
    }

    const counts: Record<string, number> = { 'Enterprise': 0, 'Pro': 0, 'Basic': 0 };
    tenants.forEach(t => {
      const p = t.plan || 'Basic';
      if (counts[p] !== undefined) {
        counts[p]++;
      } else {
        counts['Basic']++;
      }
    });

    this.planDistribution = [
      {
        plan: 'Enterprise',
        count: counts['Enterprise'],
        percentage: Math.round((counts['Enterprise'] / total) * 100),
        color: '#6366F1',
        badgeClass: 'badge-enterprise'
      },
      {
        plan: 'Pro',
        count: counts['Pro'],
        percentage: Math.round((counts['Pro'] / total) * 100),
        color: '#3B82F6',
        badgeClass: 'badge-pro'
      },
      {
        plan: 'Basic',
        count: counts['Basic'],
        percentage: Math.round((counts['Basic'] / total) * 100),
        color: '#94A3B8',
        badgeClass: 'badge-basic'
      }
    ];
  }

  private calculateGrowthTimeline(tenants: Tenant[], users: User[]) {
    const now = new Date();
    const months: { label: string; year: number; monthIdx: number }[] = [];
    for (let i = 5; i >= 0; i--) {
      const d = new Date(now.getFullYear(), now.getMonth() - i, 1);
      months.push({
        label: d.toLocaleString('en-US', { month: 'short' }),
        year: d.getFullYear(),
        monthIdx: d.getMonth()
      });
    }

    this.chartMonths = months.map(m => m.label);

    const dataPoints = months.map(m => {
      const tenantCount = tenants.filter(t => {
        if (!t.createdAt) return false;
        const d = new Date(t.createdAt);
        return d.getFullYear() === m.year && d.getMonth() === m.monthIdx;
      }).length;

      const userCount = users.filter(u => {
        if (!u.createdAt) return false;
        const d = new Date(u.createdAt);
        return d.getFullYear() === m.year && d.getMonth() === m.monthIdx;
      }).length;

      return {
        month: m.label,
        tenantCount,
        userCount
      };
    });

    const maxVal = Math.max(5, ...dataPoints.map(p => Math.max(p.tenantCount, p.userCount)));
    const ceiling = Math.ceil(maxVal / 5) * 5;
    this.chartYMax = ceiling;
    this.chartY1 = ceiling;
    this.chartY2 = Math.round(ceiling * 0.75);
    this.chartY3 = Math.round(ceiling * 0.5);
    this.chartY4 = Math.round(ceiling * 0.25);

    // Build SVG coordinates
    const startX = 45;
    const endX = 520;
    const stepX = (endX - startX) / (dataPoints.length - 1 || 1);
    const topY = 25;
    const bottomY = 190;
    const heightRange = bottomY - topY;

    this.growthPoints = dataPoints.map((dp, idx) => {
      const x = Math.round(startX + idx * stepX);
      const ratio = ceiling > 0 ? dp.tenantCount / ceiling : 0;
      const y = Math.round(bottomY - ratio * heightRange);
      return {
        month: dp.month,
        tenantCount: dp.tenantCount,
        userCount: dp.userCount,
        x,
        y
      };
    });

    // Generate smooth SVG path
    if (this.growthPoints.length > 0) {
      let path = `M ${this.growthPoints[0].x} ${this.growthPoints[0].y}`;
      for (let i = 1; i < this.growthPoints.length; i++) {
        const prev = this.growthPoints[i - 1];
        const curr = this.growthPoints[i];
        const cX1 = prev.x + (curr.x - prev.x) / 2;
        const cX2 = cX1;
        path += ` C ${cX1} ${prev.y}, ${cX2} ${curr.y}, ${curr.x} ${curr.y}`;
      }
      this.growthSvgPath = path;
      this.growthSvgArea = `${path} L ${this.growthPoints[this.growthPoints.length - 1].x} ${bottomY} L ${this.growthPoints[0].x} ${bottomY} Z`;
    }
  }

  navigateToTenants() {
    this.router.navigate(['/admin/tenants']);
  }

  navigateToUsers() {
    this.router.navigate(['/admin/users']);
  }

  navigateToLogs() {
    this.router.navigate(['/admin/system-logs']);
  }

  formatRelativeTime(dateStr?: string | Date): string {
    return formatRelativeTime(dateStr);
  }

  getLogStyle(action?: string): { icon: string; bg: string; color: string } {
    if (!action) return { icon: 'notifications', bg: 'rgba(59, 130, 246, 0.12)', color: '#3B82F6' };
    const act = action.toUpperCase();
    if (act.includes('LOGIN_SUCCESS') || act.includes('AUTHENTICATED')) {
      return { icon: 'login', bg: 'rgba(16, 185, 129, 0.12)', color: '#10B981' };
    }
    if (act.includes('LOGIN_FAIL') || act.includes('LOCKOUT') || act.includes('BLOCKED')) {
      return { icon: 'gpp_bad', bg: 'rgba(239, 68, 68, 0.12)', color: '#EF4444' };
    }
    if (act.includes('LOGOUT')) {
      return { icon: 'logout', bg: 'rgba(100, 116, 139, 0.12)', color: '#94A3B8' };
    }
    if (act.includes('TENANT_CREATED') || act.includes('TENANT')) {
      return { icon: 'corporate_fare', bg: 'rgba(37, 99, 235, 0.12)', color: '#2563EB' };
    }
    if (act.includes('USER_REGISTERED') || act.includes('USER_CREATED') || act.includes('USER_INVITED')) {
      return { icon: 'person_add', bg: 'rgba(79, 70, 229, 0.12)', color: '#6366F1' };
    }
    if (act.includes('PLAN') || act.includes('SUBSCRIPTION')) {
      return { icon: 'upgrade', bg: 'rgba(217, 119, 6, 0.12)', color: '#D97706' };
    }
    if (act.includes('PROJECT')) {
      return { icon: 'folder', bg: 'rgba(14, 165, 233, 0.12)', color: '#0EA5E9' };
    }
    if (act.includes('TASK')) {
      return { icon: 'task_alt', bg: 'rgba(20, 184, 166, 0.12)', color: '#14B8A6' };
    }
    if (act.includes('PAYMENT') || act.includes('BILLING')) {
      return { icon: 'payments', bg: 'rgba(34, 197, 94, 0.12)', color: '#22C55E' };
    }
    if (act.includes('SETTINGS')) {
      return { icon: 'settings', bg: 'rgba(100, 116, 139, 0.12)', color: '#64748B' };
    }
    if (act.includes('PASSWORD') || act.includes('SECURITY')) {
      return { icon: 'lock_reset', bg: 'rgba(168, 85, 247, 0.12)', color: '#A855F7' };
    }
    return { icon: 'bolt', bg: 'rgba(59, 130, 246, 0.12)', color: '#3B82F6' };
  }

  formatActionTitle(action?: string): string {
    if (!action) return 'System Event';
    return action
      .toLowerCase()
      .split('_')
      .map(w => w.charAt(0).toUpperCase() + w.slice(1))
      .join(' ');
  }

  private getInitials(name: string): string {
    if (!name) return 'TN';
    const parts = name.trim().split(/\s+/);
    if (parts.length === 1) return parts[0].substring(0, 2).toUpperCase();
    return (parts[0][0] + parts[1][0]).toUpperCase();
  }
}
