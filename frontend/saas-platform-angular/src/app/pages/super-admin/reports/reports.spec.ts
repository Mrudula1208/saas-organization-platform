import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { of } from 'rxjs';
import { vi } from 'vitest';

import { Reports, ReportTableRow } from './reports';
import { TenantService } from '../../../core/services/tenant';

describe('Reports', () => {
  let component: Reports;
  let fixture: ComponentFixture<Reports>;
  let tenantService: TenantService;

  const createMockRow = (id: number): ReportTableRow => ({
    id: `tenant-${id}`,
    name: `Tenant ${id}`,
    subtitle: `tenant${id}.saasapp.com`,
    initials: `T${id}`,
    billing: 'Basic Plan',
    lastUsed: 'Just now',
    revenue: 15,
    revenueFormatted: '$15',
    status: 'Active',
    statusType: 'success',
    isSelected: false,
  });

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Reports],
      providers: [provideHttpClient()],
    }).compileComponents();

    tenantService = TestBed.inject(TenantService);
    vi.spyOn(tenantService, 'getAll').mockReturnValue(
      of({
        data: [],
        totalCount: 0,
        page: 1,
        pageSize: 100,
      } as any)
    );

    fixture = TestBed.createComponent(Reports);
    component = fixture.componentInstance;
    await fixture.whenStable();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('should calculate totalPages correctly', () => {
    component.reportsRows = [];
    expect(component.totalPages).toBe(1);

    component.reportsRows = [createMockRow(1), createMockRow(2)];
    expect(component.totalPages).toBe(1);

    component.reportsRows = [
      createMockRow(1),
      createMockRow(2),
      createMockRow(3),
      createMockRow(4),
    ];
    expect(component.totalPages).toBe(1);

    component.reportsRows = [
      createMockRow(1),
      createMockRow(2),
      createMockRow(3),
      createMockRow(4),
      createMockRow(5),
    ];
    expect(component.totalPages).toBe(2);

    component.reportsRows = Array.from({ length: 11 }, (_, i) => createMockRow(i + 1));
    expect(component.totalPages).toBe(3); // ceil(11 / 4) = 3
  });

  it('should slice displayedRows according to currentPage and pageSize', () => {
    component.reportsRows = Array.from({ length: 10 }, (_, i) => createMockRow(i + 1));
    component.currentPage = 1;

    // Page 1: Rows 1 to 4
    let displayed = component.displayedRows;
    expect(displayed.length).toBe(4);
    expect(displayed[0].name).toBe('Tenant 1');
    expect(displayed[3].name).toBe('Tenant 4');

    // Page 2: Rows 5 to 8
    component.nextPage();
    expect(component.currentPage).toBe(2);
    displayed = component.displayedRows;
    expect(displayed.length).toBe(4);
    expect(displayed[0].name).toBe('Tenant 5');
    expect(displayed[3].name).toBe('Tenant 8');

    // Page 3: Rows 9 to 10
    component.nextPage();
    expect(component.currentPage).toBe(3);
    displayed = component.displayedRows;
    expect(displayed.length).toBe(2);
    expect(displayed[0].name).toBe('Tenant 9');
    expect(displayed[1].name).toBe('Tenant 10');
  });

  it('should not decrement below page 1 when calling prevPage()', () => {
    component.reportsRows = Array.from({ length: 8 }, (_, i) => createMockRow(i + 1));
    component.currentPage = 1;

    component.prevPage();
    expect(component.currentPage).toBe(1);
  });

  it('should not increment beyond totalPages when calling nextPage()', () => {
    component.reportsRows = Array.from({ length: 8 }, (_, i) => createMockRow(i + 1));
    component.currentPage = 2; // Last page since 8 / 4 = 2

    component.nextPage();
    expect(component.currentPage).toBe(2);
  });

  it('should navigate to valid page with goToPage() and ignore invalid pages', () => {
    component.reportsRows = Array.from({ length: 12 }, (_, i) => createMockRow(i + 1)); // totalPages = 3
    component.currentPage = 1;

    component.goToPage(2);
    expect(component.currentPage).toBe(2);

    component.goToPage(3);
    expect(component.currentPage).toBe(3);

    // Invalid below 1
    component.goToPage(0);
    expect(component.currentPage).toBe(3);

    // Invalid above totalPages
    component.goToPage(4);
    expect(component.currentPage).toBe(3);
  });

  it('should display all rows and prevent page navigation when isViewAll is true', () => {
    component.reportsRows = Array.from({ length: 10 }, (_, i) => createMockRow(i + 1));
    component.currentPage = 2;
    component.isViewAll = true;

    expect(component.displayedRows.length).toBe(10);

    // Stepping buttons are disabled in View All
    component.nextPage();
    expect(component.currentPage).toBe(2);

    component.prevPage();
    expect(component.currentPage).toBe(2);

    // Toggling off view all
    component.toggleViewAll();
    expect(component.isViewAll).toBe(false);
  });

  it('should handle empty reportsRows gracefully', () => {
    component.reportsRows = [];
    component.currentPage = 1;

    expect(component.totalPages).toBe(1);
    expect(component.displayedRows).toEqual([]);

    component.prevPage();
    expect(component.currentPage).toBe(1);

    component.nextPage();
    expect(component.currentPage).toBe(1);
  });

  it('should reset currentPage to 1 when loadReportsData is invoked', () => {
    component.reportsRows = Array.from({ length: 8 }, (_, i) => createMockRow(i + 1));
    component.currentPage = 2;

    component.loadReportsData();
    expect(component.currentPage).toBe(1);
  });
});
