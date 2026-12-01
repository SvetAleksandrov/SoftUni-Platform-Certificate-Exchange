# SecureCert Portal — Architecture & Control Boundaries

> The following describes the implemented coursework prototype, not a production deployment.

## Overview

SecureCert Portal is a server-rendered **ASP.NET Core MVC/.NET 8** web app for submission and review of **public** SSL/TLS certificates. The main business actors are an **Admin** and a **Client** belonging to one active organization.

```mermaid
flowchart LR
    Client[Client account] --> MVC[ASP.NET Core MVC / Razor]
    Admin[Administrator] --> MVC
    MVC --> Identity[ASP.NET Core Identity cookies and roles]
    MVC --> Validation[X.509 file and hostname validation]
    MVC --> EF[EF Core DbContext]
    EF --> SQL[(SQL Server / LocalDB)]
    Validation --> Files[(Private local file storage)]
    MVC --> Files
    EF --> Audit[(CertificateAuditEvent records in SQL)]
```

The diagram is logical: audit events are EF Core entities stored **in the same SQL database**, not a separate audit service.

## Request flow

1. **Authentication** — ASP.NET Core Identity authenticates using a password hash and issues a cookie. No public registration is provided. On first login, the `MustChangePassword` flag prevents normal navigation until the password is changed. The development Admin is seeded from User Secrets.
2. **Authorization** — MVC controllers restrict administrative actions to `Admin`. Client certificate queries use the authenticated user's `OrganizationId` and verify the organization is active. The server enforces tenant isolation even when a Client forges IDs in a URL or POST.
3. **Submission** — an authorized user enters a target hostname and uploads one public `.cer`, `.crt` or `.pem` file of at most **256 KB**. Validation checks parsing, validity period, DNS hostname match including SAN, and server-authentication EKU when applicable. It rejects private keys.
4. **Storage** — the public certificate is placed outside `wwwroot`; SQL stores a storage key plus metadata. The authorized `Download` action serves the file. The storage location is local to the application account, **not object storage**.
5. **Review** — Admin approves/rejects a submitted certificate. Status transition, unique review, and audit event are protected by SQL transactions and database constraints. Concurrent competing decisions cannot both succeed.
6. **History** — certificate submission and review actions are recorded as `CertificateAuditEvent`. Records can outlive a removed unreviewed submission; deletion/reassignment of a referenced user or organization is prohibited in the relevant MVC flows.
7. **Concurrent edits** — SQL Server `rowversion` rejects outdated edit forms on Organization and CertificateSubmission, returning HTTP 409 instead of silently overwriting others' changes.

## Main entities

| Entity | Responsibilities |
| --- | --- |
| `Organization` | Client organization, registration number and active state, version token |
| `ApplicationUser` | ASP.NET Identity identity + profile, role links, optional organization and initial-password-change flag |
| `CertificateSubmission` | Hostname, organization/uploader IDs, metadata, storage key, status, timestamps and version token |
| `CertificateReview` | Single review decision and comment for a submission (unique submission index) |
| `CertificateAuditEvent` | Actor, event type, organization, hostname, UTC time and optional submission ID |

**Statuses:** `Draft`, `Submitted`, `UnderReview`, `Approved`, `Rejected`. In the current UI successful uploads are recorded as `Submitted`; approval and rejection are the final review decisions.

## Reliability and security controls

- ASP.NET Core Identity, roles, HTTPS in local launch configuration, anti-forgery tokens on state-changing forms.
- Query-level Client organization separation; admin-only review and organization/user management.
- Narrow upload allowlist, strict size limit and X.509 parsing.
- Filenames are not exposed as direct public URLs.
- Atomic review and audit write, unique review index, audit deletion restrictions, and optimistic concurrency.
- Live filter UI uses fetch/debounce/cancellation; results are still computed server-side.

## Explicit non-goals and remaining work

- **No** Active Directory/Entra ID integration or self-registration.
- **No** automated invitation emails through the corporate mail gateway.
- **No** browser/OS trust-chain or CRL/OCSP revocation guarantees.
- **No** production hosting hardening, centralized secrets, high-availability file storage, backup/retention operations, enterprise monitoring or security assessment.
- Current audit history exists in the DB, but no complete audit-reporting/search UI is claimed.
- Visual screenshots are evidence, not an unconditional automated pixel-diff baseline.

See [README](../README.md), [testing instructions](../TESTING-ADVANCED.md), and the [demo script](DEMO-SOFTUNI.md).
