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

Сценарии: live search/debounce, отмяна на остарели заявки, sort, group, refresh, CRUD форми, ролеви ограничения, пагинация, адаптивен изглед и реална Identity автентикация (cookie Login/Logout, принудителна смяна на парола, изтекла сесия). Проверяват се няколко viewport размера, включително 320 px. Снимките се записват под `bin/Debug/net8.0/VisualResults`.

**Важно:** повечето браузърни тестове използват тестов authentication handler. Отделните `RealIdentityBrowserTests` използват истински Identity роли, хеширани пароли и cookies с изолирана база. Това не е production deployment тест.

**Важно:** Screenshot файловете сами по себе си не са pixel-regression тест. Референтните снимки се одобряват ръчно от същата OS/browser среда. Само когато има одобрени `VisualBaselines`, включи `SECURECERT_CHECK_VISUAL_BASELINES=1`; сравняването е byte-for-byte и може да е чувствително към шрифтове, OS и браузърен build. За бъдещо развитие е за предпочитане image diff с допуск за разлика.

Избирай браузър чрез `SECURECERT_E2E_BROWSER=chromium|firefox|webkit`, след като инсталираш избрания енджин.

## 3. Testcontainers + SQL Server

Нужни са работещ Docker Desktop, Linux containers и достатъчно RAM за SQL Server 2022 контейнера:

```powershell
docker info
dotnet test ".\SecureCertPortal.SqlServer.Tests\SecureCertPortal.SqlServer.Tests.csproj"
```

Контейнерите са временни и **не използват реалната SQL Server база**. Проверяват EF Core MigrateAsync, ограниченията, единствен Review, запазването на Audit и rollback.

Освен DB-level unique Review проверката вече има HTTP тестове с два конкурентни Admin (Approve/Reject и двойно Approve), както и проверки за остарели форми на Organizations и Certificates чрез реален SQL Server `rowversion`. При конфликт приложението връща HTTP 409 и не презаписва данните.

## 4. GitHub Actions

- `.github/workflows/dotnet-tests.yml`: основен xUnit пакет (автоматично)
- `.github/workflows/e2e-browser-tests.yml`: Playwright (автоматично)
- `.github/workflows/sqlserver-integration-tests.yml`: SQL Server (автоматично при промяна на релевантния код или ръчно от Actions → Run workflow)

При локални проблеми изпрати целия failing test и stack trace. Не приемаме резултат за успешен, преди да се изпълни. **Проверявай трите workflow-а на последния commit**, а не само успешни изпълнения на по-стари commits. xUnit, Playwright и SQL Server тестовете могат да имат различни тригери. Документите не заменят зелен CI резултат.

## 5. EF Core RowVersion migration

След `Git → Pull` изпълни миграцията върху локалната **development** база (не за production):

```powershell
dotnet ef database update --project ".\\SoftUni Platform Certificate Exchange\\SoftUni Platform Certificate Exchange.csproj"
```

Алтернатива във Visual Studio: **Tools → NuGet Package Manager → Package Manager Console → Update-Database** с избран уеб проект.

Миграцията `AddOptimisticConcurrencyRowVersion` добавя SQL Server `rowversion` колони към `Organizations` и `CertificateSubmissions`. И двете Edit форми ги изпращат като hidden Base64 стойности. Остарялата версия се отхвърля с HTTP 409 вместо да презаписва чужди промени.

**Не е нужен Docker локално**: SQL Server Testcontainers тестовете могат да се изпълнят в GitHub Actions.

## 6. Последна проверка преди защита

1. `Git → Pull`, `Build → Rebuild Solution` и `Update-Database` (в development базата).
2. Отвори **Actions** и провери xUnit + Playwright за **последния commit**.
3. Стартирай SQL Server workflow ръчно от **Actions → Run workflow → master**, ако последният commit не е предизвикал SQL Server проверка.
4. Провери в реалния браузър Login → Create Organization → Create Client → Change Password → Upload → Review → Download → Logout.
5. Използвай само измислени организации, тестови имейли и публични тестови сертификати. Никакви частни ключове, реални клиенти или credentials в screenshots и документация.

Подробният сценарий е в [`docs/DEMO-SOFTUNI.md`](docs/DEMO-SOFTUNI.md).
