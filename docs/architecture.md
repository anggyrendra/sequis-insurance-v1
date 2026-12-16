# Architecture

![Clean Architecture diagram](architecture.png)

*(Vector version: [`architecture.svg`](architecture.svg). Regenerate both with
`python3 docs/render-architecture.py`.)*

---

## 1. Why four projects

The specification asks for Clean Architecture, and the practical test of that is whether the business
rules can be exercised without a database, a web server or a container. In this solution they can: the
`Domain` project has **zero** `PackageReference` entries, and the `Application` project references only
`Domain` plus FluentValidation and the DI/logging abstractions. A test that asserts "an `Approved`
application may not move to `Underwriting`" constructs an entity and calls a method — no fixture, no
server, no connection string.

The four projects are therefore not organisational decoration; they are the mechanism that keeps the
dependency arrows pointing in one direction.

| Project | May reference | Must not reference |
| --- | --- | --- |
| `Sequis.Insurance.Domain` | *(nothing)* | EF Core, ASP.NET Core, Npgsql, FluentValidation |
| `Sequis.Insurance.Application` | Domain | EF Core, ASP.NET Core, Npgsql |
| `Sequis.Insurance.Infrastructure` | Domain, Application | ASP.NET Core |
| `Sequis.Insurance.Api` | Domain, Application, Infrastructure | — |

`Infrastructure` referencing `Application` (not the other way round) is the inversion that matters.
`AuthService` declares that it needs an `IPasswordHasher`; `Pbkdf2PasswordHasher` lives in
`Infrastructure` and implements it. Swapping PBKDF2 for Argon2 would touch one class and one DI
registration, and no business rule would notice.

---

## 2. The layers

### Domain

Pure C#. Contains the four aggregates and the rules that must never be bypassed.

* `Entity` — base class with `Id` (`Guid`, generated in the constructor so an entity has identity
  before it is persisted) and `CreatedAt`/`UpdatedAt` in UTC.
* `InsuranceApplication` — the aggregate root. Its factory `Create` enforces the invariants: a
  non-blank `applicationNumber` of at most 50 characters, `customerName` at most 200, `productCode` at
  most 50, and a `premium` that is strictly positive with at most two decimal places. It always starts
  in `Submitted`. `ChangeStatus` consults the transition graph; `UpdateDetails` re-validates every
  field.
* `ApplicationStatusTransitions` — the state machine, expressed as a static table rather than a
  `switch` scattered across services:

  ```
  Submitted    → Underwriting, Approved, Rejected
  Underwriting → Approved, Rejected
  Approved     → (terminal)
  Rejected     → (terminal)
  ```

  Re-applying the current status is a no-op and is explicitly allowed, so a client that sends an
  unchanged payload does not get a spurious `400`. `TryParseName` accepts only purely alphabetic
  input, which is what stops `status=1` from silently meaning `Underwriting`.
* `ApplicationImage` — owns the 5 MB ceiling as a constant (`MaxFileSizeBytes`) so the domain, the
  validator and the API all agree on one number.
