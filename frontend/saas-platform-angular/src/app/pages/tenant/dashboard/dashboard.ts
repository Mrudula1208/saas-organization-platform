import { Component, OnInit, OnDestroy, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule, Router } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ProjectService } from '../../../core/services/project';
import { UserService } from '../../../core/services/user';
import { SystemLogService } from '../../../core/services/system-log';
import { BillingService } from '../../../core/services/billing';
import { TenantService } from '../../../core/services/tenant';
import { NotificationService } from '../../../core/services/notification';
import { Auth } from '../../../core/services/auth';
import { Project } from '../../../models/project.model';
import { TaskItem } from '../../../models/task.model';
import { CurrentPlan } from '../../../models/payment.model';
import { SystemLog } from '../../../models/system-log.model';
import { AppNotification } from '../../../models/notification.model';
import { formatRelativeTime, formatDisplayDate, isDateSet } from '../../../core/helpers';

export interface ActivityFeedItem {
  id: string;
  icon: string;
  iconColor: string;
  iconBg: string;
  title: string;
  subtitle: string;
  timeAgo: string;
}

export interface ProjectTableRow {
  id: string;
  name: string;
  priority: string;
  status: string;
  progressPercent: number;
  completedTasks: number;
  totalTasks: number;
  startDate: string;
}

export interface TeamWorkloadItem {
  userName: string;
  activeTasks: number;
  completedTasks: number;
  totalTasks: number;
}

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './dashboard.html',
  styleUrl: './dashboard.css',
})
export class Dashboard implements OnInit, OnDestroy {
  formatDisplayDate = formatDisplayDate;
  // Organization details
  tenantName = 'My Organization';
  isLoading = true;
  lastSyncedAt = new Date();

  // Role checks
  get currentUserId(): string | null {
    return this.auth.currentUser()?.id || null;
  }

  get userRole(): string {
    return this.auth.currentUser()?.role || 'Member';
  }

  get isTenantAdmin(): boolean {
    return this.userRole === 'TenantAdmin' || this.userRole === 'SuperAdmin';
  }

  get isManager(): boolean {
    return this.userRole === 'Manager';
  }

  get isMember(): boolean {
    return this.userRole === 'Member';
  }

  get roleBadgeLabel(): string {
    if (this.isTenantAdmin) return 'Organization Admin';
    if (this.isManager) return 'Project Manager';
    return 'Team Member';
  }

  // TenantAdmin Metrics
  totalUsers = 0;
  totalProjects = 0;
  totalActiveTasks = 0;
  totalCompletedTasks = 0;
  totalOverdueTasks = 0;
  workspaceCompletionRate = 0;
  currentPlan: CurrentPlan | null = null;
  workspaceProjects: ProjectTableRow[] = [];

  // Manager Metrics
  managedProjectsCount = 0;
  managerActiveTasks = 0;
  managerCompletedTasks = 0;
  managerOverdueTasks = 0;
  managedProjects: ProjectTableRow[] = [];
  teamWorkload: TeamWorkloadItem[] = [];
  upcomingDeadlines: TaskItem[] = [];

  // Member Metrics
  myTotalTasks = 0;
  myInProgressTasks = 0;
  myCompletedTasks = 0;
  myOverdueTasks = 0;
  myCompletionRate = 0;
  myAssignedTasks: TaskItem[] = [];
  myUpcomingDeadlines: TaskItem[] = [];

  // Shared recent activity & notifications
  recentActivities: ActivityFeedItem[] = [];
  isRefreshingFeed = false;
  private pollTimer: any = null;

  constructor(
    private projectService: ProjectService,
    private userService: UserService,
    private systemLogService: SystemLogService,
    private billingService: BillingService,
    private tenantService: TenantService,
    private notifService: NotificationService,
    public auth: Auth,
    private router: Router,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.loadDashboardData();
    this.startActivityPolling();
  }

  ngOnDestroy() {
    if (this.pollTimer) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
  }

