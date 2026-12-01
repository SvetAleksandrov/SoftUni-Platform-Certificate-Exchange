# SecureCert Portal — Wiki Home

Welcome to the documentation of **SecureCert Portal**, an ASP.NET Core MVC coursework project inspired by a real business requirement: structured exchange and review of public SSL/TLS certificates between clients and internal operations teams.

> This repository is a **coursework prototype**. It is not a production certificate-authority, ACME renewal service, trust-chain validator, or corporate identity integration.

## What problem does the portal solve?

Email-based certificate exchange lacks a consistent account of **who submitted what, for which hostname, from which organization, when, and what decision was taken**. SecureCert Portal gives an Admin-managed client onboarding process, a Client upload flow, certificate metadata, role-based review and an audit trail.

## Core workflows

1. **Admin onboarding:** create an organization and Client accounts; distribute a one-time-shown temporary password through an appropriate secure channel.
2. **First access:** Client signs in and must change the temporary password before accessing normal features.
3. **Certificate intake:** Client uploads a public `.cer`, `.crt` or `.pem` file (max **256 KB**) for a specified hostname; the portal validates basic X.509 properties.
4. **Review:** Admin decides **Approved** or **Rejected**, records a comment and leaves a review/audit record.
5. **Follow-up:** Client sees the status of **their own active organization** and can download only authorized public certificate files.
6. **Operations:** searchable, sortable, grouped, paginated lists; responsive layouts and role-specific dashboard.

## Roles

| Area | Admin | Client |
| --- | --- | --- |
| Organizations & Client accounts | Create/manage | No access |
| Certificate list | All organizations | Own active organization |
| Upload | Yes | Own active organization |
| Review/approve/reject | Yes | No |
| Metadata and authorized download | Yes | Yes |
| First password change | As configured | Mandatory for new Client accounts |

The restrictions are enforced by the **server**, not merely by hiding UI controls.

## Architecture at a glance

- .NET 8, ASP.NET Core MVC/Razor, Bootstrap, custom CSS and JavaScript.
- ASP.NET Core Identity cookie authentication and role authorization.
- EF Core 8 with SQL Server/LocalDB, migrations and SQL `rowversion`.
- X.509 parsing for public certificate files; files outside `wwwroot`.
- `CertificateSubmission`, `CertificateReview`, `CertificateAuditEvent` with transactional review.

For dependencies, data flow, and safeguards, see **[Architecture](ARCHITECTURE.md)** in the repository.

## Setup and demonstration

Start with the **[README](../README.md)** for environment configuration and local startup. For advanced automated checks, use **[TESTING-ADVANCED.md](../TESTING-ADVANCED.md)**. For the SoftUni walkthrough, follow **[DEMO-SOFTUNI.md](DEMO-SOFTUNI.md)**.

**Local setup summary:** Visual Studio 2022 + .NET 8 + SQL Server LocalDB; configure `SeedAdmin:Email` and `SeedAdmin:Password` using User Secrets; run `Update-Database`; launch via HTTPS.

## Quality and limitations

Testing covers xUnit unit/integration cases, Playwright interactions, browser-based real Identity cookies, SQL Server migrations, authorization, tenant isolation and competing updates. Test statuses must be read from the latest GitHub Actions runs; a test's presence is not proof of a passing run.

**Not implemented:** automatic corporate email notifications, AD integration, automatic certificate rotation, chain/revocation checking, production backup and deployment controls. Never upload private keys or real customer secrets during a demonstration.

---

**Wiki maintenance:** This page is stored in the repository as a **Wiki publishing source**. GitHub's Wiki is separate from the main Git repository; copy/update this content there separately if maintaining the live Wiki.
