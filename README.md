# RecipeShare API

Початковий Web API для платформи обміну кулінарними рецептами на ASP.NET Core з SQLite.

## Вимоги

- .NET 10 SDK

## Запуск

```powershell
dotnet restore
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Data Source=recipes.Development.db" --project RecipeShare.csproj
dotnet user-secrets set "Geoapify:ApiKey" "<your-geoapify-api-key>" --project RecipeShare.csproj
dotnet user-secrets set "Jwt:Secret" "<random-32-plus-byte-secret>" --project RecipeShare.csproj
dotnet run
```

У середовищі розробки документація Swagger доступна за адресою `/swagger`.
Перевірити стан API можна запитом `GET /api/health`.

## Моделі

- `Category` — категорія рецептів.
- `Recipe` — рецепт із описом, інгредієнтами, інструкціями, часом приготування та категорією.
- `User` — обліковий запис із нормалізованими логіном та email; пароль зберігається лише як хеш.
- `UserFavoriteRecipe` — зв’язок користувача з обраним рецептом.

Локальний рядок підключення зберігається в User Secrets, а не в `appsettings.Development.json`. Для Staging і Production задайте `ConnectionStrings__DefaultConnection` через секрети середовища виконання.

## API реєстрацій і рецептів

Фронтенд обслуговується цим самим ASP.NET Core застосунком із `wwwroot` і викликає API відносними URL, тому запити є same-origin і окрема CORS-політика не потрібна.

- `POST /api/registrations` — створити акаунт за `Username`, `Email`, `Password`; відповідь із `Registration` та `JobId` встановлює HttpOnly cookie і запускає фонове надсилання підтвердження.
- `GET /jobs/{id}` — отримати стан фонового надсилання (`Pending`, `Processing`, `Done`, `Failed` або `Cancelled`); для невідомого `id` повертається `404 Problem Details`.
- `POST /api/registrations/login` — увійти за `Login` (ім’я або email) і `Password`.
- `GET /api/registrations/me` — отримати поточний акаунт (`204`, якщо сесії немає); `POST /api/registrations/logout` — завершити сесію.
- `GET /api/recipes` — публічний список із параметрами `Page`, `PageSize` (1–100), `Search`, `CategoryId`, `SortBy` (`title`, `categoryName`, `cookingTimeInMinutes`) та `Order` (`asc`, `desc`). Відповідь містить `Items`, `Page`, `PageSize`, `TotalCount`; елементи — `AuthorUsername`, `FavoriteCount` і `IsFavorite` разом із даними рецепта.
- `GET /api/recipes/mine` — рецепти поточного користувача.
- `GET /api/recipes/favorites` — обране поточного користувача.
- `POST /api/recipes/{id}/favorite` і `DELETE /api/recipes/{id}/favorite` — додати або прибрати рецепт з обраного.
- `GET /api/recipes/{id}` — деталі рецепта з категорією.
- `POST /api/recipes` — створити рецепт від імені поточного користувача.
- `PUT /api/recipes/{id}` — оновити рецепт; `POST /api/recipes/{id}/cover` — завантажити обкладинку (поле `file` у `multipart/form-data`). Обидві операції доступні лише автору.
- `GET /api/recipes/{id}/cover` — отримати зображення обкладинки (`image/jpeg` або `image/png`).
- `GET /api/categories` — отримати категорії.

Для геокодування необов'язкової адреси рецепта вкажіть `Geoapify__ApiKey` у змінних середовища; endpoint налаштовується через `Geoapify__BaseUrl`. Таймаут і позитивний/негативний кеш мають безпечні значення за замовчуванням.

Некоректні DTO та параметри запиту повертають `400`. Помилки API повертаються як RFC Problem Details (`application/problem+json`), зокрема `404` для відсутнього ресурсу, `409` для конфлікту, `422` для порушення доменних правил і `500` для неочікуваних помилок. Відповідь містить `traceId`; помилки валідації можуть містити `errors`.

Міграція користувачів призначає наявним рецептам системного автора `RecipeShare`; нові акаунти та рецепти зберігаються окремо. У production cookie передається лише через HTTPS.

Для створення або оновлення схеми локальної SQLite-бази застосуйте міграції:

```powershell
dotnet tool restore
dotnet ef database update
```

## Тести та покриття

