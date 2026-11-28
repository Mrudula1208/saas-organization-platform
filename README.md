# Multi-Tenant SaaS Organization Platform

[![.NET 8](https://img.shields.io/badge/.NET%208-ASP.NET%20Core%20Web%20API-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Angular 21](https://img.shields.io/badge/Angular%2021-Standalone%20%2B%20Signals-DD0031?logo=angular&logoColor=white)](https://angular.dev/)
[![SQL Server](https://img.shields.io/badge/Database-Microsoft%20SQL%20Server-CC292B?logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server)
[![Backend Tests](https://img.shields.io/badge/Backend%20Tests-360%20Passed%20(100%25)-brightgreen?logo=checkmarx&logoColor=white)](backend/SaaSPlatform.Tests)
[![Frontend Tests](https://img.shields.io/badge/Frontend%20Tests-51%20Passed%20(100%25)-brightgreen?logo=vitest&logoColor=white)](frontend/saas-platform-angular)
[![Architecture](https://img.shields.io/badge/Architecture-Clean%20Architecture%20%2B%20RBAC-blue)](#4-architecture-overview)

A full-stack, multi-tenant B2B SaaS platform engineered with **ASP.NET Core 8 Web API** and **Angular 21 (Standalone Components & Signals)**. The platform features isolated tenant workspaces within a shared database, 4-tier role-based access control, task management with an interactive Kanban board, internal subscription plan and payment modeling, programmatic PDF/Excel document export, and health check monitoring.

---

## Table of Contents
1. [Project Overview](#1-project-overview)
2. [Technology Stack](#2-technology-stack)
3. [Architecture Overview](#3-architecture-overview)
4. [Implemented User Roles](#4-implemented-user-roles)
5. [Core Features](#5-core-features)
6. [Multi-Tenant Data Isolation](#6-multi-tenant-data-isolation)
7. [Database Design](#7-database-design)
8. [Authentication and Security](#8-authentication-and-security)
9. [Testing](#9-testing)
10. [Live Demo](#10-live-demo)
11. [Local Setup](#11-local-setup)
12. [Project Structure](#12-project-structure)

---

## 1. Project Overview

The **Multi-Tenant SaaS Organization Platform** provides organizational workspace management within a single shared deployment:
- **Tenant Isolation**: Multiple organizations share the same database schema, logically partitioned by `TenantId`.
- **Role-Based Access Control**: Tiered authorization separating platform-level management from tenant workspace operations.
- **Task & Project Management**: Workspace project tracking, member allocation, and task progression through both table and Kanban views.
- **Reporting & Auditing**: Document generation (PDF via QuestPDF, Excel via EPPlus) and system event logging for security and operational monitoring.

---

## 2. Technology Stack

### Backend
- **Framework**: .NET 8 (C# 12, ASP.NET Core Web API)
- **Data Access & ORM**: Entity Framework Core 8, Microsoft SQL Server
- **Authentication**: JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`), BCrypt.Net-Next
- **Validation**: FluentValidation with automatic dependency injection scanning
- **Document Generation**: QuestPDF (PDF reports) and EPPlus (Excel `.xlsx` workbooks)
- **Security & Resilience**: Built-in ASP.NET Core RateLimiter, Token Blacklisting (`IMemoryCache`), Centralized Exception Middleware
- **Testing**: xUnit, Moq, EF Core InMemory (360 automated tests, 100% pass rate)

### Frontend
- **Framework**: Angular 21 (Standalone Components, Signals, Reactive Forms)
- **State & Reactivity**: Angular Signals (`signal<T>`), RxJS Observables
- **Routing**: Angular Router with functional `authGuard` (`CanActivateFn`) and role-based route guards
- **HTTP Client**: Functional `authInterceptor` (`HttpInterceptorFn`) managing Bearer token injection and 401 refresh flows
- **Testing**: Vitest (`@angular/build:unit-test`, 51 automated tests, 100% pass rate)

---

## 3. Architecture Overview

The backend follows Clean Architecture principles, separating domain logic from external frameworks:

```
SaaSOrganizationPlatform/
├── backend/
│   ├── SaaSPlatform.API/                         # Presentation Layer (Controllers, Middleware, Health Checks)
│   ├── SaaSPlatform_DataAccess/                  # Application Layer (Services, DTOs, Business Interfaces)
│   ├── SaaSPlatform_Model/                       # Domain Layer (Pure C# Entities, Enums)
│   ├── SaaSOrganizationPlatform.Infrastructure/  # Infrastructure Layer (EF Core, Repositories, Migrations, Seed)
│   ├── SaaSPlatform_Utility/                     # Cross-Cutting Utilities (ApiResponse<T>, RoleConstants)
│   └── SaaSPlatform.Tests/                       # Automated Test Project (xUnit, Moq, InMemory EF Core)
└── frontend/
    └── saas-platform-angular/                    # Client Application (Angular 21 Standalone Architecture)
```

- **Domain Layer (`SaaSPlatform.Domain`)**: Contains pure C# domain entities (`Tenant`, `User`, `Project`, `TaskItem`, `SubscriptionPlan`, `Payment`, `SystemLog`, `Notification`). Zero external package dependencies.
- **Application Layer (`SaaSPlatform.Application`)**: Declares business interfaces, service implementations, DTO models, FluentValidation validators, and document export services.
- **Infrastructure Layer (`SaaSPlatform.Infrastructure`)**: Implements `ApplicationDbContext`, repository implementations, Unit of Work coordinator, EF Core migrations, and initial database seeder.
- **Presentation Layer (`SaaSPlatform.API`)**: Hosts RESTful API controllers, JWT authentication setup, rate limiting, exception middleware, and health probes.

---

## 4. Implemented User Roles

Role-Based Access Control is enforced across 4 roles defined in `RoleConstants.cs` and `UserRole.cs`:

| Role | Scope | Key Capabilities |
| :--- | :--- | :--- |
| **SuperAdmin** | Global Platform | Global tenant directory management, subscription tier configuration (`Basic`, `Pro`, `Enterprise`), maintenance mode toggle, platform payment records review, and system audit log inspection. |
| **TenantAdmin** | Tenant Workspace | Organization workspace settings, user directory management & role assignment, project creation, workspace logo upload, tenant billing review, and tenant PDF/Excel report export. |
| **Manager** | Project Team | Intermediate workspace role with permissions to create tasks, assign members to projects, and update task statuses. |
| **Member** | Workspace User | Views assigned workspace projects, manages assigned tasks via table or Kanban views, and updates task statuses. |

### Account Initialization & Provisioning Flow
- On initial startup (`SeedData.cs`), the database initializes reference plans (`Basic`, `Pro`, `Enterprise`), the system host tenant, and the root platform operator account (`admin@saas.com`).
- In Development, a default password is used if unconfigured. In Production, SuperAdmin initialization requires an explicit `Seed:AdminPassword` configuration value; if omitted, SuperAdmin creation is skipped to prevent default password risks.
- Tenant Administrators are provisioned when an organization registers via `/register`, or manually by a SuperAdmin.
- Managers and Members are invited and managed by Tenant Administrators within their workspace (`/tenant/users`).

---

## 5. Core Features

- **Multi-Tenant Workspaces**: Organization creation, custom branding (logo upload), and tenant profile management.
- **Project Management**: Project creation with budgets and timelines; member assignment via `ProjectMembersController`.
- **Task Management & Kanban Board**: Task creation with priorities (`Low`, `Medium`, `High`, `Urgent`) and statuses (`To Do`, `In Progress`, `Completed`). Supports both a tabular view and an interactive 3-column Kanban board with native HTML5 drag-and-drop.
- **Subscription & Billing Ledger**: Internal subscription plan modeling (`Basic`, `Pro`, `Enterprise`) tracking payment transactions, transaction identifiers, and renewal dates.
- **PDF & Excel Document Generation**:
  - Vector PDF report generation via **QuestPDF**.
  - Formatted Excel spreadsheet export via **EPPlus**.
  - Available for tenant-level operational summaries and platform-wide administrative audits.
- **In-App Notifications**: RESTful notification service tracking task assignments and status updates with unread count badges and batch read actions.
- **System Audit Logging**: Centralized `SystemLogs` table capturing authentication events, failed logins, account lockouts, setting modifications, and unhandled exceptions.
- **Platform Maintenance Mode**: Administrative configuration flag in `PlatformSettings` enabling SuperAdmins to display warning banners and pause public registrations.

---

## 6. Multi-Tenant Data Isolation

Tenant isolation is enforced through a shared-database, discriminator-column model:
1. **JWT Tenant Extraction**: Client requests never supply `TenantId` via request bodies or parameters. The authenticated tenant ID is extracted directly from cryptographically signed JWT claims via `User.GetTenantId()`.
2. **Repository-Level Scoping**: Repository methods explicitly filter database operations using parameterized queries (`WHERE TenantId = @tenantId`).
3. **Cross-Tenant Authorization Guards**: Attempted access to resources belonging to another organization returns HTTP 403 Forbidden and records a security entry in `SystemLogs`.

---

## 7. Database Design

The relational schema is managed using Entity Framework Core 8 Code-First Migrations targeting Microsoft SQL Server:

### Core Database Entities (11 DbSets)
- **`Tenants`**: Organization metadata, subscription plan foreign key, logo URL, creation date, soft deletion flag (`IsDeleted`).
- **`Users`**: User profile, BCrypt password hash, role (`SuperAdmin`, `TenantAdmin`, `Manager`, `Member`), lockout fields, refresh token, tenant foreign key.
- **`Projects`**: Project metadata, budget, start/end dates, tenant foreign key.
- **`TaskItems`**: Task details, priority, status, assigned user ID, project ID, tenant foreign key.
- **`ProjectMembers`**: Many-to-many relationship mapping users to projects within a tenant.
- **`SubscriptionPlans`**: Reference plan definitions (pricing, user limits, project limits, storage limits).
- **`Payments`**: Payment records, payment method, amount, date, status, transaction identifier.
- **`Notifications`**: User notifications with read status and message content.
- **`SystemLogs`**: Security and operational audit log entries.
- **`Reports`**: Report metadata and generation records.
- **`PlatformSettings`**: Global platform settings (maintenance mode, registration toggle).

### Composite Index Optimization
Seven composite indexes and one single-column index are configured using EF Core Fluent API in ApplicationDbContext.OnModelCreating.
- `(TenantId, IsDeleted, CreatedAt)` on `Projects`
- `(TenantId, Status, CreatedAt)` on `TaskItems`
- `(ProjectId, Status, CreatedAt)` on `TaskItems`
- `(TenantId, IsRead, CreatedAt)` on `Notifications`
- `(TenantId, CreatedAt)` on `SystemLogs`
- `(TenantId, PaymentDate)` on `Payments`
- `(ProjectId, UserId)` on `ProjectMembers`
- Unique index on `Users(Email)`

---

## 8. Authentication and Security

- **Password Hashing**: BCrypt with salted work-factor rounds via `BCrypt.Net-Next`.
- **JWT Access Tokens**: Stateless tokens signed with `HMAC-SHA256`, expiring after 60 minutes, carrying `UserId`, `Email`, `Role`, and `TenantId`.
- **Refresh Token Rotation**: 64-byte cryptographically secure random token persisted in the database with a 7-day validity period. Used via `/api/Auth/refresh` to issue a new token pair and rotate the persisted token.
- **Immediate Token Revocation**: Logout operations register the JWT access token in an in-memory blacklist cache (`ITokenBlacklistService`), rejecting any subsequent requests using that token.
- **Brute-Force Account Lockout**: 5 consecutive failed login attempts automatically lock the target account for 15 minutes, recording a security entry in `SystemLogs`.
- **API Rate Limiting**: ASP.NET Core native rate-limiting middleware:
  - Auth Endpoints (`/api/Auth/*`): Fixed window of 10 requests per minute.
  - General Endpoints: Sliding window of 120 requests per minute across 4 segments.
- **Error Sanitization**: Unhandled exceptions are intercepted by `ExceptionMiddleware`. In Production, internal database stack traces are sanitized into standard RFC-compliant error responses.

---

## 9. Testing

The application is backed by automated test suites across both backend and frontend.

### Backend Tests (xUnit & Moq)
The backend test suite contains **360 automated unit and integration tests** across 30 test fixtures with a **100% pass rate**:
```bash
# Run all backend tests from the repository root:
dotnet test backend/SaaSPlatform.Tests/SaaSPlatform.Tests.csproj
```
- **Controller Tests**: Validates HTTP status codes, authorization filters, model validation, and payload serialization.
- **Service Tests**: Mocks repository dependencies with `Moq` to verify business logic, quota enforcement, and lockout rules.
- **Seed Security Tests**: Uses EF Core InMemory to guarantee SuperAdmin credentials are immutable on restart and development fallbacks are disabled in production.

### Frontend Tests (Vitest)
The Angular test suite contains **51 automated tests** across 31 test suites with a **100% pass rate**:
```bash
# Run all frontend tests:
cd frontend/saas-platform-angular
npm test -- --watch=false
```
- Validates standalone components, auth guards, HTTP interceptor token injection, signal state management, and modal interactions.

---

## 10. Live Demo

The platform is deployed and publicly accessible:

| Component | Hosting Environment | URL |
| :--- | :--- | :--- |
| **Frontend SPA** | Netlify Edge CDN | [https://saas-platform-app.netlify.app](https://saas-platform-app.netlify.app) |
| **Backend API** | Windows Hosting (IIS / Kestrel) | [https://saasplatform-backend.somee.com](https://saasplatform-backend.somee.com) |
| **Swagger UI** | ASP.NET Core OpenAPI | [https://saasplatform-backend.somee.com/swagger](https://saasplatform-backend.somee.com/swagger) |
| **Health Probe** | Health Check Endpoint | [https://saasplatform-backend.somee.com/health](https://saasplatform-backend.somee.com/health) |

*Note: Initial backend requests on the free hosting tier may experience a brief cold-start latency if the IIS application pool is recycling.*

---

## 11. Local Setup

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (v8.0 or higher)
- [Node.js](https://nodejs.org/) (v20 or higher) and npm
- [Microsoft SQL Server](https://www.microsoft.com/sql-server) (LocalDB, Express, or Standard)

### 1. Backend Setup
```bash
cd backend/SaaSPlatform.API

# Configure local development secrets (recommended)
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\mssqllocaldb;Database=SaaSPlatformDb_Dev;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;"
dotnet user-secrets set "Jwt:Key" "LOCAL_DEVELOPMENT_SECRET_KEY_MINIMUM_32_CHARACTERS_LONG"

# Run migrations and start API
dotnet run
```
The API starts at `http://localhost:5258`. Pending EF Core migrations and initial reference seed data are applied automatically on startup via `Program.cs`.

### 2. Frontend Setup
```bash
cd frontend/saas-platform-angular

# Install dependencies and start development server
npm install
npm start
```
The frontend starts at `http://localhost:4200` and proxies API requests to `http://localhost:5258/api`.

### 3. Local Multi-Container Setup (Docker Compose)
For local multi-container development and evaluation:
```bash
docker-compose up --build
```
This starts SQL Server (port 1433), the .NET 8 Web API (port 5000), and the Angular frontend behind Nginx (port 80).

---

## 12. Project Structure

```
SaaSOrganizationPlatform/
├── backend/
│   ├── SaaSPlatform.API/                         # Presentation Layer
│   │   ├── Controllers/                          # REST API Endpoints (Auth, Tenant, Projects, Tasks, etc.)
│   │   ├── Extensions/                           # ClaimsPrincipal Extensions (GetTenantId, GetUserId)
│   │   ├── HealthChecks/                         # Database and Liveness Health Probes
│   │   ├── Middleware/                           # Global Exception Handling Middleware
│   │   └── Program.cs                            # Composition Root (DI, Middleware Pipeline, Rate Limiting)
│   ├── SaaSPlatform_DataAccess/                  # Application Layer
│   │   ├── DTOS/                                 # Feature Request/Response DTOs
│   │   ├── Interfaces/                           # Business Service Contracts
│   │   └── Services/                             # Core Business Logic & Document Generators
│   ├── SaaSPlatform_Model/                       # Domain Layer
│   │   ├── Entities/                             # Pure C# Domain Entities
│   │   └── Enums/                                # Domain Enums (UserRole, SubscriptionType)
│   ├── SaaSOrganizationPlatform.Infrastructure/  # Infrastructure Layer
│   │   ├── Data/                                 # ApplicationDbContext & Entity Mappings
│   │   ├── Migrations/                           # EF Core Schema Migrations
│   │   ├── Repositories/                         # Repository Pattern Implementations
│   │   ├── SeedData.cs                           # Reference Data & Operator Seeding
│   │   └── UnitOfWork.cs                         # Transaction Coordinator
│   ├── SaaSPlatform_Utility/                     # Cross-Cutting Layer
│   │   ├── ApiResponse.cs                        # Generic Response Envelope
│   │   └── RoleConstants.cs                      # Application Role Constants
│   └── SaaSPlatform.Tests/                       # Automated Test Project
│       └── 30 Test Fixtures                      # 360 xUnit/Moq/InMemory Tests
├── frontend/
│   └── saas-platform-angular/                    # Client Application
│       ├── src/app/core/                         # Guards, Interceptors, Core Services
│       ├── src/app/pages/                        # Feature Pages (Landing, Auth, Tenant Workspaces)
│       ├── src/app/shared/                       # Reusable Components (Navbar, Sidebar, Modals)
│       └── public/_redirects                     # Netlify SPA Routing & Proxy Configuration
├── docker-compose.yml                            # Local Container Orchestration
└── README.md                                     # Project Documentation
```

---

## License
This project is open-source software licensed under the [MIT License](LICENSE).
