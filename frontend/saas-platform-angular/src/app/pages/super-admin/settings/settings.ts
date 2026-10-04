import { Component, OnInit, ChangeDetectorRef } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterModule } from '@angular/router';
import { SettingsService } from '../../../core/services/settings';
import { SystemLogService } from '../../../core/services/system-log';
import { UserService } from '../../../core/services/user';
import { Auth } from '../../../core/services/auth';
import { getErrorMessage, formatRelativeTime } from '../../../core/helpers';
import { SystemLog } from '../../../models/system-log.model';

export interface ActivityFeedItem {
  id: string;
  icon: string;
  iconColor: string;
  iconBg: string;
  title: string;
  subtitle: string;
  timeAgo: string;
}

export interface AdminTeamMember {
  id: string;
  name: string;
  email: string;
  role: string;
  status: string;
}

@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [CommonModule, FormsModule, RouterModule],
  templateUrl: './settings.html',
  styleUrl: './settings.css',
})
export class Settings implements OnInit {
  // Navigation tab state
  activeTab: 'profile' | 'security' | 'team' | 'notifications' | 'advanced' = 'profile';

  // Tab 1: Profile Form fields
  profileName = 'Super Admin';
  profileEmail = 'email@example.com';
  profileRole = 'Super Admin';
  activeState = true;
  avatarPreview: string | null = null;

  // Tab 2: Security Form fields
  mfaRequired = false;
  sessionTimeout = 30;
  currentPassword = '';
  newPassword = '';
  confirmPassword = '';

  // Tab 3: Team Members
  teamMembers: AdminTeamMember[] = [];

  // Tab 4: Notifications Form fields
  emailAlerts = true;
  auditAlerts = true;
  securityAlerts = true;
  weeklyDigest = false;

  // Tab 5: Advanced Platform Configuration
  platformName = 'SaaS Platform';
  supportEmail = 'support@saas.com';
  allowRegistrations = true;
  maintenanceMode = false;

  // Right Column: Recent Activity Feed
  activityFeed: ActivityFeedItem[] = [];

  // Feedback states
  isLoading = false;
  isSaving = false;
  successMessage = '';
  errorMessage = '';

  constructor(
    private settingsService: SettingsService,
    private systemLogService: SystemLogService,
    private userService: UserService,
    private auth: Auth,
    private cdr: ChangeDetectorRef
  ) {}

  ngOnInit() {
    this.initCurrentUser();
    this.loadSettings();
    this.loadAdminTeam();
    this.loadActivityFeed();
  }

  private initCurrentUser() {
    const user = this.auth.currentUser();
    if (user) {
      if (user.fullName) this.profileName = user.fullName;
      if (user.email) this.profileEmail = user.email;
      if (user.role) this.profileRole = user.role;
    }
  }