Інтеграційні тести використовують Testcontainers із PostgreSQL і міграції EF Core. Для них потрібен запущений Docker; стан БД очищається перед кожним тестом. Додатковий file-backed SQLite workflow можна запускати без Docker.

Команда нижче запускає unit та SQLite workflow тести й завершується помилкою, якщо line coverage нижче 80%:

```powershell
dotnet test RecipeShare.Tests/RecipeShare.Tests.csproj --filter "FullyQualifiedName~RecipeShare.Tests.Unit|FullyQualifiedName~ApiWorkflowTests|FullyQualifiedName~AuthEndpointsTests|FullyQualifiedName~AuthorizationEndpointsTests|FullyQualifiedName~SecurityAndOAuthTests" /p:CollectCoverage=true
```

## Оптимізація запитів та індекси (Практична робота 11)

### Підготовка набору даних для вимірювань (`PerformanceDataSeeder`)

Клас `PerformanceDataSeeder` (`Infrastructure/Persistence/PerformanceDataSeeder.cs`) призначений **лише для середовища `Development`** (у інших середовищах запуск із `PerformanceSeed:Enabled=true` завершується `InvalidOperationException`). Він створює 10 категорій із префіксом `"Performance data "` та 100 000 рецептів пакетами по 2 000 із `ChangeTracker.Clear()`, не викликає зовнішній сервіс геокодування Geoapify, вимикає журналювання SQL-команд під час заповнення та виконує `ANALYZE "Recipes";`.

```powershell
# Початкове заповнення (100 000 рецептів)
dotnet run --project RecipeShare.csproj -- --PerformanceSeed:Enabled=true --PerformanceSeed:RecipeCount=100000 --PerformanceSeed:BatchSize=2000

# Заміна раніше згенерованих тестових даних без видалення звичайних рецептів
dotnet run --project RecipeShare.csproj -- --PerformanceSeed:Enabled=true --PerformanceSeed:RecipeCount=100000 --PerformanceSeed:BatchSize=2000 --PerformanceSeed:Reset=true
```

### Форми запитів та складені індекси

Для `GET /api/recipes` найважливішими є вибірки з фільтрацією за `CategoryId` або без неї та сортуванням за `Title` чи `CookingTimeInMinutes` зі стабільним tie-breaker `Id` і пагінацією (`LIMIT`/`OFFSET`). Міграція `AddRecipeQueryIndexes` (`Data/Configurations/RecipeConfiguration.cs`) замінює одиничний convention-індекс `IX_Recipes_CategoryId` на складені B-tree індекси:

- `IX_Recipes_CategoryId_Title_Id` (`"CategoryId", "Title", "Id"`) — обслуговує `WHERE "CategoryId" = ? ORDER BY "Title", "Id" LIMIT ...` та покриває перевірку `CategoryId` за правилом лівого префікса;
- `IX_Recipes_CategoryId_CookingTimeInMinutes_Id` (`"CategoryId", "CookingTimeInMinutes", "Id"`) — обслуговує `WHERE "CategoryId" = ? ORDER BY "CookingTimeInMinutes", "Id" LIMIT ...`;
- `IX_Recipes_Title_Id` (`"Title", "Id"`) — обслуговує загальний каталог `ORDER BY "Title", "Id" LIMIT ...`;
- `IX_Recipes_CookingTimeInMinutes_Id` (`"CookingTimeInMinutes", "Id"`) — обслуговує загальний каталог `ORDER BY "CookingTimeInMinutes", "Id" LIMIT ...`.

### Чотири механізми оптимізації в `RecipeRepository`

1. **Складені індекси** — прибирають повне сканування (`SCAN Recipes` / `Seq Scan`) та окреме сортування (`USE TEMP B-TREE FOR ORDER BY` / `Sort`) у цільових запитах списку.
2. **Проєкція через `Select` після `Skip`/`Take`** — `GetPagedAsync` спочатку обмежує сторінку, а вже потім приєднує `Categories`, `Users` (`INNER JOIN` для обов’язкових FK) та обчислює `FavoriteCount` / `IsFavorite` на стороні БД без `Include(...)`.
3. **`AsNoTracking()`** — вимикає відстеження змін EF Core для всіх запитів читання (`GetCategoriesAsync`, `GetPagedAsync`, `GetByIdAsync`, `GetCoverImagePathAsync`, методів `UserRepository`).
4. **Обмеження сторінки** — `RecipeQueryParameters.PageSize` обмежено `[Range(1, 100)]` (`pageSize=101` повертає `400 Bad Request`).

