import { AfterViewInit, Component, ElementRef, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { SubscriptionPlanService } from '../../core/services/subscription-plan';
import { SettingsService } from '../../core/services/settings';
import { SubscriptionPlan } from '../../models/subscription.model';

interface Feature {
  icon: string;
  title: string;
  text: string;
}

interface RoleCard {
  role: string;
  initials: string;
  summary: string;
  permissions: string[];
}

interface Step {
  icon: string;
  title: string;
  text: string;
}

@Component({
  selector: 'app-landing',
  standalone: true,
  imports: [CommonModule, RouterModule],
  templateUrl: './landing.html',
  styleUrl: './landing.css'
})
export class LandingPage implements OnInit, AfterViewInit, OnDestroy {
  private readonly planService = inject(SubscriptionPlanService);
  private readonly settingsService = inject(SettingsService);
  private readonly host = inject(ElementRef<HTMLElement>);
  private observer?: IntersectionObserver;

  readonly currentYear = new Date().getFullYear();

  // ---- Dynamic state loaded from the API ----
  readonly platformName = signal('Multi-Tenant SaaS Platform');
  readonly supportEmail = signal<string | null>('support@saasplatform.com');
  readonly allowRegistrations = signal(true);
  readonly maintenanceMode = signal(false);

  readonly plans = signal<SubscriptionPlan[]>([]);
  readonly plansLoading = signal(true);
  readonly plansError = signal(false);
  readonly mobileMenuOpen = signal(false);

  /** Active plans sorted by price (cheapest first). */
  readonly activePlans = computed(() =>
    this.plans()
      .filter(p => p.isActive)
      .sort((a, b) => a.price - b.price)
  );

  /** Active showcase tab for the interactive product showcase section */
  readonly activeShowcaseTab = signal<'workspace' | 'projects' | 'tasks' | 'team' | 'reports' | 'settings'>('team');

  setActiveShowcaseTab(tab: 'workspace' | 'projects' | 'tasks' | 'team' | 'reports' | 'settings'): void {
    this.activeShowcaseTab.set(tab);
  }

  /** The middle plan is highlighted as "Most popular". */
  readonly featuredPlanId = computed(() => {
    const list = this.activePlans();
    if (list.length < 2) return list[0]?.id ?? null;
    return list[Math.floor(list.length / 2)]?.id ?? null;
  });

  readonly startingPrice = computed(() => {
    const list = this.activePlans();
    return list.length ? list[0].price : null;
  });

  readonly maxUsersOffered = computed(() => {
    const list = this.activePlans();
    return list.length ? Math.max(...list.map(p => p.maxUsers)) : null;
  });

  // ---- Product Content ----
  readonly features: Feature[] = [
    { icon: 'domain', title: 'Tenant Isolation', text: 'Every repository query is scoped by TenantId extracted from the verified JWT — data is securely partitioned.' },
    { icon: 'admin_panel_settings', title: 'Role-Based Access', text: 'SuperAdmin, TenantAdmin, Manager and Member roles strictly enforced across all API endpoints.' },
    { icon: 'view_kanban', title: 'Projects & Tasks', text: 'Create sprint projects, allocate team members, and track real-time task progression across your organization.' },
    { icon: 'monitoring', title: 'Reports & Exports', text: 'Real-time performance analytics plus one-click streaming exports for native PDF and Excel workbooks.' },
    { icon: 'credit_card', title: 'Plans & Billing', text: 'Subscription tiers with deterministic user seat limits, project caps, and automatic upgrade workflows.' },
    { icon: 'notifications_active', title: 'Notifications & Audit', text: 'Instant in-app alerts with unread counters and an immutable system log tracking sensitive admin events.' }
  ];

  readonly roles: RoleCard[] = [
    { role: 'SuperAdmin', initials: 'SA', summary: 'Runs the whole platform', permissions: ['Manage all tenants', 'Create subscription plans', 'Platform settings', 'Platform-wide reports'] },
    { role: 'TenantAdmin', initials: 'TA', summary: 'Owns a workspace', permissions: ['Invite & manage users', 'Billing & plan changes', 'Workspace branding', 'Export workspace data'] },
    { role: 'Manager', initials: 'MG', summary: 'Leads delivery', permissions: ['Create projects', 'Assign project members', 'Create & update tasks', 'Track team progress'] },
    { role: 'Member', initials: 'MB', summary: 'Gets work done', permissions: ['View assigned projects', 'Update own tasks', 'Receive notifications', 'Manage own profile'] }
  ];

  readonly steps: Step[] = [
    { icon: 'add_business', title: 'Register your workspace', text: 'Pick a plan and create an isolated tenant in under a minute.' },
    { icon: 'group_add', title: 'Invite your team', text: 'Add users and give each one the right role and permissions.' },
    { icon: 'rocket_launch', title: 'Ship and measure', text: 'Run projects, track tasks and export reports for stakeholders.' }
  ];

  ngOnInit(): void {
    this.loadConfig();
    this.loadPlans();
  }

  ngAfterViewInit(): void {
    if (typeof window === 'undefined' || !('IntersectionObserver' in window)) return;
    this.observer = new IntersectionObserver(
      entries => entries.forEach(e => {
        if (e.isIntersecting) {
          e.target.classList.add('is-visible');
          this.observer?.unobserve(e.target);
        }
      }),
      { threshold: 0.12 }
    );
    this.observeReveals();
  }

  ngOnDestroy(): void {
    this.observer?.disconnect();
  }

  loadPlans(): void {
    this.plansLoading.set(true);
    this.plansError.set(false);
    this.planService.getPlans().subscribe({
      next: plans => {
        this.plans.set(plans ?? []);
        this.plansLoading.set(false);
        setTimeout(() => this.observeReveals());
      },
      error: () => {
        this.plansError.set(true);
        this.plansLoading.set(false);
      }
    });
  }

  private loadConfig(): void {
    this.settingsService.getPublicConfig().subscribe({
      next: cfg => {
        if (cfg?.platformName && cfg.platformName !== 'SaaS Platform') {
          this.platformName.set(cfg.platformName);
        }
        this.supportEmail.set(cfg?.supportEmail || 'support@saasplatform.com');
        this.allowRegistrations.set(cfg?.allowRegistrations ?? true);
        this.maintenanceMode.set(!!cfg?.maintenanceMode);
      },
      error: () => { /* keep defaults if offline */ }
    });
  }

  private observeReveals(): void {
    if (!this.observer) return;
    const nodes = (this.host.nativeElement as HTMLElement).querySelectorAll('.reveal:not(.is-visible)');
    nodes.forEach(n => this.observer!.observe(n));
  }

  formatStorage(mb: number): string {
    if (mb >= 1024) {
      const gb = mb / 1024;
      return `${Number.isInteger(gb) ? gb : gb.toFixed(1)} GB`;
    }
    return `${mb} MB`;
  }

  toggleMenu(): void {
    this.mobileMenuOpen.update(v => !v);
  }

  closeMenu(): void {
    this.mobileMenuOpen.set(false);
  }
}