  loadSettings() {
    this.isLoading = true;
    this.cdr.markForCheck();
    this.settingsService.getSettings().subscribe({
      next: (res) => {
        if (res.data) {
          this.platformName = res.data.platformName;
          this.supportEmail = res.data.supportEmail;
          this.maintenanceMode = res.data.maintenanceMode;
          this.allowRegistrations = res.data.allowRegistrations;
          this.mfaRequired = res.data.mfaRequired;
          this.sessionTimeout = res.data.sessionTimeout;
        }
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

  loadAdminTeam() {
    this.userService.getUsers(1, 20, '', 'SuperAdmin').subscribe({
      next: (res: any) => {
        const users = Array.isArray(res?.data) ? res.data : (Array.isArray(res?.Data) ? res.Data : []);
        if (users.length > 0) {
          this.teamMembers = users.map((u: any) => ({
            id: u.id || u.Id || '',
            name: u.fullName || u.name || u.FullName || 'Platform Administrator',
            email: u.email || u.Email || '',
            role: u.role || u.Role || 'Super Admin',
            status: u.isActive !== false ? 'Active' : 'Inactive',
          }));
        } else {
          const cur = this.auth.currentUser();
          this.teamMembers = [
            {
              id: cur?.id || '1',
              name: cur?.fullName || 'Super Admin',
              email: cur?.email || 'admin@saasplatform.com',
              role: cur?.role || 'Super Admin',
              status: 'Active',
            },
          ];
        }
        this.cdr.markForCheck();
      },
      error: () => {
        const cur = this.auth.currentUser();
        this.teamMembers = [
          {
            id: cur?.id || '1',
            name: cur?.fullName || 'Super Admin',
            email: cur?.email || 'admin@saasplatform.com',
            role: cur?.role || 'Super Admin',
            status: 'Active',
          },
        ];
        this.cdr.markForCheck();
      },
    });
  }

  loadActivityFeed() {
    this.systemLogService.getLogs(undefined, undefined, undefined, undefined, 1, 8).subscribe({
      next: (res) => {
        const logs: SystemLog[] = Array.isArray(res?.data) ? res.data : [];
        if (logs.length > 0) {
          this.activityFeed = logs.map((log) => ({
            id: log.id,
            icon: this.getFeedIcon(log.action),
            iconColor: '#06B6D4',
            iconBg: 'rgba(6, 182, 212, 0.12)',
            title: this.formatFeedTitle(log.action),
            subtitle: log.description || 'System activity logged',
            timeAgo: this.formatRelativeTime(log.createdAt),
          }));
        } else {
          this.activityFeed = [];
        }
        this.cdr.markForCheck();
      },
      error: () => {
        this.activityFeed = [];
        this.cdr.markForCheck();
      },
    });
  }

  saveProfile() {
    this.successMessage = '';
    this.errorMessage = '';
    this.isSaving = true;

    this.userService.updateProfile(this.profileName, this.avatarPreview || '').subscribe({
      next: (res) => {
        this.isSaving = false;
        this.successMessage = res.message || 'Profile updated successfully!';
        this.auth.currentUser.update((u) => (u ? { ...u, fullName: this.profileName } : null));
        setTimeout(() => (this.successMessage = ''), 4000);
        this.cdr.markForCheck();
      },
      error: (err) => {
        this.isSaving = false;
        this.errorMessage = getErrorMessage(err, 'Failed to update profile.');
        this.cdr.markForCheck();
      },
    });
  }

  saveSecurity() {
    this.successMessage = '';
    this.errorMessage = '';
    this.isSaving = true;

    const updatePlatformSettings = () => {
      const payload = {
        platformName: this.platformName,
        supportEmail: this.supportEmail,
        maintenanceMode: this.maintenanceMode,
        allowRegistrations: this.allowRegistrations,
        mfaRequired: this.mfaRequired,
        sessionTimeout: Number(this.sessionTimeout),
      };

      this.settingsService.updateSettings(payload).subscribe({
        next: (res) => {
          this.isSaving = false;
          this.successMessage = res.message || 'Security settings updated successfully!';
          setTimeout(() => (this.successMessage = ''), 4000);
          this.cdr.markForCheck();
        },
        error: (err) => {
          this.isSaving = false;
          this.errorMessage = getErrorMessage(err, 'Failed to update security protocols.');
          this.cdr.markForCheck();
        },
      });
    };

    if (this.newPassword) {
      if (this.newPassword !== this.confirmPassword) {
        this.isSaving = false;
        this.errorMessage = 'New passwords do not match.';
        return;
      }
      if (!this.currentPassword) {
        this.isSaving = false;
        this.errorMessage = 'Current password is required to set a new password.';
        return;
      }

      this.userService.changePassword(this.currentPassword, this.newPassword, this.confirmPassword).subscribe({
        next: () => {
          this.currentPassword = '';
          this.newPassword = '';
          this.confirmPassword = '';
          updatePlatformSettings();
        },
        error: (err) => {
          this.isSaving = false;
          this.errorMessage = getErrorMessage(err, 'Failed to change password.');
          this.cdr.markForCheck();
        },
      });
    } else {
      updatePlatformSettings();
    }
  }

  saveAdvanced() {
    this.successMessage = '';
    this.errorMessage = '';
    this.isSaving = true;

    const payload = {
      platformName: this.platformName,
      supportEmail: this.supportEmail,
      maintenanceMode: this.maintenanceMode,
      allowRegistrations: this.allowRegistrations,
      mfaRequired: this.mfaRequired,
      sessionTimeout: Number(this.sessionTimeout),
    };

    this.settingsService.updateSettings(payload).subscribe({
      next: (res) => {
        this.isSaving = false;
        this.successMessage = res.message || 'Platform configurations updated successfully!';
        setTimeout(() => (this.successMessage = ''), 4000);
      },
      error: (err) => {
        this.isSaving = false;
        this.errorMessage = getErrorMessage(err, 'Failed to update settings.');
      },
    });
  }

  onAvatarFileChange(event: any) {
    const file = event.target?.files?.[0];
    if (file) {
      const reader = new FileReader();
      reader.onload = (e: any) => {
        this.avatarPreview = e.target.result;
      };
      reader.readAsDataURL(file);
    }
  }

  private getFeedIcon(action?: string): string {
    const act = (action || '').toUpperCase();
    if (act.includes('LOGIN') || act.includes('AUTH')) return 'person';
    if (act.includes('TENANT') || act.includes('ORG')) return 'corporate_fare';
    if (act.includes('PLAN') || act.includes('SUBSCRIPTION')) return 'workspace_premium';
    if (act.includes('PROJECT')) return 'folder_open';
    if (act.includes('SECURITY')) return 'security';
    return 'info';
  }

  private formatFeedTitle(action?: string): string {
    if (!action) return 'Platform Event';
    return action
      .replace(/_/g, ' ')
      .toLowerCase()
      .replace(/\b\w/g, (c) => c.toUpperCase());
  }

  private formatRelativeTime(dateStr?: string | Date): string {
    return formatRelativeTime(dateStr);
  }
}