### Перевірка плану виконання (SQLite / PostgreSQL)

Для локальної SQLite-бази фактичний план перевіряється через `EXPLAIN QUERY PLAN`, а для PostgreSQL — через `EXPLAIN (ANALYZE, BUFFERS)`:

```sql
EXPLAIN QUERY PLAN
SELECT "Id", "Title", "CookingTimeInMinutes", "CategoryId"
FROM "Recipes"
WHERE "CategoryId" = 1
ORDER BY "Title", "Id"
LIMIT 20 OFFSET 0;
```

На вимірюванні 100 000 записів у локальному SQLite (конкретний час залежить від машини, диска й кешу):

- `WHERE "CategoryId" = 1 ORDER BY "Title", "Id" LIMIT 20`: до індексу — `SEARCH ... USING INDEX IX_Recipes_CategoryId` + `USE TEMP B-TREE FOR ORDER BY` (~19.72 мс); після — `SEARCH ... USING INDEX IX_Recipes_CategoryId_Title_Id` без тимчасового сортування (~0.04 мс).
- `ORDER BY "Title", "Id" LIMIT 20`: до індексу — `SCAN Recipes` + `USE TEMP B-TREE FOR ORDER BY` (~24.83 мс); після — `SCAN Recipes USING INDEX IX_Recipes_Title_Id` (~0.02 мс).

> Примітка: пошук підрядка `?search=...` (`Contains` / `LIKE '%...%'`) не прискорюється звичайним B-tree, а `OFFSET` на далеких сторінках та `COUNT(*)` без фільтрів залишаються природними обмеженнями offset-пагінації без зміни HTTP-контракту.

## Архітектура запуску та рефакторинг (Практична робота 12)

Код запуску та повторювані фрагменти впорядковано без зміни HTTP-контракту, статусів, порядку перевірок чи послідовності middleware:

- **Декомпозиція `Program.cs`** (`Api/Configuration/`):
  - `ApiDocumentationExtensions.AddRecipeShareDocumentation` — налаштування OpenAPI/Swagger і підключення XML-коментарів;
  - `ServiceCollectionExtensions.AddRecipeShareServices` — групування реєстрацій (контролери, cookie-аутентифікація, валідація опцій, геокодування, `AppDbContext` із відкладеним читанням рядка підключення через `serviceProvider`, прикладні сервіси);
  - `WebApplicationExtensions.SeedPerformanceDataIfRequestedAsync` і `UseRecipeSharePipeline` — режим заповнення в `Development` і точний порядок middleware (`ExceptionHandlingMiddleware` → `StatusCodePages` → `DefaultFiles` → `StaticFiles` → `Authentication` → Swagger у `Development` → `Authorization` → `MapControllers` → `MapFallback`).
- **Винесення повторюваних дій (DRY / Extract Method)**:
  - `RecipeService`: спільний приватний метод `ValidateAndGeocodeAsync` для `CreateRecipeAsync` та `UpdateRecipeAsync`, а також `RollbackUploadedCoverAsync` у `UploadCoverImageAsync` зі збереженням порядку «перевірка файлу → запис на диск → оновлення БД → відкат у разі помилки».
  - `RecipeRepository`: приватні методи `FindCategoryAsync`, `GetAuthorUsernameAsync`, `ApplyRecipeDetails` та `ToRecipeDto` для усунення дублювання між `AddRecipeAsync` і `UpdateRecipeAsync`.
  - `CoverImageUploadValidator`: іменовані константи `BytesPerMegabyte` і `JpegSignature` замість «магічних чисел».

## Облікові записи, ролі та перевірка пароля через bcrypt

Окрім існуючих маршрутів сесійної автентифікації `/api/registrations`, у проєкті реалізовано облікові записи з ролями та `BCrypt.Net-Next` (`4.2.0`, `workFactor: 12`):

- **Модель та міграція** (`AddUserRolesAndDisplayName`):
  - `UserRole` (`Member`, `Author`, `Admin`) та таблиця `UserRoles(UserId, Role)` зі складеним первинним ключем та зовнішнім ключем на `Users`;
  - у `User` додано `CreatedAt` та необов’язкове поле `DisplayName` (обрізається по краях, до 80 символів; якщо не задано, API повертає `Username`).
