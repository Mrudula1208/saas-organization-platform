# 🚀 Multi-Tenant SaaS Organization Platform

[![.NET 8](https://img.shields.io/badge/.NET%208-ASP.NET%20Core%20Web%20API-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Angular 21](https://img.shields.io/badge/Angular%2021-Standalone%20%2B%20Signals-DD0031?logo=angular&logoColor=white)](https://angular.dev/)
[![SQL Server](https://img.shields.io/badge/Database-Microsoft%20SQL%20Server-CC292B?logo=microsoftsqlserver&logoColor=white)](https://www.microsoft.com/sql-server)
[![Tests Passed](https://img.shields.io/badge/Backend%20Tests-360%20Passed%20(100%25)-brightgreen?logo=checkmarx&logoColor=white)](backend/SaaSPlatform.Tests)
[![Frontend Tests](https://img.shields.io/badge/Frontend%20Tests-51%20Passed%20(100%25)-brightgreen?logo=vitest&logoColor=white)](frontend/saas-platform-angular)
[![Architecture](https://img.shields.io/badge/Architecture-Clean%20Architecture%20%2B%20RBAC-blue)](#-clean-architecture-folder-structure)

A production-grade, enterprise-ready Multi-Tenant SaaS Organization Platform engineered with **ASP.NET Core 8 Web API** and **Angular 21 (Standalone Components & Signals)**, styled with an **Enterprise Royal Blue + Deep Slate** design system.

The platform provides complete tenant isolation, role-based access control (RBAC), project and sprint Kanban management, dynamic subscription billing plans, automated PDF/Excel reporting, rate limiting, and real-time security auditing.

---

## 📋 Table of Contents
1. [Project Overview & Purpose](#-project-overview--purpose)
2. [Technology Stack](#-technology-stack)
3. [Implemented User Roles & Features](#-implemented-user-roles--features)
4. [Clean Architecture Folder Structure](#-clean-architecture-folder-structure)
5. [Local Development Setup](#-local-development-setup)
6. [SQL Server & EF Core Setup](#-sql-server--ef-core-setup)
7. [Production Deployment Architecture](#-production-deployment-architecture)
8. [JWT Authentication & Refresh Token Flow](#-jwt-authentication--refresh-token-flow)
9. [Production JWT Secret Rotation Process](#-production-jwt-secret-rotation-process)
10. [Health Checks & Observability](#-health-checks--observability)
11. [Configuration & Environment Variables](#-configuration--environment-variables)
12. [Known Limitations & Roadmap](#-known-limitations--roadmap)

---

## 🎯 Project Overview & Purpose

The **Multi-Tenant SaaS Organization Platform** solves the operational challenge of managing multiple independent organizations (tenants) within a single unified infrastructure:
- **Strict Data Isolation**: Guarantees that tenants never see, access, or leak each other's data using automated repository-level tenant scoping.
- **Enterprise RBAC**: Enforces zero-trust permissions across 4 dedicated roles: Super Administrator, Tenant Administrator, Project Manager, and Tenant Member.
- **Operational Productivity**: Offers workspace management, milestone-based project tracking, interactive drag-and-drop Kanban task boards, and automated report generation.
- **Security & Reliability**: Implements rate-limiting, token blacklisting for instant revocation, account lockout protection, and comprehensive health monitoring.

---

## 💻 Technology Stack

### Backend
- **Framework**: .NET 8 (C# 12, ASP.NET Core Web API)
- **Data Access & ORM**: Entity Framework Core 8, Microsoft SQL Server
- **Authentication**: JWT Bearer (`Microsoft.AspNetCore.Authentication.JwtBearer`), BCrypt.Net-Next
- **Validation**: FluentValidation with automatic assembly scanning
- **Document Generation**: QuestPDF (executive PDF reports) and EPPlus (formatted `.xlsx` workbooks)
- **Security & Resilience**: Built-in ASP.NET Core RateLimiter, Token Blacklisting (`IMemoryCache`), Exception Handling Middleware
- **Testing**: xUnit, Moq, EF Core InMemory (360 automated unit & integration tests, 100% pass rate)

### Frontend
- **Framework**: Angular 21 (Standalone Components, Signals, Reactive Forms)
- **Routing**: Client-side Angular Router with functional `authGuard` and role-based redirects
- **HTTP Client**: Interceptor architecture (`authInterceptor` attaching Bearer tokens and handling 401 refresh flows)
- **UI & Icons**: CSS Custom Properties design system (Dark & Light theme support), Google Material Symbols, SVG charts
- **Testing**: Vitest (`@angular/build:unit-test`, 51 automated tests, 100% pass rate)

---

## 🎭 Implemented User Roles & Features

The platform enforces Role-Based Access Control across 4 distinct user tiers:

| Role | Target Persona | Scope & Key Capabilities |
| :--- | :--- | :--- |
| **👑 Super Admin** | SaaS Platform Owner / Operator | Global platform control, tenant directory, subscription tier pricing (`Basic`, `Pro`, `Enterprise`), maintenance mode toggles, global revenue KPIs, and platform-wide audit log inspection. |
| **🏢 Tenant Admin** | Organization Owner / Company IT | Workspace control, member directory & role assignments, project creation, subscription management, company branding (logo upload), security preferences, and PDF/Excel exports. |
| **📋 Project Manager** | Team Lead / Scrum Master | Project leadership, milestone dates, task creation & assignment, sprint Kanban tracking, priority allocation (`Urgent`, `High`, `Normal`, `Low`), and delivery velocity tracking. |
| **💻 Tenant Member** | Individual Contributor | Personal "My Tasks" board, updating task lifecycle stages (`To Do` ➔ `In Progress` ➔ `Done`), progress tracking, and theme personalization. |

### Seeded Account & Workspace Onboarding
On initial database startup (`SeedData.cs`), the database initializes essential platform reference data (Subscription Plans, System Host Tenant) and provisions the root platform operator account:

| Role | Root Account Identifier | Credential Configuration | Access Scope |
| :--- | :--- | :--- | :--- |
| **👑 Super Admin** | `admin@saas.com` | Configured via `Seed:AdminPassword` or local setup | Global Platform Control, Tenant Directory, Subscription Plans, Global Revenue KPIs, System Audit Logs |

> **Tenant Accounts & User Provisioning Flow:**
> - Only the **Super Admin** account (`admin@saas.com`) is seeded into the database on startup.
> - **Tenant Administrators** are provisioned through the registration portal (`/register`) when onboarding a new organization, or directly by the Super Admin in the Tenants dashboard.
> - **Project Managers** and **Tenant Members** are invited and managed directly by the Tenant Administrator from within their workspace member directory (`/tenant/users`).

---

## 🏛️ Clean Architecture Folder Structure

The backend follows the principles of Clean Architecture, organizing responsibilities into decoupled layers:

```
SaaSOrganizationPlatform/
├── backend/
│   ├── SaaSPlatform.API/                         # Presentation Layer
│   │   ├── Controllers/                          # REST API Endpoints (Auth, Tenant, Projects, Tasks, Reports, etc.)
│   │   ├── Extensions/                           # ClaimsPrincipal extensions (User.GetTenantId(), User.GetUserId())
│   │   ├── HealthChecks/                         # Database and process liveness health probes
│   │   ├── Middleware/                           # Global Exception Handling & Error Response Formatter
│   │   ├── Program.cs                            # Application startup, DI container, CORS, JWT & RateLimiter setup
│   │   └── appsettings.json                      # Base configuration template (contains zero secrets)
│   │
│   ├── SaaSPlatform_DataAccess/                  # Application Layer
│   │   ├── DTOS/                                 # Data Transfer Objects & validation request models
│   │   ├── Interfaces/                           # Business logic contracts (IAuthService, ITenantService, etc.)
│   │   └── Services/                             # Core business logic, token generation, report generators
│   │
│   ├── SaaSPlatform_Model/                       # Domain Layer
│   │   └── Entities/                             # Core enterprise entities (User, Tenant, Project, TaskItem, etc.)
│   │
│   ├── SaaSOrganizationPlatform/
│   │   └── SaaSPlatform.Infrastructure/          # Infrastructure Layer
│   │       ├── Data/                             # ApplicationDbContext, EF Core configuration, entity mappings
│   │       ├── Migrations/                       # EF Core migration history and schema definitions
│   │       ├── Repositories/                     # Parameterized tenant-scoped repository implementations
│   │       ├── SeedData.cs                       # Initial roles, platform plans, and demo user seeder
│   │       └── UnitOfWork.cs                     # Transaction coordinator across repositories
│   │
│   ├── SaaSPlatform_Utility/                     # Cross-Cutting Utilities
│   │   └── Shared pagination, date/time formatting, and string helpers
│   │
│   └── SaaSPlatform.Tests/                       # Automated Test Suite
│       └── 360 unit and integration tests covering multi-tenancy, RBAC, billing, auth, and seed security
│
├── frontend/
│   └── saas-platform-angular/                    # Client Application
│       ├── src/app/core/                         # Guards (authGuard), Interceptors (authInterceptor), Base Services
│       ├── src/app/pages/                        # Feature pages (landing, auth, super-admin, tenant workspaces)
│       ├── src/app/shared/                       # Reusable UI components (navbar, sidebar, modal, table)
│       ├── src/environments/                     # Environment targets (environment.ts, environment.prod.ts)
│       └── public/_redirects                     # Netlify SPA routing rules & proxy rewrites
│
└── docker-compose.yml                            # Local full-stack container orchestration
```

---

## 🏃 Local Development Setup

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (v8.0.x or higher)
- [Node.js](https://nodejs.org/) (v20.x or higher) and npm
- [Microsoft SQL Server](https://www.microsoft.com/sql-server) (LocalDB, SQL Express, or standard SQL Server)

---

### Step 1: Backend Setup
1. Open a terminal and navigate to the API directory:
   ```bash
   cd backend/SaaSPlatform.API
   ```
2. Configure your local database connection string and development JWT key using .NET User Secrets (recommended to avoid committing secrets):
   ```bash
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\mssqllocaldb;Database=SaaSPlatformDb_Dev;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;"
   dotnet user-secrets set "Jwt:Key" "YOUR_LOCAL_DEV_JWT_SECRET_KEY_MINIMUM_32_CHARACTERS_LONG"
   ```
3. Run the backend API:
   ```bash
   dotnet run
   ```
   - The API will listen on `http://localhost:5258`.
   - On startup, EF Core automatically applies all pending database migrations and executes seed data.
   - Swagger API Documentation: Available at `http://localhost:5258/swagger`.

---

### Step 2: Frontend Setup
1. Open a separate terminal and navigate to the Angular folder:
   ```bash
   cd frontend/saas-platform-angular
   ```
2. Install dependencies:
   ```bash
   npm install
   ```
3. Start the Angular development server:
   ```bash
   npm start
   ```
   - The frontend will be available at `http://localhost:4200`.
   - In development mode (`environment.ts`), HTTP calls target `http://localhost:5258/api`.

---

## 🗄️ SQL Server & EF Core Setup

The project uses Entity Framework Core with Code-First Migrations.

### Database Connection String Resolution
`Program.cs` resolves the connection string using the standard ASP.NET Core hierarchy:
1. `ConnectionStrings:DefaultConnection` in `appsettings.{Environment}.json`
2. Environment variable: `ConnectionStrings__DefaultConnection`
3. .NET User Secrets (during local development)

### Running Migrations Manually
If you need to update or reset the database schema manually:
```bash
# From the repository root:
dotnet ef database update --project backend/SaaSOrganizationPlatform/SaaSPlatform.Infrastructure --startup-project backend/SaaSPlatform.API
```

### Adding a New Migration
```bash
dotnet ef migrations add <MigrationName> --project backend/SaaSOrganizationPlatform/SaaSPlatform.Infrastructure --startup-project backend/SaaSPlatform.API
```

---

## 🌐 Production Deployment Architecture

The live system operates on a decoupled cloud architecture:

```mermaid
flowchart LR
    Client["Client Browser"]
    
    subgraph Netlify["Netlify Edge CDN"]
        SPA["Angular 21 SPA<br/>(saas-platform-app.netlify.app)"]
        Redirects["_redirects<br/>(SPA fallback /* -> index.csr.html)"]
    end
    
    subgraph Somee["Somee Windows Hosting (IIS)"]
        IIS["IIS / AspNetCoreModuleV2<br/>(web.config: Production)"]
        API["ASP.NET Core 8 Web API<br/>(saasplatform-backend.somee.com)"]
        SQL[("Microsoft SQL Server<br/>(SaaSPlatformDb)")]
    end
    
    Client -->|HTTPS| SPA
    Client -->|HTTPS / API Requests| API
    API -->|TCP 1433| SQL
    SPA -.->|Proxy Fallback /api/*| API
```

### 1. Frontend (Netlify)
- **URL**: `https://saas-platform-app.netlify.app`
- **Publish Directory**: `frontend/saas-platform-angular/dist/saas-platform-angular/browser`
- **SPA Deep Linking**: Powered by `_redirects` in the publish root:
  ```
  /api/*  https://saasplatform-backend.somee.com/api/:splat  200!
  /*      /index.csr.html                                    200
  ```

### 2. Backend (Somee Windows / IIS)
- **URL**: `https://saasplatform-backend.somee.com`
- **Hosting Model**: OutOfProcess via `AspNetCoreModuleV2`.
- **Environment Variable**: `ASPNETCORE_ENVIRONMENT=Production` explicitly configured in `web.config`.
- **CORS**: Restricted in `Program.cs` to allow requests from `https://saas-platform-app.netlify.app`.

---

## 🔐 JWT Authentication & Refresh Token Flow

The platform implements a stateless access token pattern backed by stateful refresh token persistence:

```mermaid
sequenceDiagram
    autonumber
    actor User as User / Client
    participant API as Auth API
    participant DB as SQL Server
    participant Cache as Token Blacklist (IMemoryCache)

    User->>API: POST /api/Auth/login (email, password)
    API->>DB: Fetch user by email & verify BCrypt hash
    API->>DB: Store cryptographically random RefreshToken (7-day expiry)
    API-->>User: Return Access Token (60 min) + Refresh Token (7 days)

    Note over User,API: Authenticated Requests (Bearer Access Token)
    User->>API: GET /api/Tenant (Authorization: Bearer <token>)
    API->>Cache: Verify token is not in Blacklist
    API-->>User: Authorized response

    Note over User,API: Refresh Token Flow (Upon 401 or Expiry)
    User->>API: POST /api/Auth/refresh-token (expired access token, refresh token)
    API->>DB: Validate user, refresh token match, and expiry
    API->>DB: Issue new refresh token & update user record
    API-->>User: Return new Access Token + new Refresh Token

    Note over User,API: User Logout
    User->>API: POST /api/Auth/logout
    API->>Cache: Add access token to Blacklist cache
    API->>DB: Clear RefreshToken in database
    API-->>User: 200 OK (Session terminated)
```

- **Algorithm**: `HMAC-SHA256` (`SecurityAlgorithms.HmacSha256`)
- **Access Token Lifetime**: 60 minutes
- **Refresh Token Lifetime**: 7 days (64 random bytes, base64-encoded)
- **Token Blacklist**: Logout registers the token in memory cache, revoking it immediately.

---

## 🔄 Production JWT Secret Rotation Process

Rotating the production JWT signing key ensures cryptographic freshness without causing downtime:

### Technical Impact of Rotation
1. **Existing User Sessions**: Any active access token issued under the old key will fail signature validation upon rotation. The client interceptor catches the resulting 401 and cleanly redirects to `/login`.
2. **Password Resets & Email Verifications**: **Completely unaffected**. Password reset and email verification tokens use separate random GUIDs stored in SQL, independent of the JWT signing key.
3. **Login & Registration**: **Immediately operational**. New logins issue tokens signed with the new key.

### Safe Rotation Steps
1. **Generate 256-Bit Secret**:
   Generate a cryptographically secure 32-byte (64-character hexadecimal) string in memory:
   ```powershell
   $bytes = New-Object byte[] 32
   [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
   $newKey = [System.BitConverter]::ToString($bytes).Replace('-', '').ToLower()
   ```
2. **Update Local Production Config**:
   Update only `Jwt:Key` in `backend/SaaSPlatform.API/appsettings.Production.json` (untracked and ignored by Git).
3. **Copy to Publish Artifacts**:
   Synchronize `appsettings.Production.json` to the `publish-backend/` folder.
4. **Deploy via Secure HTTPS**:
   Log in to the Somee Control Panel over HTTPS, open the **File Manager**, and upload ONLY `appsettings.Production.json` into the site root (`/`). *(Never use unencrypted plain FTP).*
5. **Recycle Worker Process**:
   Click **"Restart Website"** in the Somee control panel to recycle the IIS Application Pool and load the new key into memory.
6. **Verify Live Endpoint**:
   Probe `https://saasplatform-backend.somee.com/health` to confirm the backend is healthy.

---

## 🩺 Health Checks & Observability

ASP.NET Core Diagnostics health checks monitor application runtime health and database connectivity:

| Endpoint | Authentication | Purpose | Response Example |
| :--- | :--- | :--- | :--- |
| **`/health`** | Anonymous | Full system and database connectivity probe. | `{"status":"Healthy","totalDurationMs":45.2,"checks":[{"name":"Database","status":"Healthy","description":"Database connection is healthy."}]}` |
| **`/health/live`** | Anonymous | Shallow liveness probe for load balancers. | `200 OK ("Healthy")` |

---

## ⚙️ Configuration & Environment Variables

The application reads configuration through standard ASP.NET Core configuration providers. Sensitive credentials must never be committed to source control.

### Safe Configuration Template (`appsettings.json`)
```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*",
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=SaaSPlatformDb_Dev;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True;"
  },
  "Jwt": {
    "Key": "DEV_ONLY_INSECURE_SECRET_KEY_CHANGE_ME_IN_PRODUCTION_MIN_32_CHARS",
    "Issuer": "SaaSApp",
    "Audience": "SaaSUsers"
  },
  "Cors": {
    "AllowedOrigins": "http://localhost:4200"
  },
  "StorageSettings": {
    "UploadsPath": "wwwroot/uploads"
  },
  "EmailSettings": {
    "SmtpHost": "smtp.example.com",
    "SmtpPort": 587,
    "EnableSsl": true,
    "UserName": "smtp_username",
    "Password": "smtp_password",
    "FromEmail": "noreply@saasplatform.com",
    "FromName": "SaaS Platform",
    "ClientAppUrl": "http://localhost:4200"
  }
}
```

### Environment Variable Equivalents
For containerized or cloud environments, settings can be supplied via environment variables:
- `ConnectionStrings__DefaultConnection`
- `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience`
- `Cors__AllowedOrigins`

---

## ⚠️ Known Limitations & Roadmap

1. **SMTP Email Status**:
   - The application includes an `EmailService` and configuration schema for SMTP delivery.
   - When SMTP credentials (`EmailSettings:UserName`, `EmailSettings:Password`) are omitted or blank, the service operates in **Email Simulation Mode**, writing verification and reset links directly to console/system logs (`[EMAIL SIMULATION]`). Production transactional email delivery requires providing valid credentials for an active SMTP provider (e.g., SendGrid, Mailgun, Amazon SES).
2. **Somee Free Tier Latency**:
   - When hosted on Somee free-tier Windows hosting, the IIS worker process recycles after periods of idle inactivity. Initial requests following idle sleep may take a few seconds to warm up. Subsequent requests respond with sub-50ms latency.
3. **Database Provider**:
   - The current schema is optimized for Microsoft SQL Server using EF Core SQL Server provider. Migrating to PostgreSQL or MySQL requires updating the respective EF Core database provider packages.

---

## 📄 License
This project is open-source software licensed under the [MIT License](LICENSE).