  // Load all dashboard data from API services
  loadDashboardData() {
    this.isLoading = true;
    this.cdr.markForCheck();

    const isTenantAdmin = this.isTenantAdmin;
    const isMember = this.isMember;

    forkJoin({
      settings: this.tenantService.getSettings().pipe(catchError(() => of(null))),
      plan: isTenantAdmin ? this.billingService.getCurrentPlan().pipe(catchError(() => of(null))) : of(null),
      projectsRes: this.projectService.getProjects(1, 100).pipe(catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 100 }))),
      tasksRes: this.projectService.getTasks(1, 200).pipe(catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 200 }))),
      usersRes: !isMember ? this.userService.getUsers(1, 100).pipe(catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 100 } as any))) : of({ data: [], totalCount: 0, page: 1, pageSize: 100 } as any),
      logsRes: isTenantAdmin ? this.systemLogService.getLogs('', '', '', '', 1, 10).pipe(catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 10 }))) : of({ data: [], totalCount: 0, page: 1, pageSize: 10 }),
      notifsRes: this.notifService.getNotifications().pipe(catchError(() => of([])))
    }).subscribe({
      next: ({ settings, plan, projectsRes, tasksRes, usersRes, logsRes, notifsRes }) => {
        try {
          if (settings && settings.name) {
            this.tenantName = settings.name;
          }

          this.currentPlan = plan;

          const rawProjects: Project[] = Array.isArray(projectsRes?.data) ? projectsRes.data : [];
          const rawTasks: TaskItem[] = Array.isArray(tasksRes?.data) ? tasksRes.data : [];
          const rawUsers: any[] = Array.isArray((usersRes as any)?.data) ? (usersRes as any).data : (Array.isArray(usersRes) ? usersRes : []);
          const rawLogs: SystemLog[] = Array.isArray(logsRes?.data) ? logsRes.data : [];
          const rawNotifs: AppNotification[] = Array.isArray(notifsRes) ? notifsRes : [];

          const currentUserId = this.currentUserId;
          const today = new Date();
          today.setHours(0, 0, 0, 0);

          // Helper to check if task is overdue
          const isTaskOverdue = (task: TaskItem) => {
            if (!task.dueDate) return false;
            if (task.isCompleted || task.status === 'Completed' || task.status === 'Done') return false;
            const due = new Date(task.dueDate);
            due.setHours(0, 0, 0, 0);
            return due < today;
          };

          // 1. Calculations for TenantAdmin
          this.totalUsers = rawUsers.length;
          this.totalProjects = rawProjects.length;
          
          const completedTasksList = rawTasks.filter(t => t.isCompleted || t.status === 'Completed' || t.status === 'Done');
          const activeTasksList = rawTasks.filter(t => !t.isCompleted && t.status !== 'Completed' && t.status !== 'Done');
          const overdueTasksList = rawTasks.filter(isTaskOverdue);

          this.totalCompletedTasks = completedTasksList.length;
          this.totalActiveTasks = activeTasksList.length;
          this.totalOverdueTasks = overdueTasksList.length;

          if (rawTasks.length > 0) {
            this.workspaceCompletionRate = Math.round((this.totalCompletedTasks / rawTasks.length) * 100);
          } else {
            this.workspaceCompletionRate = 0;
          }

          this.workspaceProjects = this.mapProjectsToTable(rawProjects, rawTasks);

          // 2. Calculations for Manager
          // Managed projects: where manager is owner or part of project
          const managerProjectsList = this.isManager ? rawProjects : rawProjects;
          const managerProjectIds = new Set(managerProjectsList.map(p => p.id));
          const managerTasks = rawTasks.filter(t => managerProjectIds.has(t.projectId));

          this.managedProjectsCount = this.isManager ? managerProjectsList.length : rawProjects.length;
          this.managedProjects = this.mapProjectsToTable(managerProjectsList, rawTasks);

          const mgrCompleted = managerTasks.filter(t => t.isCompleted || t.status === 'Completed' || t.status === 'Done');
          const mgrActive = managerTasks.filter(t => !t.isCompleted && t.status !== 'Completed' && t.status !== 'Done');
          const mgrOverdue = managerTasks.filter(isTaskOverdue);

          this.managerActiveTasks = mgrActive.length;
          this.managerCompletedTasks = mgrCompleted.length;
          this.managerOverdueTasks = mgrOverdue.length;

          // Team Workload calculation
          this.teamWorkload = this.calculateTeamWorkload(rawUsers, managerTasks);

          // Upcoming deadlines (next 7 days)
          this.upcomingDeadlines = this.getUpcomingDeadlines(managerTasks);

          // 3. Calculations for Member
          const myTasks = rawTasks.filter(t => t.assignedUserId === currentUserId);
          this.myAssignedTasks = myTasks;
          this.myTotalTasks = myTasks.length;

          const myDone = myTasks.filter(t => t.isCompleted || t.status === 'Completed' || t.status === 'Done');
          const myInProgress = myTasks.filter(t => t.status === 'In Progress');
          const myOverdue = myTasks.filter(isTaskOverdue);

          this.myCompletedTasks = myDone.length;
          this.myInProgressTasks = myInProgress.length;
          this.myOverdueTasks = myOverdue.length;

          if (this.myTotalTasks > 0) {
            this.myCompletionRate = Math.round((this.myCompletedTasks / this.myTotalTasks) * 100);
          } else {
            this.myCompletionRate = 0;
          }

          this.myUpcomingDeadlines = this.getUpcomingDeadlines(myTasks);

          // 4. Activity & Notifications
          this.buildActivityFeed(rawLogs, rawNotifs);

          this.lastSyncedAt = new Date();
        } catch (err) {
          console.error('Error processing dashboard data:', err);
        } finally {
          this.isLoading = false;
          this.cdr.markForCheck();
        }
      },
      error: (err) => {
        console.error('Failed to load dashboard data:', err);
        this.isLoading = false;
        this.cdr.markForCheck();
      }
    });
  }

  // Map projects into clean table rows
  private mapProjectsToTable(projects: Project[], tasks: TaskItem[]): ProjectTableRow[] {
    return projects.map(p => {
      const pTasks = tasks.filter(t => t.projectId === p.id);
      const total = pTasks.length;
      const completed = pTasks.filter(t => t.isCompleted || t.status === 'Completed' || t.status === 'Done').length;
      const percent = total > 0 ? Math.round((completed / total) * 100) : (p.progress || 0);

      return {
        id: p.id,
        name: p.name || 'Untitled Project',
        priority: p.priority || 'Medium',
        status: p.status || (percent === 100 ? 'Completed' : 'Active'),
        progressPercent: percent,
        completedTasks: completed,
        totalTasks: total,
        startDate: isDateSet(p.startDate) ? this.formatRelativeTime(p.startDate) : 'Not set'
      };
    });
  }

  // Calculate tasks per team member
  private calculateTeamWorkload(users: any[], tasks: TaskItem[]): TeamWorkloadItem[] {
    const list: TeamWorkloadItem[] = [];

    users.forEach(u => {
      const uName = u.fullName || u.name || u.userName || 'Member';
      const uId = u.id;
      const userTasks = tasks.filter(t => t.assignedUserId === uId);

      if (userTasks.length > 0 || users.length <= 8) {
        const active = userTasks.filter(t => !t.isCompleted && t.status !== 'Completed' && t.status !== 'Done').length;
        const completed = userTasks.filter(t => t.isCompleted || t.status === 'Completed' || t.status === 'Done').length;
        list.push({
          userName: uName,
          activeTasks: active,
          completedTasks: completed,
          totalTasks: userTasks.length
        });
      }
    });

    return list.slice(0, 6);
  }

  // Filter tasks due within the next 7 days
  private getUpcomingDeadlines(tasks: TaskItem[]): TaskItem[] {
    const today = new Date();
    today.setHours(0, 0, 0, 0);

    const sevenDaysLater = new Date();
    sevenDaysLater.setDate(today.getDate() + 7);
    sevenDaysLater.setHours(23, 59, 59, 999);

    return tasks
      .filter(t => {
        if (!t.dueDate) return false;
        if (t.isCompleted || t.status === 'Completed' || t.status === 'Done') return false;
        const due = new Date(t.dueDate);
        return due >= today && due <= sevenDaysLater;
      })
      .sort((a, b) => new Date(a.dueDate).getTime() - new Date(b.dueDate).getTime())
      .slice(0, 5);
  }

  // Build activity feed list
  private buildActivityFeed(logs: SystemLog[], notifs: AppNotification[]) {
    // If Member, prioritize notifications
    if (this.isMember && notifs.length > 0) {
      this.recentActivities = notifs.slice(0, 6).map((n, idx) => ({
        id: `notif-${idx}`,
        icon: 'notifications',
        iconColor: '#3B82F6',
        iconBg: 'rgba(59, 130, 246, 0.12)',
        title: n.message || 'Notification',
        subtitle: 'Workspace alert',
        timeAgo: n.createdAt ? this.formatRelativeTime(n.createdAt) : 'Recently'
      }));
      return;
    }

    if (logs.length === 0) {
      this.recentActivities = [];
      return;
    }

    this.recentActivities = logs.slice(0, 6).map(log => {
      const act = (log.action || '').toUpperCase();
      let icon = 'notifications';
      let iconColor = '#3B82F6';
      let iconBg = 'rgba(59, 130, 246, 0.12)';
      let title = 'Workspace Event';

      if (act.includes('LOGIN')) {
        icon = 'login';
        iconColor = '#10B981';
        iconBg = 'rgba(16, 185, 129, 0.12)';
        title = 'User Logged In';
      } else if (act.includes('PROJECT')) {
        icon = 'folder';
        iconColor = '#6366F1';
        iconBg = 'rgba(99, 102, 241, 0.12)';
        title = 'Project Updated';
      } else if (act.includes('TASK')) {
        icon = 'task_alt';
        iconColor = '#14B8A6';
        iconBg = 'rgba(20, 184, 166, 0.12)';
        title = 'Task Action';
      }

      return {
        id: log.id,
        icon,
        iconColor,
        iconBg,
        title,
        subtitle: log.description || 'Activity recorded',
        timeAgo: this.formatRelativeTime(log.createdAt)
      };
    });
  }

  // Member Quick Action: Toggle task status (Mark Done / In Progress)
  toggleTaskStatus(task: TaskItem) {
    const newStatus = (task.status === 'Completed' || task.isCompleted) ? 'In Progress' : 'Completed';
    this.projectService.updateTaskStatus(task.id, newStatus).subscribe({
      next: () => {
        task.status = newStatus;
        task.isCompleted = (newStatus === 'Completed');
        // Re-calculate counts
        const myDone = this.myAssignedTasks.filter(t => t.isCompleted || t.status === 'Completed');
        this.myCompletedTasks = myDone.length;
        this.myInProgressTasks = this.myAssignedTasks.filter(t => t.status === 'In Progress').length;
        if (this.myTotalTasks > 0) {
          this.myCompletionRate = Math.round((this.myCompletedTasks / this.myTotalTasks) * 100);
        }
        this.cdr.markForCheck();
      },
      error: (err) => {
        console.error('Failed to update task status:', err);
      }
    });
  }

  // Polling for recent logs / notifications every 30 seconds to conserve network bandwidth
  private startActivityPolling() {
    this.pollTimer = setInterval(() => {
      if (this.isMember) {
        this.notifService.getNotifications().pipe(
          catchError(() => of([]))
        ).subscribe(notifs => {
          const rawNotifs: AppNotification[] = Array.isArray(notifs) ? notifs : [];
          if (rawNotifs.length > 0) {
            this.buildActivityFeed([], rawNotifs);
            this.cdr.markForCheck();
          }
        });
      } else {
        this.systemLogService.getLogs('', '', '', '', 1, 10).pipe(
          catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 10 }))
        ).subscribe(res => {
          const rawLogs = (res as any)?.data ?? (res as any)?.Data ?? (Array.isArray(res) ? res : []);
          if (Array.isArray(rawLogs) && rawLogs.length > 0) {
            this.buildActivityFeed(rawLogs, []);
            this.cdr.markForCheck();
          }
        });
      }
    }, 30000);
  }

  refreshActivities() {
    this.isRefreshingFeed = true;
    this.cdr.markForCheck();

    if (this.isMember) {
      this.notifService.getNotifications().pipe(
        catchError(() => of([]))
      ).subscribe(notifs => {
        const rawNotifs: AppNotification[] = Array.isArray(notifs) ? notifs : [];
        this.buildActivityFeed([], rawNotifs);
        this.isRefreshingFeed = false;
        this.lastSyncedAt = new Date();
        this.cdr.markForCheck();
      });
    } else {
      this.systemLogService.getLogs('', '', '', '', 1, 10).pipe(
        catchError(() => of({ data: [], totalCount: 0, page: 1, pageSize: 10 }))
      ).subscribe(res => {
        const rawLogs = (res as any)?.data ?? (res as any)?.Data ?? (Array.isArray(res) ? res : []);
        if (Array.isArray(rawLogs)) {
          this.buildActivityFeed(rawLogs, []);
        }
        this.isRefreshingFeed = false;
        this.lastSyncedAt = new Date();
        this.cdr.markForCheck();
      });
    }
  }

  formatRelativeTime(dateStr?: string | Date): string {
    return formatRelativeTime(dateStr);
  }

  isTaskPastDue(dueDate?: string): boolean {
    if (!dueDate) return false;
    const today = new Date();
    today.setHours(0, 0, 0, 0);
    const due = new Date(dueDate);
    due.setHours(0, 0, 0, 0);
    return due < today;
  }
}
