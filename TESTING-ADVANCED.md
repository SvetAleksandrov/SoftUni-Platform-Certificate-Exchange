# SecureCert Portal — Advanced Testing

Трите групи са отделни, за да могат да се изпълняват независимо.

## 1. xUnit (SQLite, Unit + HTTP integration)

```powershell
dotnet test ".\SoftUni_Platform_Certificate_Exchange.Tests\SoftUni_Platform_Certificate_Exchange.Tests.csproj" --collect:"XPlat Code Coverage"
```

Тестовете използват in-memory SQLite, test authentication и нямат нужда от production данни.

## 2. Playwright — истински браузър

Предпоставка: .NET 8 SDK. От корена на repository:

```powershell
dotnet build ".\SecureCertPortal.E2E.Tests\SecureCertPortal.E2E.Tests.csproj"
pwsh ".\SecureCertPortal.E2E.Tests\bin\Debug\net8.0\playwright.ps1" install chromium
dotnet test ".\SecureCertPortal.E2E.Tests\SecureCertPortal.E2E.Tests.csproj"
```

Ако `pwsh` не е инсталиран, инсталирай PowerShell 7 или използвай `powershell` за локалния `playwright.ps1`.

Сценарии: live search/debounce, отмяна на остарели заявки, sort, group, refresh, CRUD форми, ролеви ограничения, пагинация и три viewport размера. Снимките се записват под `bin/Debug/net8.0/VisualResults`.

**Важно:** Screenshot файловете сами по себе си не са pixel-regression тест. Референтните снимки се одобряват ръчно от същата OS/browser среда. Само когато има одобрени `VisualBaselines`, включи `SECURECERT_CHECK_VISUAL_BASELINES=1`; сравняването е byte-for-byte и може да е чувствително към шрифтове, OS и браузърен build. За бъдещо развитие е за предпочитане image diff с допуск за разлика.

Избирай браузър чрез `SECURECERT_E2E_BROWSER=chromium|firefox|webkit`, след като инсталираш избрания енджин.

## 3. Testcontainers + SQL Server

Нужни са работещ Docker Desktop, Linux containers и достатъчно RAM за SQL Server 2022 контейнера:

```powershell
docker info
dotnet test ".\SecureCertPortal.SqlServer.Tests\SecureCertPortal.SqlServer.Tests.csproj"
```

Контейнерите са временни и **не използват реалната SQL Server база**. Проверяват EF Core MigrateAsync, ограниченията, единствен Review, запазването на Audit и rollback.

Concurrency тестът доказва уникалността на Review запис при конкурентни INSERT-и на DB ниво. Той **не доказва**, че паралелните HTTP POST към Review са атомарни — за това е нужен допълнителен сценарий с два администратора срещу един SQL Server backend.

## 4. GitHub Actions

- `.github/workflows/dotnet-tests.yml`: основен xUnit пакет (автоматично)
- `.github/workflows/e2e-browser-tests.yml`: Playwright (автоматично)
- `.github/workflows/sqlserver-integration-tests.yml`: SQL Server (ръчно от Actions → Run workflow)

При локални проблеми изпрати целия failing test и stack trace. Не приемаме резултат за успешен, преди да се изпълни.
