# SecureCert Portal — Final Release / Defense Checklist

Използвай този списък **преди предаване**, не като автоматична декларация за готовност.

## Код и среда

- [ ] `master` съдържа версията, която реално ще демонстрираш; направен е `Git Pull`.
- [ ] `Build → Rebuild Solution` е успешен, без неразбрани грешки.
- [ ] `Update-Database` е изпълнен върху локалната development база (включително миграцията за `RowVersion`).
- [ ] `SeedAdmin` данните са в **User Secrets**, не в Git.
- [ ] Порталът се стартира по HTTPS и Login функционира.

## Автоматизирани тестове

- [ ] xUnit workflow: **success за последния commit**.
- [ ] Playwright workflow: **success за последния commit**, включително RealIdentityBrowserTests.
- [ ] SQL Server workflow: **success** върху съответния код; ако не е стартирал от push, пусни `Run workflow` от Actions.
- [ ] Ако някой тест не минава, запиши име, грешка и връзка към CI run; не твърди 100% покритие.
- [ ] Наличните screenshots са прегледани поне на desktop, tablet и mobile.

## Бизнес демонстрация

- [ ] Има два тестови клиента (организации), два Client акаунта и Admin.
- [ ] При създаване на Client временната парола се показва само веднъж.
- [ ] Client е принуден да смени паролата при първи Login.
- [ ] Успешен upload с подходящ **публичен** сертификат.
- [ ] Неуспешен upload при грешен hostname/невалиден формат.
- [ ] Admin Review с видим краен статус и Review History.
- [ ] Client не може да види сертификат от друга организация.
- [ ] Logout прекратява достъпа до защитените екрани.
- [ ] Search/Sort/Group/Pagination работят без нежелан хоризонтален скрол.

## Сигурност и съдържание

- [ ] Няма реални клиентски данни, пароли, частни ключове или .pfx/.p12 файлове.
- [ ] Демонстрационните email адреси и hostnames са измислени.
- [ ] README ясно разграничaва MVP и бъдещи corporate интеграции.
- [ ] Не представяме `X.509 basic validation` като `CA trust/OCSP validation`.
- [ ] README, Wiki source, архитектура и demo script съвпадат с кода.
- [ ] При въпрос за некоригирани дефекти ги назоваваме конкретно и показваме тестовете.

## Предаване

- [ ] README съдържа инструкции за стартиране и тестове.
- [ ] Линкът към GitHub repository е изпробван.
- [ ] Има подготвен резервен сценарий без Internet, ако GitHub не се отваря.
- [ ] Можеш да обясниш `Identity`, `EF Core`, `Tenant isolation`, `Audit`, `RowVersion` и `Review transaction` без слайдове.