- **Валідація та безпека паролів**:
  - `PasswordAttribute` вимагає довжину 8–72 символи лише з латинських літер `A–Z`, `a–z` та цифр `0–9` (щонайменше по одному символу кожного виду);
  - пароль хешується через `BCrypt.Net.BCrypt.HashPassword(..., workFactor: 12)` і ніколи не повертається у відповідях (`AuthUserDto`);
  - для невідомого email у `AuthService.LoginAsync` виконується перевірка проти фіктивного `DummyPasswordHash`, після чого повертається однаковий `401 Unauthorized` (`InvalidCredentialsException` з `Invalid email or password.`);
  - унікальні індекси `IX_Users_NormalizedEmail` та `IX_Users_NormalizedUsername` гарантують захист від конкурентної реєстрації (`409 Conflict`).
- **Маршрути `AuthController`**:
  - `POST /auth/register` — створює обліковий запис із початковою роллю `Member` (ігнорує спроби передати ролі в тілі запиту) і повертає `201 Created` з `AuthUserDto` (токен не видається);
  - `POST /auth/login` — перевіряє email і пароль та повертає `200 OK` із `TokenResponse` (`AccessToken`, `RefreshToken`, `ExpiresIn: 900`) і заголовками `Cache-Control: no-store` / `Pragma: no-cache`, або `401 Unauthorized`;
  - `POST /auth/refresh` — приймає одноразовий `RefreshToken`, обчислює SHA-256 хеш, перевіряє `IsRevoked` і `ExpiresAt`, читає актуальні ролі з БД, виконує ротацію (відкликання старого й збереження нового токена в одному `SaveChangesAsync` із `IsConcurrencyToken()` на `IsRevoked`) та повертає нову пару `TokenResponse`;
  - `POST /auth/logout` (`[Authorize]`) — ідемпотентно відкликає переданий `RefreshToken` лише для поточного користувача через `ExecuteUpdateAsync` і повертає `204 No Content` (уже виданий JWT залишається чинним до завершення свого строку);
  - `GET /auth/me` (`[Authorize]`) — читає `sub`, `email` та `role` із перевіреного Bearer-токена (`CurrentUserDto`) без звернення до БД; без чинного токена повертає `401 Unauthorized` із заголовком `WWW-Authenticate: Bearer`.

## Аутентифікація за допомогою JWT (Практична робота 15)

- **Видача токена** (`JwtTokenService` / `IJwtTokenService`):
  - Підписує JWT алгоритмом `HS256` за секретом із `Jwt:Secret` (мінімум 32 UTF-8 байти, задається поза репозиторієм через `user-secrets` або `Jwt__Secret`), встановлює `iss` (`Jwt:Issuer`), `sub`, `email`, `jti`, `iat`, `nbf`, `exp` (`Jwt:ExpiryMinutes`, за замовчуванням `15` хвилин, без `aud`) та окремий claim `"role"` на кожну роль користувача.
- **Перевірка токена** (`AuthenticationExtensions`):
  - `MapInboundClaims = false`, `NameClaimType = "sub"`, `RoleClaimType = "role"`, `ClockSkew = TimeSpan.Zero`, дозволено лише `HS256`, обов’язкова перевірка `iss`, `nbf`, `exp` і підпису.
  - Суміщено `JwtBearer` (для заголовків `Authorization: Bearer <token>` і викликів без токена з `WWW-Authenticate: Bearer`) та існуючу cookie-сесію браузерного інтерфейсу `/api/registrations/*`.
- **Документація Swagger**:
  - `BearerSecurityOperationFilter` позначає схемою `Bearer` захищені операції (`[Authorize]` без `[AllowAnonymous]`), залишаючи публічне читання рецептів, `/auth/register` та `/auth/login` відкритими.

## Дозволи та перевірка власника ресурсу (Практична робота 17)

- **Каталог дозволів (`Authority` та `RoleAuthorities`)**:
  - `Models/Authority.cs` визначає перелік гранулярних дозволів: `FavoritesManageOwn`, `RecipesReadOwn`, `RecipesCreate`, `RecipesUpdateOwn`, `RecipesCoverOwn`, `RecipesUpdateAny`, `RecipesCoverAny`, `RecipesDeleteAny`, `UsersRolesManage`.
  - `RoleAuthorities.ForRole(UserRole)` відображає ролі у набори дозволів (`Member` → `FavoritesManageOwn`, `RecipesReadOwn`; `Author` → `RecipesCreate`, `RecipesUpdateOwn`, `RecipesCoverOwn`; `Admin` → усі 9 дозволів) із fail-closed гілкою `_ => []`.
  - Під час випуску JWT (`JwtTokenService`) та cookie-сесії (`RegistrationsController`) кожен дозвіл додається як окремий claim `"authority"` (без дублікатів). `GET /auth/me` повертає `Authorities` у `CurrentUserDto`.
