# Sequis Insurance Application Management System

A complete Insurance Application Management System built for the **Sequis .NET Web Developer Test**.

It exposes a secured REST API for managing insurance applications and their supporting images, plus a
public, unauthenticated dashboard that displays live application statistics. The solution is written
in **C# 12 / ASP.NET Core 8**, persists to **PostgreSQL 16** through **EF Core 8**, and follows a
strict **Clean Architecture** layering with a dependency-free domain model.

Everything needed to run the system — database schema, migrations, seed data, Swagger UI, the
dashboard, unit tests, Docker images and this document — lives in this repository. No secrets are
committed; the API refuses to start without a properly configured signing key.

---

## Table of contents

1. [Quick start](#1-quick-start)
2. [Reviewer credentials](#2-reviewer-credentials)
3. [Technology stack](#3-technology-stack)
4. [Architecture](#4-architecture)
5. [Project structure](#5-project-structure)
6. [Configuration reference](#6-configuration-reference)
7. [Database schema](#7-database-schema)
8. [API reference](#8-api-reference)
9. [Security model](#9-security-model)
10. [Conventions](#10-conventions)
11. [Dashboard](#11-dashboard)
12. [Testing](#12-testing)
13. [Docker](#13-docker)
14. [Design decisions and trade-offs](#14-design-decisions-and-trade-offs)

---

## 1. Quick start

### Prerequisites

| Requirement | Version | Notes |
| --- | --- | --- |
| .NET SDK | 8.0 or later | `dotnet --version` must report `8.x` |
| PostgreSQL | 14 or later | 16 recommended; a local instance or Docker |
| `dotnet-ef` (optional) | 8.0.11 | Only needed to add new migrations |

### Option A — Docker Compose (fastest)

```bash
cp .env.example .env

# Generate a signing key and paste it into .env as JWT_SIGNING_KEY
openssl rand -base64 48

docker compose up --build
```

The API becomes available at <http://localhost:8080>. On first start it applies the EF Core
migrations, creates the reviewer account and inserts 25 demo applications so the dashboard is
immediately populated.

| Surface | URL |
| --- | --- |
| Dashboard | <http://localhost:8080/> |
| Swagger UI | <http://localhost:8080/swagger> |
| OpenAPI document | <http://localhost:8080/swagger/v1/swagger.json> |
| Health check | <http://localhost:8080/health> |

### Option B — Local .NET run

**1. Create the database**

```bash
# macOS / Linux with a local PostgreSQL
createdb sequis_insurance

# or, if you prefer to set the password explicitly
psql -U postgres -c "ALTER USER postgres WITH PASSWORD 'postgres';"
psql -U postgres -c "CREATE DATABASE sequis_insurance;"
```

**2. Provide configuration**

The `Development` environment already ships with a working connection string and a development-only
signing key in `appsettings.Development.json`, so no extra setup is required for a local run. For any
other environment, set the values as environment variables:

```bash
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=sequis_insurance;Username=postgres;Password=postgres"
export Jwt__SigningKey="$(openssl rand -base64 48)"
export Seed__ReviewerUsername="reviewer"
export Seed__ReviewerPassword="Passw0rd!123"
```

**3. Run**

```bash
dotnet restore
dotnet build
dotnet run --project src/Sequis.Insurance.Api
```

The API listens on the URL printed in the console (typically <http://localhost:5080>). Migrations and
seed data are applied automatically at startup, so there is no separate migration step.

**4. Verify**

```bash
curl http://localhost:5080/health
curl http://localhost:5080/api/dashboard/summary        # 401 — protected
curl http://localhost:5080/api/dashboard/applications   # 200 — public
```

### Option C — Applying migrations manually

Automatic migration on startup is convenient for a test environment. In a controlled deployment you
may prefer to run it explicitly:

```bash
dotnet tool install --global dotnet-ef --version 8.0.11

dotnet ef database update \
  --project src/Sequis.Insurance.Infrastructure \
  --startup-project src/Sequis.Insurance.Api
```

To create a new migration after changing an entity:

```bash
dotnet ef migrations add <MigrationName> \
  --project src/Sequis.Insurance.Infrastructure \
  --startup-project src/Sequis.Insurance.Api \
  --output-dir Persistence/Migrations
```

---

## 2. Reviewer credentials

The reviewer account is created from configuration at startup. The committed development defaults are:

| Field | Value |
| --- | --- |
| Username | `reviewer` |
| Password | `Passw0rd!123` |
| Role | `DashboardViewer` |

These values come from `Seed:ReviewerUsername` / `Seed:ReviewerPassword` in
`appsettings.Development.json`. In Docker they come from `SEED_REVIEWER_USERNAME` /
`SEED_REVIEWER_PASSWORD` in `.env`. **Change them before exposing the API to any network.**

The reviewer account is the only account that can call `GET /api/dashboard/summary`. A user created
through `POST /api/auth/register` receives the `User` role and is correctly rejected with **403** on
that endpoint — this is deliberate and is asserted by the acceptance criteria.

To log in and obtain a token:

```bash
curl -s -X POST http://localhost:5080/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"username":"reviewer","password":"Passw0rd!123"}'
```

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "8Kd2...",
  "tokenType": "Bearer",
  "expiresIn": 900
}
```

Paste `accessToken` into the Swagger **Authorize** dialog (without the `Bearer ` prefix) to exercise
the protected endpoints interactively.

---

## 3. Technology stack

| Concern | Choice | Version |
| --- | --- | --- |
| Runtime | .NET | 8.0 |
| Web framework | ASP.NET Core controllers | 8.0 |
| ORM | EF Core | 8.0.11 |
| Database provider | Npgsql.EntityFrameworkCore.PostgreSQL | 8.0.10 |
| Database | PostgreSQL | 16 |
| Validation | FluentValidation | 11.9.2 |
| JWT | System.IdentityModel.Tokens.Jwt | 8.1.2 |
| JWT bearer auth | Microsoft.AspNetCore.Authentication.JwtBearer | 8.0.11 |
| API documentation | Swashbuckle.AspNetCore (+Annotations) | 6.9.0 |
| Structured logging | Serilog.AspNetCore | 8.0.3 |
| Health checks | Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 8.0.11 |
| Test framework | xUnit | 2.5.3 |
| Mocking | Moq | 4.20.72 |
| Assertions | FluentAssertions | 6.12.1 |
| Coverage | coverlet.collector | 6.0.0 |

Notable **deliberate omissions**:

* No AutoMapper — mapping is a handful of explicit projection methods, which keeps the flow
  debuggable and removes a reflection-heavy dependency.
* No MediatR — the application services are called directly from thin controllers. A mediator would
  add indirection without a second consumer to justify it.
* No ImageSharp / SkiaSharp — image validation is implemented in-house (see
  [Design decisions](#14-design-decisions-and-trade-offs)) to avoid a licence-restricted or
  native-code dependency.

---

## 4. Architecture

The solution is a four-project Clean Architecture. Dependencies point strictly inward:

```
        ┌──────────────────────────────────────────────────────────┐
        │                      Sequis.Insurance.Api                │
        │   Controllers · Middleware · Filters · Swagger · wwwroot │
        └───────────────┬──────────────────────────┬───────────────┘
                        │                          │
                        ▼                          ▼
        ┌───────────────────────────┐  ┌───────────────────────────┐
        │   ...Application          │  │   ...Infrastructure       │
        │  Services · Contracts     │  │  EF Core · Repositories   │
        │  Validators · Abstractions│  │  JWT · PBKDF2 · Decoder   │
        └───────────────┬───────────┘  └───────────────┬───────────┘
                        │                              │
                        ▼                              ▼
        ┌──────────────────────────────────────────────────────────┐
        │                    Sequis.Insurance.Domain               │
        │    Entities · Enums · Exceptions · Transition rules      │
        │                  (zero package references)               │
        └──────────────────────────────────────────────────────────┘
```

**Domain** — entities (`InsuranceApplication`, `ApplicationImage`, `User`, `RefreshToken`), the
`ApplicationStatus` enum, the transition graph in `ApplicationStatusTransitions`, and the exception
hierarchy. It has **no** `PackageReference` entries at all, so the business rules cannot accidentally
depend on EF Core, ASP.NET Core or Npgsql.

**Application** — use-case services (`AuthService`, `ApplicationService`, `ImageService`,
`DashboardService`), their DTOs, FluentValidation validators, `PasswordPolicy`, and the interfaces the
outer layers must implement (`IUserRepository`, `IRefreshTokenRepository`, `IApplicationRepository`,
`IImageRepository`, `IUnitOfWork`, `IPasswordHasher`, `ITokenHasher`, `IJwtTokenService`,
`IImageContentValidator`, `IDateTimeProvider`). It references only the Domain project plus
`FluentValidation` and the DI/logging abstractions.

**Infrastructure** — the EF Core `AppDbContext`, entity configurations, migrations, repository
implementations, the PBKDF2 password hasher, the JWT token service, the opaque refresh-token
generator/hasher, the in-house image decoder, the system clock, and the startup database initialiser
(migrate + seed).

**Api** — controllers, the global exception handler, correlation-ID middleware, the validation filter,
rate-limiting policies, authentication/authorisation wiring, Swagger configuration, and the static
dashboard in `wwwroot`.

The key inversion is that `AuthService` knows it needs *something* that can hash passwords
(`IPasswordHasher`) but never learns that the implementation is PBKDF2-HMAC-SHA512 with 210 000
iterations. That is what makes the service unit-testable with a strict mock and what would let the
hashing strategy change without touching a single business rule.

A rendered diagram is available in [`docs/architecture.md`](docs/architecture.md) and as
`docs/architecture.svg` / `docs/architecture.png`.

---

## 5. Project structure

```
sequis-insurance/
├── Sequis.Insurance.sln
├── Dockerfile
├── docker-compose.yml
├── .env.example
├── .dockerignore
├── .gitignore
├── README.md
├── docs/
│   ├── architecture.md
│   ├── architecture.svg
│   ├── architecture.png
│   └── render-architecture.py
├── src/
│   ├── Sequis.Insurance.Domain/
│   │   ├── Common/Entity.cs
│   │   ├── Entities/{InsuranceApplication,ApplicationImage,User,RefreshToken}.cs
│   │   ├── Enums/{ApplicationStatus,ApplicationStatusTransitions}.cs
│   │   └── Exceptions/*.cs
│   ├── Sequis.Insurance.Application/
│   │   ├── Abstractions/Persistence/Repositories.cs
│   │   ├── Abstractions/Security/SecurityAbstractions.cs
│   │   ├── Applications/{ApplicationContracts,ApplicationService,IApplicationService}.cs
│   │   ├── Auth/{AuthContracts,AuthService,IAuthService}.cs
│   │   ├── Common/{ApiContracts,PagedResult}.cs
│   │   ├── Dashboard/{DashboardModels,DashboardService}.cs
│   │   ├── Images/{ImageContracts,ImageService,IImageService}.cs
│   │   ├── Options/AuthOptions.cs
│   │   ├── Security/PasswordPolicy.cs
│   │   ├── Validation/{AuthValidators,ApplicationValidators}.cs
│   │   └── DependencyInjection.cs
│   ├── Sequis.Insurance.Infrastructure/
│   │   ├── Persistence/
│   │   │   ├── AppDbContext.cs
│   │   │   ├── Configurations/*.cs
│   │   │   ├── Migrations/
│   │   │   ├── Repositories/{ApplicationRepository,ImageRepository}.cs
│   │   │   ├── DatabaseInitializer.cs
│   │   │   ├── DesignTimeDbContextFactory.cs
│   │   │   └── SeedOptions.cs
│   │   ├── Repositories/{UserRepository,RefreshTokenRepository}.cs
│   │   ├── Security/{ImageContentValidator,JwtTokenService,Pbkdf2PasswordHasher,SecureTokenGenerator}.cs
│   │   ├── Time/SystemDateTimeProvider.cs
│   │   └── InfrastructureServiceCollectionExtensions.cs
│   └── Sequis.Insurance.Api/
│       ├── Configuration/ApiConstants.cs
│       ├── Controllers/{Auth,Applications,Images,Dashboard}Controller.cs
│       ├── Filters/ValidationFilter.cs
│       ├── Middleware/{CorrelationIdMiddleware,GlobalExceptionHandler}.cs
│       ├── wwwroot/{index.html,css/,js/}
│       ├── appsettings.json
│       ├── appsettings.Development.json
│       └── Program.cs
└── tests/
    └── Sequis.Insurance.UnitTests/
        ├── Domain/{ApplicationStatusTransitionTests,RefreshTokenTests}.cs
        ├── Application/{ApplicationServiceTests,AuthServiceTests,PagedResultTests,PasswordPolicyTests,ValidatorTests}.cs
        └── Infrastructure/ImageContentValidatorTests.cs
```

---

## 6. Configuration reference

All settings are read from the standard ASP.NET Core configuration chain (JSON files → environment
variables → command line). Environment variables use a double underscore in place of the colon, e.g.
`Jwt:SigningKey` becomes `Jwt__SigningKey`.

| Key | Default | Description |
| --- | --- | --- |
| `ConnectionStrings:Default` | *(empty)* | Npgsql connection string. **Required.** |
| `Jwt:Issuer` | `Sequis.Insurance.Api` | `iss` claim; validated on every request. |
| `Jwt:Audience` | `Sequis.Insurance.Clients` | `aud` claim; validated on every request. |
| `Jwt:SigningKey` | *(empty)* | HMAC-SHA256 key. **Required, minimum 32 characters.** |
| `Jwt:AccessTokenMinutes` | `15` | Access-token lifetime. |
| `Jwt:ClockSkewSeconds` | `30` | Permitted clock drift when validating `exp`. |
| `RefreshToken:LifetimeDays` | `7` | Refresh-token lifetime. |
| `Seed:ReviewerUsername` | *(empty)* | Reviewer login. Empty disables user seeding. |
| `Seed:ReviewerPassword` | *(empty)* | Reviewer password. Empty disables user seeding. |
| `Seed:SampleApplications` | `true` | Insert demo applications on first run. |
| `Seed:SampleApplicationCount` | `25` | How many demo applications to insert. |
| `RateLimiting:RegisterPermitLimit` | `10` | Registrations allowed per IP per window. |
| `RateLimiting:LoginPermitLimit` | `10` | Logins allowed per IP per window. |
| `RateLimiting:GlobalPermitLimit` | `300` | Requests allowed per IP per window. |
| `RateLimiting:WindowSeconds` | `60` | Length of the fixed window. |
| `Cors:AllowedOrigins` | `[]` | Empty means any origin is allowed (dev convenience). |

### Fail-fast on a weak signing key

`Program.cs` validates the signing key before the host is built:

```csharp
if (!jwtOptions.IsSigningKeyValid)
{
    throw new InvalidOperationException(
        $"Jwt:SigningKey is missing or shorter than {JwtOptions.MinimumSigningKeyLength} characters. ...");
}
```

A missing or short key therefore produces a startup crash with an actionable message instead of a
silently generated ephemeral key — which would invalidate every token on each restart and could mask
a misconfiguration in production.

---

## 7. Database schema

Four tables, created by the `InitialCreate` migration
(`src/Sequis.Insurance.Infrastructure/Persistence/Migrations/`).

### `insurance_applications`

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK, generated in application code |
| `application_number` | `varchar(50)` | NOT NULL, **unique** |
| `customer_name` | `varchar(200)` | NOT NULL |
| `product_code` | `varchar(50)` | NOT NULL |
| `premium` | `numeric(18,2)` | NOT NULL, `> 0` |
| `status` | `text` | NOT NULL, one of `Submitted`/`Underwriting`/`Approved`/`Rejected` |
| `created_at` | `timestamptz` | NOT NULL |
| `updated_at` | `timestamptz` | NOT NULL |
| `xmin` | `xid` | System column, used as the concurrency token |

Indexes: unique on `application_number`; `(status, created_at DESC)` to serve the dashboard filter and
sort without a sequential scan.

### `application_images`

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `application_id` | `uuid` | NOT NULL, FK → `insurance_applications(id)` `ON DELETE CASCADE` |
| `file_name` | `varchar(255)` | NOT NULL |
| `content_type` | `varchar(100)` | NOT NULL (`image/png` or `image/jpeg`) |
| `file_size` | `bigint` | NOT NULL, `<= 5 242 880` |
| `content` | `bytea` | NOT NULL — the original bytes |
| `created_at` | `timestamptz` | NOT NULL |

Index on `application_id`. Images are stored as `bytea` in PostgreSQL exactly as the specification
requires; listings project metadata only and never load the binary column.

### `users`

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `username` | `varchar(50)` | NOT NULL, **unique** |
| `normalized_username` | `varchar(50)` | NOT NULL, **unique** — enforces case-insensitive uniqueness |
| `password_hash` | `text` | NOT NULL — PBKDF2 composite string |
| `roles` | `text[]` | NOT NULL — e.g. `{DashboardViewer}` |
| `created_at` | `timestamptz` | NOT NULL |
| `last_login_at` | `timestamptz` | NULL |

Case-insensitive uniqueness is enforced by storing an upper-cased `normalized_username` with a unique
index, rather than by relying on a functional index. That keeps the rule portable and makes the
conflict check a simple equality lookup.

### `refresh_tokens`

| Column | Type | Constraints |
| --- | --- | --- |
| `id` | `uuid` | PK |
| `user_id` | `uuid` | NOT NULL, FK → `users(id)` `ON DELETE CASCADE` |
| `token_hash` | `varchar(64)` | NOT NULL, **unique** — SHA-256 hex of the opaque token |
| `created_at` | `timestamptz` | NOT NULL |
| `expires_at` | `timestamptz` | NOT NULL |
| `revoked_at` | `timestamptz` | NULL |
| `replaced_by_hash` | `varchar(64)` | NULL — points at the rotation successor |

Indexes on `user_id` and on `token_hash`. The plaintext refresh token is **never** stored: only its
SHA-256 hash is persisted, so a database leak does not hand an attacker usable tokens.

---

## 8. API reference

All endpoints are documented interactively at `/swagger`. The table below is the complete surface —
13 endpoints in total.

| # | Method | Path | Auth | Success | Notable errors |
| --- | --- | --- | --- | --- | --- |
| 1 | `POST` | `/api/auth/register` | anonymous | `201` | `400`, `409`, `429` |
| 2 | `POST` | `/api/auth/login` | anonymous | `200` | `400`, `401`, `429` |
| 3 | `POST` | `/api/auth/refresh` | anonymous | `200` | `400`, `401`, `429` |
| 4 | `POST` | `/api/auth/logout` | anonymous | `204` | `400` |
| 5 | `POST` | `/api/applications` | Bearer | `201` | `400`, `401`, `409` |
| 6 | `GET` | `/api/applications` | Bearer | `200` | `400`, `401` |
| 7 | `GET` | `/api/applications/{id}` | Bearer | `200` | `401`, `404` |
| 8 | `PUT` | `/api/applications/{id}` | Bearer | `200` | `400`, `401`, `404`, `409` |
| 9 | `DELETE` | `/api/applications/{id}` | Bearer | `204` | `401`, `404` |
| 10 | `POST` | `/api/applications/{id}/images` | Bearer | `201` | `400`, `401`, `404`, `413`, `415` |
| 11 | `GET` | `/api/applications/{id}/images` | Bearer | `200` | `401`, `404` |
| 12 | `GET` | `/api/images/{imageId}` | Bearer | `200` (`image/*`) | `401`, `404` |
| 13 | `DELETE` | `/api/images/{imageId}` | Bearer | `204` | `401`, `404` |
| — | `GET` | `/api/dashboard/summary` | Bearer + `DashboardViewer` | `200` | `401`, `403` |
| — | `GET` | `/api/dashboard/applications` | **anonymous** | `200` | `400` |
| — | `GET` | `/health` | anonymous | `200`/`503` | — |

### 8.1 Register

```http
POST /api/auth/register
Content-Type: application/json

{ "username": "jane.doe", "password": "Secret123" }
```

`201 Created` returns the created user. `409 Conflict` when the username already exists in any
letter case. `400` with a field-keyed `errors` object when the payload violates the policy.

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "instance": "/api/auth/register",
  "errors": {
    "password": ["Password must contain at least one letter and at least one digit."]
  },
  "traceId": "0HN7..."
}
```

### 8.2 Login

```http
POST /api/auth/login
Content-Type: application/json

{ "username": "reviewer", "password": "Passw0rd!123" }
```

`200 OK`:

```json
{
  "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...",
  "refreshToken": "Qm9ndXMtcmVmcmVzaC10b2tlbi12YWx1ZQ",
  "tokenType": "Bearer",
  "expiresIn": 900
}
```

An unknown username and a wrong password produce the **identical** `401` body
(`"Invalid username or password."`), and the password hasher runs in both cases so the response time
does not leak whether the account exists.

### 8.3 Refresh

```http
POST /api/auth/refresh
Content-Type: application/json

{ "refreshToken": "Qm9ndXMtcmVmcmVzaC10b2tlbi12YWx1ZQ" }
```

Returns a brand-new access/refresh pair. The presented token is revoked and linked to its successor
through `replaced_by_hash`.

If a **already-revoked** token is presented again, replay is assumed: every refresh token belonging to
that user is revoked, and the call returns `401`. This turns a stolen-token race into a detectable
event rather than a silent session hijack.

### 8.4 Logout

```http
POST /api/auth/logout
Content-Type: application/json

{ "refreshToken": "Qm9ndXMtcmVmcmVzaC10b2tlbi12YWx1ZQ" }
```

Always `204 No Content`, including for unknown or already-revoked tokens. Idempotency is deliberate:
a client that retries a logout must not receive an error.

### 8.5 Create application

```http
POST /api/applications
Authorization: Bearer <accessToken>
Content-Type: application/json

{
  "applicationNumber": "APP-2026-000123",
  "customerName": "Budi Santoso",
  "productCode": "SEQUIS-LIFE-01",
  "premium": 1500000.00
}
```

`201 Created` with a `Location` header:

```json
{
  "id": "3f1c0f9e-6a5b-4c2d-9e8f-1a2b3c4d5e6f",
  "applicationNumber": "APP-2026-000123",
  "customerName": "Budi Santoso",
  "productCode": "SEQUIS-LIFE-01",
  "premium": 1500000.00,
  "status": "Submitted",
  "createdAt": "2026-02-01T08:00:00.000Z",
  "updatedAt": "2026-02-01T08:00:00.000Z"
}
```

The status is always `Submitted` on creation; a client cannot inject an initial status. A duplicate
`applicationNumber` yields `409 Conflict`.

### 8.6 List applications

```http
GET /api/applications?page=2&pageSize=10&status=Underwriting&sort=createdAt%20desc
Authorization: Bearer <accessToken>
```

| Parameter | Rules | Default |
| --- | --- | --- |
| `page` | integer `>= 1` | `1` |
| `pageSize` | integer `1..100` | `10` |
| `status` | one of the four status names, case-insensitive | none (all) |
| `sort` | exactly `createdAt asc` or `createdAt desc` | `createdAt desc` |

```json
{
  "data": [ { "id": "...", "applicationNumber": "APP-2026-000123", "...": "..." } ],
  "pagination": {
    "page": 2,
    "pageSize": 10,
    "totalCount": 25,
    "totalPages": 3,
    "hasPrevious": true,
    "hasNext": true,
    "firstItemNumber": 11,
    "lastItemNumber": 20
  }
}
```

Numeric status values such as `status=1` are rejected with `400` — the enum is bound by **name**, not
by ordinal, so a client cannot silently select a different status than it intended.

### 8.7 Get, update, delete

`GET /api/applications/{id}` returns the single resource or `404`.

`PUT /api/applications/{id}` accepts the same body as create, plus an optional `status`. Transitions
are validated against the state machine:

```
Submitted ──► Underwriting ──► Approved
    │              └──────────► Rejected
    ├──────────► Approved
    └──────────► Rejected
```

`Approved` and `Rejected` are terminal. Re-sending the current status is a no-op and is accepted.
Any other transition returns `400` with
`"Invalid status transition from 'Approved' to 'Underwriting'."` and leaves the row untouched.

`DELETE /api/applications/{id}` returns `204` and cascades to the application's images.

### 8.8 Images

```http
POST /api/applications/{id}/images
Authorization: Bearer <accessToken>
Content-Type: multipart/form-data; boundary=----X

------X
Content-Disposition: form-data; name="file"; filename="ktp.png"
Content-Type: image/png

<binary>
------X--
```

| Outcome | Status |
| --- | --- |
| Stored | `201` with the metadata document |
| Not a decodable PNG/JPEG | `400` — `"Unsupported file format..."` / `"The image content is corrupt or incomplete."` |
| Larger than 5 MB | `413` |
| Application not found | `404` |
| No token | `401` |

`GET /api/applications/{id}/images` returns metadata only:

```json
{
  "data": [
    {
      "id": "9a8b7c6d-...",
      "applicationId": "3f1c0f9e-...",
      "fileName": "ktp.png",
      "contentType": "image/png",
      "fileSize": 20480,
      "createdAt": "2026-02-01T08:05:00.000Z",
      "contentUrl": "/api/images/9a8b7c6d-..."
    }
  ]
}
```

`GET /api/images/{imageId}` streams the original bytes with the stored content type and a
`Content-Disposition` header. `DELETE /api/images/{imageId}` returns `204`.

### 8.9 Dashboard

`GET /api/dashboard/summary` requires a bearer token **and** the `DashboardViewer` role:

```json
{
  "total": 25,
  "submitted": 9,
  "underwriting": 6,
  "approved": 7,
  "rejected": 3,
  "generatedAt": "2026-02-01T08:10:00.000Z"
}
```

`GET /api/dashboard/applications` is **anonymous** and powers the public dashboard table. It accepts
the same `page`, `pageSize`, `status` and `sort` parameters as the applications list and returns the
same envelope.

---

## 9. Security model

### Password storage

`Pbkdf2PasswordHasher` derives a 32-byte key with **PBKDF2-HMAC-SHA512, 210 000 iterations**, a
16-byte cryptographically random salt, and stores a self-describing composite string:

```
PBKDF2-SHA512$210000$<base64 salt>$<base64 derived key>
```

Verification uses `CryptographicOperations.FixedTimeEquals`, so comparison time does not depend on how
many leading bytes matched. When the username does not exist, the service still performs a dummy
derivation against a fixed hash so that the "unknown user" and "wrong password" paths take comparable
time.

### Tokens

| Token | Format | Lifetime | Storage |
| --- | --- | --- | --- |
| Access | JWT, HMAC-SHA256 | 15 minutes | never persisted |
| Refresh | 32 random bytes, Base64Url | 7 days | SHA-256 hex hash only |

Access-token claims: `sub` (user id), `name` (username), `roles`, `jti`, `iat`, `nbf`, `exp`, `iss`,
`aud`, and `token_type = "access"`.

Validation is strict: issuer, audience, signature, lifetime and algorithm are all checked, and
`ValidAlgorithms` is pinned to `HmacSha256` so an attacker cannot downgrade to `alg: none` or swap in
an asymmetric algorithm. `MapInboundClaims` is disabled and `NameClaimType`/`RoleClaimType` are set to
the literal `name`/`roles`, which is why the `DashboardViewer` role resolves correctly.

The `token_type` claim is checked in `OnTokenValidated`: a refresh token presented as a bearer
credential is rejected even though its signature would otherwise be valid.

### Refresh-token rotation and replay detection

Every refresh issues a new pair, revokes the presented token, and records the successor's hash in
`replaced_by_hash`. Presenting an already-revoked token is treated as replay: **all** of that user's
refresh tokens are revoked in a single call (`RevokeAllForUserAsync`), so a stolen token cannot be used
alongside the legitimate client.

### Transport and abuse controls

* Rate limiting is a fixed window per client IP: `auth-register` and `auth-login` are separate
  policies, plus a global limiter. Rejections return `429` with a `Retry-After` header and an RFC 7807
  body.
* Every response carries an `X-Correlation-Id` header, and the same value appears as `traceId` in
  problem documents and in the Serilog output.
* CORS is permissive only when `Cors:AllowedOrigins` is empty; configure it for real deployments.
* `RequireHttpsMetadata` is disabled because the test environment runs over plain HTTP. Enable it
  behind TLS in production.

### What is *not* committed

`.gitignore` excludes `.env`, `.env.*` (except `.env.example`), `appsettings.Local.json`,
`secrets.json`, `*.pfx` and `*.snk`. The signing key in `appsettings.Development.json` is explicitly a
development-only placeholder and is rejected by the length check if it is ever shortened.

---

## 10. Conventions

These are enforced centrally rather than per endpoint.

**JSON everywhere** except the multipart image upload and the image content response. The dashboard is
served as static files; the API never returns HTML.

**camelCase** property names, configured once in `AddJsonOptions`. Enums serialise as camelCase
strings (`"submitted"`, `"underwriting"`, …) via `JsonStringEnumConverter`.

**UUID identifiers** — every primary key is a `Guid`, generated in the domain (`Guid.NewGuid()`) rather
than by the database, so an entity has a stable identity before it is persisted.

**ISO 8601 UTC timestamps** — a custom `UtcDateTimeConverter` writes every `DateTime` as
`yyyy-MM-dd'T'HH:mm:ss.fff'Z'`. All entities store `DateTimeKind.Utc`, and `IDateTimeProvider` is the
single source of "now" so tests can freeze the clock.

**List envelope** — every collection response is `{ "data": [...] }`, with a sibling `pagination`
object when the list is paged.

**RFC 7807 errors** — all failures are `application/problem+json` with `type`, `title`, `status`,
`detail`, `instance`, a `traceId` extension, and — for validation failures — a field-keyed `errors`
object:

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "instance": "/api/applications",
  "errors": {
    "page": ["Page must be greater than or equal to 1."],
    "pageSize": ["Page size must be between 1 and 100."],
    "status": ["Status must be one of: Submitted, Underwriting, Approved, Rejected."],
    "sort": ["Sort must be either 'createdAt asc' or 'createdAt desc'."]
  },
  "traceId": "0HN7..."
}
```

All applicable field errors are reported together, never one at a time.

**Validation layering** — FluentValidation handles shape (required, length, range, format) and returns
`400` before the service is entered. The domain handles invariants (premium > 0, ≤ 2 decimals, legal
status transitions) and throws typed exceptions that the global handler maps to status codes:

| Exception | Status |
| --- | --- |
| `ValidationFailedException` | `400` |
| `UnauthorizedException` | `401` |
| `NotFoundException` | `404` |
| `ConflictException` | `409` |
| `PayloadTooLargeException` | `413` |
| `BusinessRuleException` | `400` |

---

## 11. Dashboard

The dashboard lives in `src/Sequis.Insurance.Api/wwwroot` and is served as static files — no build
step, no framework, no CDN dependency.

* **Summary cards** — Total, Submitted, Underwriting, Approved, Rejected. Fetched from
  `/api/dashboard/applications` aggregates so the page works for an anonymous visitor.
* **Table** — seven columns: Application Number, Customer Name, Product Code, Premium, Status,
  Created Date, and Actions.
* **Status filter** — a dropdown that maps to the `status` query parameter.
* **Page-size selector** — 10 / 25 / 50, mapping to `pageSize`.
* **Sortable Created Date** — clicking the header toggles `createdAt asc` / `createdAt desc`.
* **States** — an explicit loading skeleton, an error panel with a retry button, and an empty state,
  so the page never renders a blank table.
* **Responsive** — below 720 px the table becomes a stack of labelled cards.
* **Accessibility** — the table uses real `<th scope="col">` headers, the sort control exposes
  `aria-sort`, and status changes are announced through a polite live region.

The dashboard is intentionally read-only and public, matching the requirement that it be viewable
without logging in. Mutating operations require a token and are exercised through Swagger or `curl`.

---

## 12. Testing

```bash
dotnet test Sequis.Insurance.sln -c Release
```

Current status: **279 tests, 0 failures**.

| File | Focus |
| --- | --- |
| `Domain/ApplicationStatusTransitionTests.cs` | The transition graph, terminal states, `TryParseName` (rejects `"1"`, `"-1"`, `"3.0"`, `"Cancelled"`, …), entity factory validation, `ChangeStatus` and `UpdateDetails` |
| `Domain/RefreshTokenTests.cs` | Issue/expiry boundaries, revocation idempotency, replacement-hash recording, active-state derivation |
| `Application/PagedResultTests.cs` | Query defaults, sort parsing, `TotalPages` ceiling, `HasNext`/`HasPrevious`, item numbering, response mapping |
| `Application/PasswordPolicyTests.cs` | Password length 8–128, letter + digit requirement, username 3–50 and `[A-Za-z0-9._-]`, boundary values, aggregated violations |
| `Application/ValidatorTests.cs` | FluentValidation rules for register/login/refresh/create/update, including unknown status names |
| `Application/AuthServiceTests.cs` | Registration, duplicate detection, login with identical failure messages, hasher always invoked, refresh rotation, replay revoking all tokens, logout idempotency |
| `Application/ApplicationServiceTests.cs` | Create/list/get/update/delete, pagination and sort validation, status filter rejection of numeric values, transition enforcement, duplicate-number conflict |
| `Infrastructure/ImageContentValidatorTests.cs` | Real PNG and JPEG byte fixtures with genuine CRC-32: every legal bit depth and colour type, dimension ceiling, corrupted CRC, truncation, missing IDAT/IEND/SOF/SOS, non-image payloads, the 5 MB boundary, unreadable and null streams |

The service tests use `MockBehavior.Strict`, so an unexpected repository call fails the test rather
than silently succeeding. The image tests build actual byte streams — a PNG whose chunk CRCs are
computed with the same polynomial the validator uses, and a JPEG with a real marker chain — which means
a magic-byte-only implementation would fail them.

To collect coverage:

```bash
dotnet test Sequis.Insurance.sln -c Release --collect:"XPlat Code Coverage"
```

---

## 13. Docker

```bash
cp .env.example .env
# put a real key in .env
openssl rand -base64 48

docker compose up --build
docker compose logs -f api
docker compose down          # add -v to also drop the database volume
```

`docker-compose.yml` defines two services:

* **postgres** — `postgres:16-alpine`, with a named volume `sequis-postgres-data` and a `pg_isready`
  health check (5 s interval, 10 retries).
* **api** — built from the multi-stage `Dockerfile`, `depends_on` the database with
  `condition: service_healthy`, and receives its connection string, signing key and seed credentials
  as environment variables.

The `Dockerfile` is a two-stage build:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
# the four .csproj files are copied first so `dotnet restore` is cached independently of source edits
COPY src/Sequis.Insurance.Domain/Sequis.Insurance.Domain.csproj src/Sequis.Insurance.Domain/
...
RUN dotnet restore src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj
COPY . .
RUN dotnet publish src/Sequis.Insurance.Api/Sequis.Insurance.Api.csproj \
      -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
COPY --from=build /app/publish .
USER $APP_UID
EXPOSE 8080
HEALTHCHECK CMD curl -f http://localhost:8080/health || exit 1
ENTRYPOINT ["dotnet", "Sequis.Insurance.Api.dll"]
```

The runtime image runs as the non-root `$APP_UID` user and exposes a container health check, so
`docker compose ps` reports health rather than merely "running".

`docker-compose.yml` refuses to start without a signing key — the variable is declared as
`${JWT_SIGNING_KEY:?JWT_SIGNING_KEY must be set to at least 32 characters}` — which prevents an
accidental deployment with an empty key.

---

## 14. Design decisions and trade-offs

**Why an in-house image decoder?** The requirement is that an upload must *actually decode*, not just
carry the right magic bytes. The obvious libraries were rejected: `SixLabors.ImageSharp` changed to a
restrictive licence for commercial use, and `SkiaSharp`/`System.Drawing.Common` drag in native
binaries that complicate a slim container. The hand-written validator walks the PNG chunk table and
verifies every CRC-32, and parses the JPEG marker chain through the frame header to the start-of-scan
marker. That is a genuine structural decode for the purposes of rejecting a PDF renamed to `.jpg`, a
truncated file, or a payload with a corrupted byte — and it adds a pixel-dimension ceiling (12 000 px
per edge) that guards against decompression bombs. The cost is that it validates structure rather than
reconstructing pixels; for an upload gate that is the right trade.

**Why `xmin` for concurrency?** PostgreSQL exposes the row's transaction ID as a system column. Mapping
it as a concurrency token gives optimistic concurrency with **no extra column and no extra index**.
The alternative — an `int version` column bumped by hand — costs a migration and a write on every
update, and is easy to forget in a new code path.

**Why is the status enum bound by name?** `Enum.TryParse` happily accepts `"1"`, `"-1"` and `"3.0"`,
which would let a client select a status by ordinal. `ApplicationStatusTransitions.TryParseName`
rejects anything that is not purely alphabetic before parsing, so `status=1` is a `400` instead of
silently meaning `Underwriting`. This is covered by tests in both the domain and the service layer.

**Why store only the refresh-token hash?** A refresh token is a bearer credential with a 7-day life. If
the table stored plaintext, a read-only database compromise would hand over live sessions. Storing
SHA-256 is sufficient because the token is 32 bytes of CSPRNG output — there is no dictionary to attack
— and the lookup is still a single indexed equality.

**Why revoke the whole family on replay?** The alternative is to reject only the replayed token, which
leaves the attacker holding a valid successor. Revoking every token for the user forces both parties
to re-authenticate, converting an invisible hijack into a visible event.

**Why automatic migration on startup?** It makes a fresh clone runnable with one command, which matters
for a review exercise. In a production pipeline this would be a separate, gated step — the
`DatabaseInitializer` is isolated precisely so it can be turned off by configuration.

**Known limitations.** The rate limiter partitions on `RemoteIpAddress`, which is the proxy address
behind a load balancer; a real deployment needs forwarded-headers handling. There is no email
verification or password reset flow, as neither is in scope. Image storage in `bytea` is correct for
this specification but a production system handling many large files would move to object storage and
keep only a pointer in PostgreSQL.

---

## License

Produced as a technical assessment submission for the Sequis .NET Web Developer Test. Not intended for
production use.