* `User` / `RefreshToken` — the `RefreshToken` aggregate knows how to `Issue`, `Revoke` (recording the
  successor's hash) and answer `IsActive(now)`. Expiry logic lives here, not in a service, because
  "is this token still usable" is a business question.
* `Exceptions/` — a typed hierarchy (`ValidationFailedException`, `NotFoundException`,
  `ConflictException`, `BusinessRuleException`, `PayloadTooLargeException`, `UnauthorizedException`)
  that the API maps to status codes in one place.

### Application

Use cases and the contracts the outside world must satisfy.

* `AuthService` — register, login, refresh, logout. It owns the security *policy* (identical failure
  messages, always run the hasher, rotate on refresh, revoke the family on replay) while delegating the
  *mechanism* to `IPasswordHasher`, `ITokenHasher`, `IJwtTokenService` and `IDateTimeProvider`.
* `ApplicationService` — CRUD plus the list query. It validates paging, the status filter and the sort
  expression before touching the repository, and it translates domain exceptions into the typed
  exceptions the API understands.
* `ImageService` — orchestrates upload: size gate, content validation, entity creation, persistence.
  It never parses image bytes itself; that is `IImageContentValidator`.
* `DashboardService` — the aggregation for the summary cards and the public table.
* `Validation/` — FluentValidation validators for request *shape*. They run before the service is
  entered, so a malformed payload never reaches business logic.
* `Abstractions/` — `IUserRepository`, `IRefreshTokenRepository`, `IApplicationRepository`,
  `IImageRepository`, `IUnitOfWork`, and the security interfaces. These are the seams the tests use.
* `Common/PagedResult.cs` — `ApplicationQuery` (with `Page`, `PageSize`, `Status`, `Sort` and a derived
  `SortDirection`), `PagedResult<T>`, `PaginationMetadata` and the `{ "data": [...] }` envelope.

### Infrastructure

Everything that talks to the outside world.

* `AppDbContext` with four `DbSet`s and an explicit `OnModelCreating` that applies one configuration
  class per entity. Mapping decisions worth noting: `premium` is `numeric(18,2)`, `content` is `bytea`,
  `roles` is `text[]`, every timestamp is `timestamptz`, and `xmin` is mapped as the concurrency token.
* `Persistence/Configurations/` — `IEntityTypeConfiguration<T>` per entity, so the model stays
  readable and each table's constraints sit next to each other.
* `Persistence/Migrations/` — `InitialCreate` plus the model snapshot. Committed, so a fresh clone
  needs no `dotnet ef` invocation.
* `Repositories/` — EF Core implementations. `ApplicationRepository` composes the filter, the sort and
  the `Count`/`Skip`/`Take` in one place so the list endpoint cannot drift from the count.
  `ImageRepository` projects metadata for listings and loads the `bytea` column only for the
  single-image download.
* `Security/Pbkdf2PasswordHasher` — PBKDF2-HMAC-SHA512, 210 000 iterations, 16-byte salt, composite
  self-describing string, constant-time comparison.
* `Security/JwtTokenService` — issues the access token with `token_type = "access"`, `roles`, `name`
  and `sub` claims.
* `Security/SecureTokenGenerator` — 32 CSPRNG bytes as Base64Url, plus SHA-256 hashing for storage.
* `Security/ImageContentValidator` — the in-house decoder (see §5).
* `Persistence/DatabaseInitializer` — applies migrations and seeds the reviewer plus demo applications.
  Isolated in its own class so it can be disabled by configuration in a real deployment.

### Api

A thin shell. Controllers bind, delegate and translate results into HTTP; they contain no business
logic and no `DbContext`.

* `Program.cs` — options binding, fail-fast signing-key validation, layer registration, JSON
  conventions, ProblemDetails, JWT bearer with `token_type` enforcement, the `DashboardAccess` policy,
  rate limiting, CORS, Swagger, health checks, the middleware pipeline and the startup initialiser.
* `Middleware/GlobalExceptionHandler` — an `IExceptionHandler` that maps the typed domain exceptions to
  RFC 7807 documents with a `traceId`.
* `Middleware/CorrelationIdMiddleware` — accepts or generates `X-Correlation-Id`, pushes it into the
  Serilog `LogContext`, and echoes it on the response.
* `Filters/ValidationFilter` — a FluentValidation action filter that produces a field-keyed `errors`
  object and short-circuits with `400`.
* `wwwroot/` — the dashboard, served as static files.

---

## 3. Dependency flow at runtime

The compile-time arrows and the runtime call chain are different things, and conflating them is the
usual source of "Clean Architecture" projects that still cannot be tested. At runtime a request walks
straight down through every layer:

```
Client
  → Rate limiter              (fixed window per IP)
  → Authentication            (JWT signature, issuer, audience, lifetime, token_type)
  → Authorization             (policy: DashboardAccess requires the DashboardViewer role)
  → Controller                (bind, delegate)
  → FluentValidation filter   (shape: required, length, range, format)
  → Application service       (use case, policy)
  → Domain entity             (invariants, state machine)
  → Repository                (query composition)
  → EF Core / Npgsql          (SQL, transactions, concurrency)
  → PostgreSQL
```

At compile time the arrows point the other way: `Api → Application → Domain`, and
`Infrastructure → Application → Domain`. `Api` also references `Infrastructure`, but only to register
implementations in the composition root — no controller ever names a concrete infrastructure type.

---

## 4. Key flows

### Login

1. `ValidationFilter` checks that `username` and `password` are present.
2. `AuthService` normalises the username (upper-case) and asks `IUserRepository` for the user.
3. If the user is missing, a **dummy** PBKDF2 derivation runs against a fixed hash so the response time
   matches the wrong-password path.
4. Otherwise `IPasswordHasher.Verify` compares in constant time.
5. On failure, both paths return the same `401` body: `"Invalid username or password."`.
6. On success, `IJwtTokenService` issues a 15-minute access token, `SecureTokenGenerator` produces a
   7-day opaque refresh token, only its SHA-256 hash is persisted, and `LastLoginAt` is recorded.

### Refresh with replay detection

1. The presented token is hashed and looked up by `token_hash`.
2. Unknown → `401`. Expired → `401`. Already revoked → **replay**: `RevokeAllForUserAsync` revokes every
   token for that user in one call, then `401`.
3. Otherwise the token is revoked with `replaced_by_hash` pointing at the new token, and a fresh pair is
   returned.

Revoking the whole family is the important detail. Rejecting only the replayed token would leave the
attacker holding a valid successor; revoking everything forces both parties to re-authenticate, which
turns an invisible hijack into a visible event.

### Image upload

1. The multipart body is bounded at 5 MB while streaming; exceeding it yields `413`.
2. `ImageContentValidator` buffers the remainder and checks the magic bytes (`89 50 4E 47 0D 0A 1A 0A`
   for PNG, `FF D8 FF` for JPEG).
3. It then performs a structural decode: for PNG, the chunk table is walked, every chunk CRC-32 is
   verified over `type + data`, `IHDR` must be first with length 13, at least one `IDAT` must exist and
   `IEND` must be present; for JPEG, the marker chain is walked (skipping fill bytes and standalone
   markers) to a `SOF0`–`SOF15` frame header and a `SOS` marker, with `FF D9` required at the end.
4. Dimensions are read from the header and rejected if either edge exceeds 12 000 px — a decompression
   bomb guard.
5. `ImageService` creates the `ApplicationImage` entity, which re-checks the size ceiling, and the
   repository persists the bytes as `bytea`.

### Status transition

1. `ApplicationService` loads the application or throws `NotFoundException`.
2. `ApplicationStatusTransitions.TryParseName` resolves the requested status by name only.
3. `InsuranceApplication.ChangeStatus` consults `AllowedFrom`; an illegal move throws
   `BusinessRuleException` **before** any mutation, so the tracked entity is left untouched.
4. `IUnitOfWork.SaveChangesAsync` commits. Because `xmin` is the concurrency token, a concurrent update
   surfaces as a `DbUpdateConcurrencyException` rather than a lost write.

---

## 5. Decisions worth defending

**The image decoder is hand-written.** The requirement is that a file must *actually decode*, not
merely carry the right header. ImageSharp moved to a licence that is restrictive for commercial use,
and SkiaSharp/System.Drawing.Common bring native binaries that bloat a slim container. The validator
walks real structures and verifies real CRCs, which is enough to reject a PDF renamed to `.jpg`, a
truncated upload, or a payload with a flipped byte — and it lets the API enforce a pixel ceiling. The
trade-off is that it validates structure rather than reconstructing pixels, which is the correct
boundary for an upload gate.

**`xmin` as the concurrency token.** PostgreSQL already exposes each row's transaction ID. Mapping it
gives optimistic concurrency with no extra column and no extra index, and nothing to forget in a new
code path. The alternative — a hand-maintained `int version` — costs a migration and a write per update.

**Status is bound by name, not ordinal.** `Enum.TryParse` accepts `"1"`, `"-1"` and `"3.0"`, which
would let a client select a status by position in the enum. `TryParseName` rejects anything that is not
purely alphabetic first, so `status=1` is a `400` instead of a silent `Underwriting`.

**Only the refresh-token hash is stored.** A refresh token is a bearer credential with a 7-day life. A
read-only database compromise would otherwise hand over live sessions. SHA-256 is sufficient because
the token is 32 bytes of CSPRNG output — there is no dictionary to attack — and lookup remains a single
indexed equality.

**Automatic migration on startup.** It makes a fresh clone runnable with one command, which matters for
a review exercise. The initialiser is a separate class precisely so a production pipeline can gate it.

**No AutoMapper, no MediatR.** Mapping is a handful of explicit projections, which keeps the data flow
readable and removes two reflection-heavy dependencies. There is a single consumer per use case, so a
mediator would add indirection with nothing to justify it.

---

## 6. Known limitations

* The rate limiter partitions on `RemoteIpAddress`, which is the proxy address behind a load balancer;
  a real deployment needs forwarded-headers handling.
* `RequireHttpsMetadata` is disabled because the test environment runs over plain HTTP. Enable it behind
  TLS.
* Images are stored in `bytea`, as the specification requires. A production system handling many large
  files would move to object storage and keep only a pointer.
* There is no email verification or password-reset flow, as neither is in scope.
* The dashboard is read-only and public by design; all mutations require a bearer token.