- **Політики та перевірка власника (`CurrentActor`, `ForbiddenException`)**:
  - `AuthenticationExtensions` реєструє політику для кожного `Authority`, а також складені політики `"RecipesUpdate"` (`RecipesUpdateOwn` або `RecipesUpdateAny`) і `"RecipesCover"` (`RecipesCoverOwn` або `RecipesCoverAny`).
  - `CurrentActor` (`UserId` + `Authorities`) та `User.ToActor()` передаються в `RecipeService` і `UserRoleService`; `Require(...)` та `RequireOwnerOrAny(...)` викидають `ForbiddenException` (`403 Forbidden` через `ExceptionHandlingMiddleware`) **до** звернень до Geoapify, запису файлів обкладинок або змін у БД.
  - Додано `DELETE /api/recipes/{id}` із політикою `RecipesDeleteAny` (`Admin`), що видаляє рецепт і файл обкладинки.
- **Керування роллю `Author` та видача `Admin`**:
  - `PUT /users/{userId}/roles/{role}` та `DELETE /users/{userId}/roles/{role}` (`UserRolesController`, політика `UsersRolesManage`) ідемпотентно призначають або відкликають лише роль `Author` (`400 Bad Request` для інших ролей, `404 Not Found` для неіснуючого користувача, `204 No Content`).
  - Для первинного призначення ролі `Admin` передбачено CLI-режим:
    ```powershell
    dotnet run --project RecipeShare.csproj -- --GrantAdmin admin@example.com
    ```

## Захист від типових атак, CORS, CSRF та HTTPS 

- **CORS (`Options/CorsOptions.cs`)**:
  - Налаштовується через секцію `Cors:AllowedOrigins` (масив явних HTTP/HTTPS origin-адрес; wildcard `*` заборонений валідацією опцій). За замовчуванням список порожній (fail-closed для сторонніх доменів), оскільки вбудований інтерфейс із `wwwroot` працює за схемою same-origin. За заданих `AllowedOrigins` дозволяються методи `GET`, `POST`, `PUT`, `DELETE`, `OPTIONS` і заголовки `Authorization`, `Content-Type`, `X-XSRF-TOKEN`.
- **Захист від CSRF (`CsrfProtectionMiddleware` і `SecurityController`)**:
  - **Для Bearer JWT API (`/auth/*`, `/api/recipes/*`, `/users/*`)** CSRF не застосовується, адже токен передається явно в заголовку `Authorization: Bearer`, а не надсилається браузером автоматично.
  - **Для cookie-сесій (`RecipeShare.Auth` у `/api/registrations/*` та SPA)**: діють `HttpOnly`, `SameSite=Strict`, `SecurePolicy = Always` поза `Development`, а також `CsrfProtectionMiddleware`, який на небезпечних методах блокує `Sec-Fetch-Site: cross-site` або недовірений `Origin`/`Referer` (`403 ProblemDetails`) і перевіряє anti-forgery токен (`GET /api/security/csrf` → заголовок `X-XSRF-TOKEN` + cookie `RecipeShare.Antiforgery`), інтегрований у `wwwroot/app.js`.
