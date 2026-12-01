
# SecureCert Portal

## 1. Project Overview

SecureCert Portal is a web-based application designed to centralize and streamline the exchange, validation, review, and management of public SSL/TLS certificates between organizations.

The application was developed as part of the SoftUni ASP.NET Fundamentals and ASP.NET Advanced educational program, addressing a real-world business requirement.

The primary objective is to replace fragmented certificate exchange processes with a structured, traceable, and controlled digital workflow.

## 2. Business Context

Organizations frequently exchange public SSL/TLS certificates to establish and maintain secure communication between their information systems.

Traditional certificate exchange processes often rely on:

- Email communication
- Manual certificate validation
- Shared folders
- Spreadsheets
- Manual tracking of certificate expiration dates
- Limited visibility into certificate review and approval history

These approaches introduce operational complexity and increase the risk of human error.

SecureCert Portal provides a centralized platform where authorized users can submit certificates and administrators can manage their validation, review, and lifecycle.

## 3. Project Objectives

- Centralize public certificate exchange.
- Reduce manual operational activities.
- Improve certificate lifecycle visibility.
- Enforce organization-level data isolation.
- Provide structured certificate review processes.
- Maintain an auditable history of business activities.
- Improve application reliability through automated testing.
- Establish a foundation for future enterprise integrations.

## 4. Technology Stack

| Component | Technology |
|---|---|
| Framework | ASP.NET Core MVC |
| Runtime | .NET 8 |
| Programming Language | C# |
| Database | Microsoft SQL Server |
| ORM | Entity Framework Core |
| Authentication | ASP.NET Core Identity |
| Frontend | Razor Views |
| UI Framework | Bootstrap |
| Client-side Logic | JavaScript |
| Automated Testing | xUnit and Browser Tests |
| Version Control | Git |
| Repository | GitHub |
| Continuous Integration | GitHub Actions |
| Development Environment | Visual Studio |

## 5. User Roles

### Administrator

Administrators are responsible for managing the platform and reviewing submitted certificates.

Main capabilities:

- Create and manage organizations.
- Create and manage client users.
- Associate users with organizations.
- Access submitted certificates across organizations.
- Review certificate submissions.
- Manage certificate review decisions.
- Access certificate audit information.
- Search, filter, sort, and organize administrative data.

### Client User

Client users represent registered organizations.

Main capabilities:

- Authenticate using an assigned account.
- Change their temporary password during initial onboarding.
- Submit public SSL/TLS certificates.
- Access permitted certificate information.
- Track certificate submission and review status.
- Access data associated with their own organization, subject to authorization rules.

Client users cannot access administrative functionality or unauthorized organizational data.

## 6. Core Business Modules

### 6.1. Organization Management

Provides centralized administration of registered organizations.

Features include:

- Organization creation and editing
- Organization status management
- User association
- Search and filtering
- Sorting and grouping
- Structured administrative views

### 6.2. User Management

Provides controlled administration of application users.

Features include:

- Administrator-managed user onboarding
- Organization assignment
- Randomly generated temporary passwords
- Mandatory initial password change
- Role-based access
- User profile management
- Search and filtering

### 6.3. Certificate Management

Provides a structured process for exchanging and managing public SSL/TLS certificates.

Features include:

- Certificate file submission
- X.509 certificate processing and validation
- Certificate metadata extraction
- Hostname information
- Certificate validity period
- Submission date tracking
- Certificate status management
- Search, filtering, and sorting

The application is intended for public certificate exchange and does not provide private key management.

### 6.4. Certificate Review

Provides administrators with a controlled certificate review process.

Features include:

- Review of submitted certificates
- Certificate validation information
- Administrative review decisions
- Certificate status updates
- Review history

### 6.5. Certificate Audit

Provides traceability for relevant certificate-related business activities.

The audit functionality supports operational transparency, accountability, and historical review.

### 6.6. Dashboard and User Interface

The application provides role-oriented navigation and dashboards.

The user interface includes:

- Responsive layouts
- Structured management screens
- Search and filtering capabilities
- Column-based sorting
- Grouping and pagination where applicable
- Responsive tables and cards
- Consistent application navigation

## 7. Business Workflow

1. An administrator registers an organization.
2. The administrator creates an authorized client user.
3. The client user receives initial access credentials through an approved communication process.
4. The client user authenticates and changes the temporary password.
5. The client user submits a public SSL/TLS certificate.
6. The application processes and validates the certificate information.
7. An administrator reviews the submission.
8. The review decision and certificate status are recorded.
9. Relevant certificate activities are available through audit functionality.
10. The client user can track the permitted certificate information.

Certificate deployment to external infrastructure is outside the automated scope of the current application.

## 8. Application Architecture

SecureCert Portal follows the ASP.NET Core MVC architectural pattern, supported by Entity Framework Core and ASP.NET Core Identity.

```text
+----------------------------------+
|        Client / Administrator    |
+----------------+-----------------+
                 |
                 v
+----------------------------------+
|       Razor Views / Bootstrap    |
+----------------+-----------------+
                 |
                 v
+----------------------------------+
|        ASP.NET Controllers       |
+----------------+-----------------+
                 |
                 v
+----------------------------------+
| Business Logic and Validation    |
+----------------+-----------------+
                 |
                 v
+----------------------------------+
| Entity Framework Core / Identity |
+----------------+-----------------+
                 |
                 v
+----------------------------------+
|       Microsoft SQL Server       |
+----------------------------------+
```

The application separates presentation, request processing, business rules, authentication, and data persistence.

## 9. Data Model

The core business domain includes:

