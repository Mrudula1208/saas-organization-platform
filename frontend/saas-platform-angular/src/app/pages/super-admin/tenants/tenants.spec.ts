import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { TenantService } from '../../../core/services/tenant';
import { Tenants } from './tenants';

describe('Tenants', () => {
  let component: Tenants;
  let fixture: ComponentFixture<Tenants>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Tenants],
      providers: [provideRouter([])],
    }).compileComponents();

    fixture = TestBed.createComponent(Tenants);
    component = fixture.componentInstance;
    await fixture.whenStable();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should successfully create a tenant and close the modal', () => {
    const tenantService = TestBed.inject(TenantService);
    const mockCreatedTenant: any = {
      id: 'tenant-100',
      name: 'Acme Test Corp',
      domain: 'acmetest.saasapp.com',
      contactEmail: 'admin@acmetest.com',
      plan: 'Pro',
      status: 'Active',
      isActive: true,
      usersCount: 1,
      projectsCount: 0,
      monthlyRevenue: 45
    };
    vi.spyOn(tenantService, 'create').mockReturnValue(of(mockCreatedTenant));
    vi.spyOn(component, 'loadTenants').mockImplementation(() => {});

    component.openCreateModal();
    component.newTenant = {
      name: 'Acme Test Corp',
      domain: 'acmetest.saasapp.com',
      contactEmail: 'admin@acmetest.com',
      plan: 'Pro'
    };

    component.saveNewTenant();

    expect(tenantService.create).toHaveBeenCalled();
    expect(component.filteredTenants[0]).toEqual(mockCreatedTenant);
    expect(component.isCreateModalOpen).toBe(false);
    expect(component.isCreatingTenant).toBe(false);
    expect(component.createModalError).toBe('');
  });

  it('should handle tenant creation failure cleanly without creating fake fallback tenants', () => {
    const tenantService = TestBed.inject(TenantService);
    const initialTenantsCount = component.filteredTenants.length;
    const initialTotalCount = component.totalCount;

    vi.spyOn(tenantService, 'create').mockReturnValue(
      throwError(() => ({
        status: 409,
        error: { message: 'Domain slug is already in use by another organization.' }
      }))
    );

    component.openCreateModal();
    component.newTenant = {
      name: 'Duplicate Org',
      domain: 'duplicate.saasapp.com',
      contactEmail: 'dup@org.com',
      plan: 'Basic'
    };

    component.saveNewTenant();

    // 1. Fake tenant should NOT be added
    expect(component.filteredTenants.length).toBe(initialTenantsCount);
    expect(component.totalCount).toBe(initialTotalCount);
    expect(component.filteredTenants.some(t => t.name === 'Duplicate Org')).toBe(false);

    // 2. Modal should remain open
    expect(component.isCreateModalOpen).toBe(true);

    // 3. Error message should be displayed
    expect(component.createModalError).toBe('Domain slug is already in use by another organization.');

    // 4. Form inputs should be preserved
    expect(component.newTenant.name).toBe('Duplicate Org');
    expect(component.newTenant.domain).toBe('duplicate.saasapp.com');
    expect(component.newTenant.contactEmail).toBe('dup@org.com');

    // 5. Loading/submitting state should be reset
    expect(component.isCreatingTenant).toBe(false);
  });

  it('should clear createModalError when editing form fields or retrying', () => {
    component.createModalError = 'Some error';

    component.onFormInput();
    expect(component.createModalError).toBe('');

    component.createModalError = 'Another error';
    component.newTenant.name = 'New Name';
    component.onNewTenantNameChange();
    expect(component.createModalError).toBe('');
  });
});