- **HTTPS, HSTS та заголовки безпеки (`SecurityHeadersMiddleware`)**:
  - Поза `Development`/`Testing` увімкнено `UseHsts()` (`MaxAge = 365 днів`, `IncludeSubDomains = true`) та `UseHttpsRedirection()`.
  - Усі відповіді отримують заголовки `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `X-Permitted-Cross-Domain-Policies: none`, `Permissions-Policy: geolocation=(), camera=(), microphone=()` і політику `Content-Security-Policy` (строга `default-src 'none'; frame-ancestors 'none'` для API та обмежена CSP для `wwwroot` і Swagger у `Development`).

## Зовнішня автентифікація (OAuth 2.0), керування секретами та валідація 
- **OAuth 2.0 Authorization Code Flow з PKCE (`ExternalAuthController`, `ExternalAuthService`, `OAuthProviderClient`)**:
  - `GET /auth/external/{provider}/login` генерує одноразовий `state` і пару PKCE (`code_verifier` / `code_challenge` за `S256`), зберігає очікуваний стан у `IMemoryCache` на 5 хвилин і перенаправляє користувача (`302 Found`) на `AuthorizationEndpoint` провайдера (наприклад, `GitHub` або `Google`).
  - `GET /auth/external/{provider}/callback` перевіряє й негайно видаляє одноразовий `state`, обмінює `code` через `TokenEndpoint` із `client_secret` та `code_verifier`, запитує профіль (`UserInfoEndpoint` та опціонально `EmailsEndpoint`), вимагає підтверджений email, прив’язує або створює `User` у таблиці `ExternalLogins` (міграція `AddExternalLogins`) з роллю `Member` і непридатним для парольного входу маркером, та видає пару `TokenResponse` (`AccessToken` + `RefreshToken`).
  - Приклад конфігурації провайдера поза кодом (`user-secrets` / змінні оточення):
    - `OAuth__Providers__GitHub__Enabled=true`
    - `OAuth__Providers__GitHub__ClientId=...`
    - `OAuth__Providers__GitHub__ClientSecret=...`
    - `OAuth__Providers__GitHub__AuthorizationEndpoint=https://github.com/login/oauth/authorize`
    - `OAuth__Providers__GitHub__TokenEndpoint=https://github.com/login/oauth/access_token`
    - `OAuth__Providers__GitHub__UserInfoEndpoint=https://api.github.com/user`
    - `OAuth__Providers__GitHub__EmailsEndpoint=https://api.github.com/user/emails`
    - `OAuth__Providers__GitHub__Scopes__0=read:user`, `OAuth__Providers__GitHub__Scopes__1=user:email`
- **Зберігання та ротація секретів**:
  - Усі секрети (`ConnectionStrings:DefaultConnection`, `Geoapify:ApiKey`, `Jwt:Secret`, `Jwt:PreviousSecrets`, `OAuth:Providers:*:ClientSecret`) зберігаються виключно у `user-secrets` або змінних оточення (`ValidateOnStart()`).
  - **Безперервна ротація ключа JWT (`Jwt:PreviousSecrets`)**: `JwtTokenService` підписує нові токени активним `Jwt:Secret` (із `kid`), а `JwtBearer` приймає як поточний ключ, так і ключі з `Jwt:PreviousSecrets` протягом вікна життя access-токена (`Jwt:ExpiryMinutes`, 15 хв), після чого старий секрет безпечно видаляється без переривання сесій.
- **Обмеження запитів, масове призначення та безпечна обробка помилок**:
  - `RequestBodySizeMiddleware` та `RequestLimitsOptions:MaxJsonBodyBytes` (за замовчуванням 1 МБ) обмежують розмір JSON/non-multipart тіл запиту (`413 Payload Too Large`), тоді як завантаження обкладинок обмежене `FileStorage:MaxFileSizeMb` (5 МБ).
  - Вхідні моделі представлені закритими DTO без прив’язки до EF-сутностей або привілейованих полів (`Roles`, `AuthorId`, `Id` не приймаються з тіла запиту).
  - `ExceptionHandlingMiddleware` приховує внутрішні деталі та stack trace у відповідях (`500` повертає лише узагальнений RFC 7807 `ProblemDetails` із `traceId`), а `JwtBearerOptions.IncludeErrorDetails = false`.
- **Чек-лист захищеності**:
  - Секрети винесено з вихідного коду та проходять `ValidateOnStart()`; підтримується ротація `Jwt:Secret` через `Jwt:PreviousSecrets`.
  - Вхідні DTO валідуються (`NotWhiteSpace`, `Password`, `Range`, `MaxLength`) і захищені від mass assignment.
  - Обмежено розмір запитів (`MaxJsonBodyBytes`) і завантажуваних файлів (`MaxFileSizeMb` + перевірка сигнатур PNG/JPEG).
  - Налаштовано CORS (без wildcard), HTTPS/HSTS, security headers (зокрема CSP) і CSRF-захист для cookie-сесій.
  - Працює RBAC + `Authority` + перевірка власника ресурсу (`401`/`403`) та OAuth 2.0 + PKCE + одноразовий `state`.