| Entity | Responsibility |
|---|---|
| Organization | Represents a registered organization |
| ApplicationUser | Represents an authenticated application user |
| OrganizationUser | Represents an organization-user association |
| CertificateSubmission | Represents a submitted certificate |
| CertificateReview | Represents a certificate review record |
| CertificateAuditEvent | Represents a certificate-related audit event |

Entity relationships and database persistence are managed through Entity Framework Core.

## 10. Application Security

Security is a fundamental component of SecureCert Portal.

Implemented security mechanisms include:

### Authentication and Authorization

- ASP.NET Core Identity
- Role-based authorization
- Administrator and Client User separation
- Protected application functionality
- Controlled user onboarding
- Mandatory initial password change

### Organization-Level Data Isolation

Access to organizational information is restricted according to the authenticated user's permissions.

The application applies authorization rules to prevent unauthorized cross-organization access.

### Certificate Security

- Public certificate processing
- Certificate validation
- Controlled certificate file handling
- Certificate storage outside the publicly accessible web directory

### Application Protection

- Server-side input validation
- Anti-forgery protection
- Controlled error handling
- Authorization checks
- Secure configuration practices

Sensitive production configuration must be managed outside the source code repository.

The current implementation is an educational application and is not presented as an independently certified production security solution.

## 11. Concurrency Management

SecureCert Portal implements optimistic concurrency protection using Entity Framework Core and RowVersion.

This mechanism helps prevent unintended overwriting of data when multiple authorized users attempt to modify the same protected record.

Concurrency handling improves:

- Data consistency
- Multi-user reliability
- Protection against lost updates
- Administrative workflow integrity

## 12. Automated Testing and Quality Assurance

The project includes automated tests designed to verify business functionality, authorization, security behavior, and application reliability.

### Automated Test Coverage

- Organization management
- User management
- Certificate management
- Certificate validation
- Certificate review
- Authorization
- Organization-level data isolation
- Authentication workflows
- Password change workflows
- Concurrency behavior
- Browser-based user scenarios

### Testing Approach

The application combines automated .NET tests with browser-based functional scenarios.

GitHub Actions supports continuous integration and automated verification of the application.

The latest execution results are available in the repository's Actions section:

https://github.com/SvetAleksandrov/SoftUni-Platform-Certificate-Exchange/actions

## 13. Local Development Setup

### Prerequisites

- Visual Studio
- .NET 8 SDK
- Microsoft SQL Server or SQL Server LocalDB
- Git

### Step 1: Clone the Repository

```bash
git clone https://github.com/SvetAleksandrov/SoftUni-Platform-Certificate-Exchange.git
```

### Step 2: Open the Solution

Open the solution file in Visual Studio:

```text
SoftUni Platform Certificate Exchange.sln
```

### Step 3: Restore Dependencies

```bash
dotnet restore
```

### Step 4: Configure the Database

Configure the DefaultConnection connection string for the local SQL Server environment.

Use .NET User Secrets or another appropriate configuration mechanism for sensitive development configuration.

### Step 5: Apply Database Migrations

Open the Package Manager Console and execute:

```powershell
Update-Database
```

Ensure that the correct startup project and database configuration are selected.

### Step 6: Build the Application

```bash
dotnet build
```

### Step 7: Run the Application

Start the application through Visual Studio.

Use the configured administrator account to initialize and manage organizations and client users.

### Step 8: Execute Automated Tests

```bash
dotnet test
```

Browser-based tests may require additional environment configuration and browser dependencies according to the test project and CI workflow.

## 14. Educational Scope

The project demonstrates practical knowledge acquired through the SoftUni ASP.NET educational program.

Key competencies include:

- ASP.NET Core MVC development
- Relational database design
- Entity Framework Core
- ASP.NET Core Identity
- Authentication and authorization
- Role-based access control
- Business workflow implementation
- Data validation
- File processing
- Responsive web design
- Error handling
- Optimistic concurrency
- Automated testing
- Continuous integration
- Git-based version control
- Technical documentation

## 15. Future Development

SecureCert Portal is designed with opportunities for further development beyond its current educational scope.

Potential enterprise enhancements include:

- Active Directory integration
- Enterprise identity provider integration
- Single Sign-On
- Automated email notifications through a corporate mail gateway
- Automated certificate expiration reminders
- Expanded support for certificate file formats
- External system integrations through APIs
- Certificate deployment automation
- Advanced reporting and operational dashboards
- Centralized enterprise monitoring
- Containerization and production deployment
- Advanced security monitoring

These capabilities are future development opportunities and are not represented as implemented features of the current version.

## 16. Project Limitations

The current application focuses on certificate exchange, review, and management.

It does not operate as:

- A Certificate Authority (CA)
- An automated certificate issuance platform
- A private key management system
- A complete enterprise Public Key Infrastructure (PKI)
- An automated production certificate deployment platform

Enterprise production adoption would require additional infrastructure, security assessment, operational procedures, and organizational approvals.

## 17. Repository

GitHub:

https://github.com/SvetAleksandrov/SoftUni-Platform-Certificate-Exchange

Additional business and technical documentation is available through the repository Wiki.

## 18. Author

Svetoslav Aleksandrov

Developed as part of the SoftUni ASP.NET educational program.

## 19. Conclusion

SecureCert Portal demonstrates how a real-world operational requirement can be translated into a structured, secure, and maintainable web application.

The project combines business process understanding, software engineering, application security, database management, and automated quality assurance.

Its architecture and implemented functionality provide a foundation for future development into a broader enterprise certificate exchange and lifecycle management platform.
