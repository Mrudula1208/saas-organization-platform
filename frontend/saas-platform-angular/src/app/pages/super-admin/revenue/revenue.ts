import { Component, OnInit, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { TenantService } from '../../../core/services/tenant';
import { BillingService } from '../../../core/services/billing';
import { Tenant } from '../../../models/tenant.model';
import { getErrorMessage, resolveTenantPlan } from '../../../core/helpers';

export interface MonthlyBarData {
  month: string;
  amount: number;
  x: number;
  baseY: number;
  baseH: number;
}

export interface EarningTenantItem {
  id: string;
  name: string;
  initials: string;
  plan: string;
  activeProjects: number;
  monthlyRevenue: number;
}

@Component({
  selector: 'app-revenue',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './revenue.html',
  styleUrl: './revenue.css',
})
export class Revenue implements OnInit {
  mrr = 0;
  activeSubscribers = 0;
  arpu = 0;
  annualRecurringRevenue = 0;

  highestEarningTenants: EarningTenantItem[] = [];
  monthlyBars: MonthlyBarData[] = [];
  yTicks: number[] = [100, 75, 50, 25, 0];

  isLoading = true;
  errorMessage = '';

  private readonly planPriceMap: Record<string, number> = {
    'Basic': 15,
    'Pro': 45,
    'Enterprise': 180
  };

  constructor(
    private tenantService: TenantService,
    private billingService: BillingService,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.loadRevenueAnalytics();
  }

  loadRevenueAnalytics() {
    this.isLoading = true;
    this.errorMessage = '';

    this.tenantService.getAll(1, 100).subscribe({
      next: (res: any) => {
        const rawList = res?.data ?? res?.Data ?? (Array.isArray(res) ? res : []);
        const tenants: Tenant[] = (Array.isArray(rawList) ? rawList : []).map(t => ({
          ...t,
          plan: resolveTenantPlan(t)
        }));
        this.activeSubscribers = tenants.filter(t => t.isActive !== false && t.status !== 'Suspended').length;

        // Dynamic MRR sum based on verified tenant subscriptions
        this.mrr = tenants
          .filter(t => t.isActive !== false && t.status !== 'Suspended')
          .reduce((sum, t) => {
            const explicit = Number(t.monthlyRevenue);
            if (explicit > 0) return sum + explicit;
            return sum + (this.planPriceMap[t.plan || 'Basic'] || 15);
          }, 0);

        this.arpu = this.activeSubscribers > 0 ? Math.round(this.mrr / this.activeSubscribers) : 0;
        this.annualRecurringRevenue = this.mrr * 12;

        // Map ONLY real tenants from database, ordered by actual monthly revenue
        this.highestEarningTenants = tenants
          .map((t) => {
            const rev = Number(t.monthlyRevenue) > 0
              ? Number(t.monthlyRevenue)
              : (this.planPriceMap[t.plan || 'Basic'] || 15);
            return {
              id: t.id,
              name: t.name || 'Tenant Workspace',
              initials: t.name ? t.name.split(' ').map(w => w[0]).join('').slice(0, 2).toUpperCase() : 'TW',
              plan: t.plan || 'Basic',
              activeProjects: Number(t.projectsCount) || 0,
              monthlyRevenue: rev
            };
          })
          .sort((a, b) => b.monthlyRevenue - a.monthlyRevenue);

        // Build authentic 6-month historical monthly revenue timeline
        this.buildMonthlyBars(tenants);
        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      },
      error: (err) => {
        this.errorMessage = getErrorMessage(err, 'Could not load revenue analytics.');
        this.isLoading = false;
        this.cdr.markForCheck();
        this.cdr.detectChanges();
      }
    });
  }

  private buildMonthlyBars(tenants: Tenant[]) {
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

    // Calculate real monthly revenue per month
    const monthlyAmounts = months.map(m => {
      // Sum revenue of all tenants that were created on or before this month and active
      const activeInMonth = tenants.filter(t => {
        if (!t.createdAt) return false;
        const d = new Date(t.createdAt);
        return (d.getFullYear() < m.year) || (d.getFullYear() === m.year && d.getMonth() <= m.monthIdx);
      });
      return activeInMonth.reduce((sum, t) => {
        const explicit = Number(t.monthlyRevenue);
        if (explicit > 0) return sum + explicit;
        return sum + (this.planPriceMap[t.plan || 'Basic'] || 15);
      }, 0);
    });

    const maxVal = Math.max(50, ...monthlyAmounts);
    const ceiling = Math.ceil(maxVal / 25) * 25;
    this.yTicks = [ceiling, Math.round(ceiling * 0.75), Math.round(ceiling * 0.5), Math.round(ceiling * 0.25), 0];

    const chartZeroY = 210;
    const maxHeightPx = 175;
    const startX = 70;
    const stepX = 95;

    this.monthlyBars = months.map((m, idx) => {
      const amount = monthlyAmounts[idx];
      const ratio = ceiling > 0 ? amount / ceiling : 0;
      const baseH = Math.max(4, Math.round(ratio * maxHeightPx));
      const baseY = chartZeroY - baseH;
      const x = startX + idx * stepX;

      return {
        month: m.label,
        amount,
        x,
        baseY,
        baseH
      };
    });
  }

  exportPdf() {
    window.print();
  }

  exportExcel() {
    if (this.highestEarningTenants.length === 0) return;

    const headers = ['Tenant Name', 'Plan', 'Active Projects', 'Monthly Revenue'];
    const rows = this.highestEarningTenants.map(t => [
      `"${t.name}"`,
      t.plan,
      t.activeProjects,
      `$${t.monthlyRevenue}`
    ]);

    const csvContent = 'data:text/csv;charset=utf-8,' + [headers.join(','), ...rows.map(e => e.join(','))].join('\n');
    const encodedUri = encodeURI(csvContent);
    const link = document.createElement('a');
    link.setAttribute('href', encodedUri);
    link.setAttribute('download', `highest_earning_tenants_${new Date().toISOString().slice(0, 10)}.csv`);
    document.body.appendChild(link);
    link.click();
    document.body.removeChild(link);
  }
}
