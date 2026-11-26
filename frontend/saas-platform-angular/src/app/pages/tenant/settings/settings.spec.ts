import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';

import { Settings } from './settings';
import { BillingService } from '../../../core/services/billing';
import { Auth } from '../../../core/services/auth';
import { CurrentPlan } from '../../../models/payment.model';

describe('Settings', () => {
  let component: Settings;
  let fixture: ComponentFixture<Settings>;
  let billingService: BillingService;
  let authService: Auth;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Settings],
      providers: [
        provideRouter([]),
        provideHttpClient()
      ],
    }).compileComponents();

    billingService = TestBed.inject(BillingService);
    authService = TestBed.inject(Auth);
    fixture = TestBed.createComponent(Settings);
    component = fixture.componentInstance;
  });

  it('should create', async () => {
    await fixture.whenStable();
    expect(component).toBeTruthy();
  });

  it('should load subscription plan dynamically for TenantAdmin', () => {
    const mockPlan: CurrentPlan = {
      subscriptionPlanId: 'plan-1',
      planName: 'Pro',
      price: 45,
      maxUsers: 15,
      maxProjects: 10,
      storageLimitMB: 5120,
      billingFrequency: 'Monthly',
      nextBillingDate: '2026-12-01T00:00:00'
    };

    vi.spyOn(authService, 'hasRole').mockReturnValue(true);
    vi.spyOn(billingService, 'getCurrentPlan').mockReturnValue(of(mockPlan));

    component.isTenantAdmin = true;
    component.loadSubscriptionPlan();

    expect(billingService.getCurrentPlan).toHaveBeenCalled();
    expect(component.currentPlan).toEqual(mockPlan);
    expect(component.isLoadingPlan).toBe(false);
  });

  it('should handle subscription plan load error gracefully and preserve null plan', () => {
    vi.spyOn(authService, 'hasRole').mockReturnValue(true);
    vi.spyOn(billingService, 'getCurrentPlan').mockReturnValue(
      throwError(() => new Error('Network error'))
    );

    component.isTenantAdmin = true;
    component.loadSubscriptionPlan();

    expect(component.currentPlan).toBeNull();
    expect(component.isLoadingPlan).toBe(false);
  });

  it('should not load subscription plan for non-TenantAdmin roles', () => {
    vi.spyOn(authService, 'hasRole').mockReturnValue(false);
    const getPlanSpy = vi.spyOn(billingService, 'getCurrentPlan');

    component.isTenantAdmin = false;
    component.loadSubscriptionPlan();

    expect(getPlanSpy).not.toHaveBeenCalled();
  });
});
