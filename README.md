# RecipeShare API

Веб-API на ASP.NET Core (.NET 10) та Entity Framework Core для платформи обміну кулінарними рецептами з вбудованим SPA-інтерфейсом (`wwwroot/`).

## Вимоги та швидкий старт

- .NET 10 SDK
- Docker (опціонально — лише для запуску інтеграційних тестів на Testcontainers PostgreSQL)

```powershell
dotnet restore
dotnet tool restore
dotnet ef database update --project RecipeShare.csproj

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Data Source=recipes.Development.db" --project RecipeShare.csproj
dotnet user-secrets set "Geoapify:ApiKey" "<your-geoapify-api-key>" --project RecipeShare.csproj
dotnet user-secrets set "Jwt:Secret" "<random-32-plus-byte-secret>" --project RecipeShare.csproj

dotnet run --project RecipeShare.csproj
```

У середовищі `Development` інтерактивна документація Swagger доступна за адресою `/swagger`. Перевірити стан API можна запитом `GET /api/health`.

### Тести та покриття

```powershell
# Unit-тести та SQLite-інтеграційні тести з перевіркою порогу line coverage >= 80%
dotnet test RecipeShare.Tests/RecipeShare.Tests.csproj --filter "FullyQualifiedName~RecipeShare.Tests.Unit|FullyQualifiedName~ApiWorkflowTests|FullyQualifiedName~AuthEndpointsTests|FullyQualifiedName~AuthorizationEndpointsTests|FullyQualifiedName~SecurityAndOAuthTests" /p:CollectCoverage=true

# Повний набір (включно з Testcontainers PostgreSQL: RecipeEndpointsTests, RecipeCoverTests; потрібен запущений Docker)
dotnet test RecipeShare.Tests/RecipeShare.Tests.csproj /p:CollectCoverage=true
```

---

## Відповідність реалізації етапам проєкту (Етапи 1–7)

### Етап 1. Ініціалізація проєкту та проєктування моделі даних

1. **Репозиторій, структура проєкту, форматування, `README.md`**
   - Проєкт ведеться у Git (`.gitignore` виключає артефакти збірки, `*.db` та секрети); рішення організовано у `RecipeShare.slnx` (`RecipeShare.csproj` + `RecipeShare.Tests/RecipeShare.Tests.csproj`).
   - Проєкт поділено за шарами відповідальностей: `Controllers/`, `Api/` (`Configuration/`, `Middleware/`, `Authorization/`, `BackgroundTasks/`), `Application/` (`DTOs/`, `Interfaces/`, `Options/`, `Services/`, `Validation/`, `Authorization/`), `Domain/Exceptions/`, `Infrastructure/` (`Persistence/`, `Authentication/`, `Geocoding/`, `Storage/`), `Models/`, `Data/`, `Migrations/`, `Options/`.
   - Перевірка стилю й форматування коду виконується через `dotnet format RecipeShare.slnx --verify-no-changes`; у `RecipeShare.csproj` увімкнено `<Nullable>enable</Nullable>` та `<GenerateDocumentationFile>true</GenerateDocumentationFile>`.

2. **Локальний каркас і службовий endpoint перевірки стану**
   - Вхідна точка [Program.cs](Program.cs) і конфігураційні розширення [ServiceCollectionExtensions.cs](Api/Configuration/ServiceCollectionExtensions.cs) та [WebApplicationExtensions.cs](Api/Configuration/WebApplicationExtensions.cs) забезпечують запуск API й вбудованого SPA (`wwwroot/index.html`, `wwwroot/app.js`, `wwwroot/styles.css`) «з нуля».
   - Службовий endpoint `GET /api/health` (`Controllers/HealthController.cs`) повертає `200 OK` із `HealthDto("RecipeShare API is running", "1.0")`.

3. **Доменна модель та ER-діаграма**
   - Сутності в `Models/`: `Category`, `Recipe`, `User`, `UserFavoriteRecipe`, `UserRoleAssignment` (`UserRoles`), `RefreshToken` (`RefreshTokens`), `ExternalLogin` (`ExternalLogins`).

```mermaid
erDiagram
    Categories ||--o{ Recipes : "CategoryId"
    Users ||--o{ Recipes : "AuthorId (Restrict)"
    Users ||--o{ UserFavoriteRecipes : "UserId (Cascade)"
    Recipes ||--o{ UserFavoriteRecipes : "RecipeId (Cascade)"
    Users ||--o{ UserRoles : "UserId (Cascade)"
    Users ||--o{ RefreshTokens : "UserId (Cascade)"
    Users ||--o{ ExternalLogins : "UserId (Cascade)"

    Categories {
        int Id PK
        string Name
    }
    Users {
        int Id PK
        string Username
        string NormalizedUsername UK
        string Email
        string NormalizedEmail UK
        string DisplayName
        string PasswordHash
        datetimeoffset CreatedAt
    }
    Recipes {
        int Id PK
        string Title
        string Description
        string Ingredients
        string Instructions
        int CookingTimeInMinutes
        int CategoryId FK
        int AuthorId FK
        string CoverImagePath
        string Location
        double Latitude
        double Longitude
    }
    UserFavoriteRecipes {
        int UserId PK,FK
        int RecipeId PK,FK
    }
    UserRoles {
        int UserId PK,FK
        string Role PK
    }
    RefreshTokens {
        guid Id PK
        string TokenHash UK
        int UserId FK
        datetimeoffset ExpiresAt
        bool IsRevoked
        datetimeoffset CreatedAt
    }
    ExternalLogins {
        int Id PK
        string Provider
        string ProviderUserId
        int UserId FK
        datetimeoffset CreatedAt
    }
```

4. **Підключення БД, моделі даних і міграції**
   - Контекст `AppDbContext` (`Data/AppDbContext.cs`) та конфігурації `IEntityTypeConfiguration<T>` (`Data/Configurations/`) підключають SQLite (`Microsoft.EntityFrameworkCore.Sqlite`) для локальної роботи та `Npgsql` у Testcontainers-тестах.
   - Послідовні міграції в `Migrations/`:
     - `AddRecipeRegistrations`, `EnforceUniqueRecipeRegistrationEmail`, `AddRecipeCoverImage`, `AddUsersAuthorsAndFavorites`, `AddRecipeCoordinates`, `AddRecipeQueryIndexes`, `AddUserRolesAndDisplayName`, `AddRefreshTokens`, `AddExternalLogins`.

5. **Репозиторний і сервісний шари**
   - Контракти доступу до даних визначено в `Application/Interfaces/` (`IRecipeRepository`, `IUserRepository`, `IRefreshTokenRepository`), реалізації — в `Infrastructure/Persistence/Repositories/` (`RecipeRepository`, `UserRepository`, `RefreshTokenRepository`).
   - Бізнес-логіку зосереджено в `Application/Services/` (`RecipeService`, `UserService`, `AuthService`, `UserRoleService`, `ExternalAuthService`), а контролери (`Controllers/`) відповідають лише за HTTP-маршрутизацію, DTO та авторизацію.

---

### Етап 2. Операції CRUD, зв’язки між сутностями та обробка помилок

1. **Операції CRUD**
   - Для рецептів (`Controllers/RecipesController.cs`, `/api/recipes`):
     - `GET /api/recipes`, `GET /api/recipes/{id}`, `GET /api/recipes/mine`, `GET /api/recipes/favorites`;
     - `POST /api/recipes` (`201 Created` з `Location`);
     - `PUT /api/recipes/{id}` (`200 OK`);
     - `DELETE /api/recipes/{id}` (`204 No Content`, потребує `RecipesDeleteAny`).
   - Додаткові ресурси в системі:
     - категорії: `GET /api/categories` (`Controllers/CategoriesController.cs`);
     - обране користувача: `POST` / `DELETE /api/recipes/{id}/favorite`;
     - обкладинки рецептів: `POST` / `GET /api/recipes/{id}/cover`;
     - ролі користувачів: `PUT` / `DELETE /users/{userId}/roles/{role}` (`Controllers/UserRolesController.cs`);
     - облікові записи та сесії: `/api/registrations/*` та `/auth/*`.

2. **Зв’язки між сутностями (1:N та M:N) і повернення вкладених/агрегованих даних**
   - `Category` 1 → N `Recipe`, `User` 1 → N `Recipe` (`DeleteBehavior.Restrict`), `User` ↔ `Recipe` M:N через `UserFavoriteRecipes`, `User` 1 → N `UserRoles`, `RefreshTokens`, `ExternalLogins`.
   - Відповіді `RecipeDto` та `RecipeDetailDto` повертають пов’язані `CategoryName`, `AuthorUsername`, а також агреговані `FavoriteCount` та `IsFavorite`.

3. **Усунення проблеми N+1**
   - `RecipeRepository` (`GetPagedAsync`, `GetByIdAsync`, `GetCategoriesAsync`) використовує `AsNoTracking()` та проєкцію `.Select(...)` на стороні БД без `Include(...)` і без ледачого завантаження: дані категорії, автора, кількість обраних і прапорець `IsFavorite` формуються одним SQL-запитом, причому в `GetPagedAsync` `Select` виконується вже після `Skip`/`Take`.

4. **Пагінація, фільтрація та сортування**
   - `RecipeQueryParameters` (`GET /api/recipes`, `/api/recipes/mine`, `/api/recipes/favorites`) підтримує:
     - `Page` (>= 1) та `PageSize` (`[Range(1, 100)]`), відповідь у `PagedResult<RecipeDto>` (`Items`, `Page`, `PageSize`, `TotalCount`);
     - `Search` (пошук за `Title` і `Description`) та `CategoryId`;
     - `SortBy` (`title`, `categoryName`, `cookingTimeInMinutes`) і `Order` (`asc`, `desc`) зі стабільним tie-breaker `ThenBy(recipe => recipe.Id)`.

5. **Валідація вхідних даних та RFC 7807 `ProblemDetails`**
   - Атрибути `DataAnnotations` і власні валідатори (`NotWhiteSpaceAttribute`, `PasswordAttribute`, `Range`, `MaxLength`) на DTO (`CreateRecipeRequest`, `UpdateRecipeRequest`, `RecipeQueryParameters`, `RegisterRequest`, `RegisterUserRequest` тощо).
   - `ExceptionHandlingMiddleware` (`Api/Middleware/ExceptionHandlingMiddleware.cs`) разом із `ProblemDetailsWriter` і `UseStatusCodePages()` / fallback `/api/{**path}` повертає уніфікований `application/problem+json` з `status`, `title`, `detail`, `instance`, `traceId` і (для `ValidationException`) `errors`: `400`, `401`, `403`, `404`, `409`, `413`, `422`, `500`.

---

### Етап 3. Документування, тестування та робота з файлами

1. **OpenAPI та Swagger UI**
   - `ApiDocumentationExtensions` (`Api/Configuration/ApiDocumentationExtensions.cs`) реєструє `SwaggerDoc("v1", ...)` (`RecipeShare API`), схему безпеки `Bearer` і `BearerSecurityOperationFilter`, який автоматично додає вимогу `Bearer` лише до захищених операцій (`[Authorize]` без `[AllowAnonymous]`).
   - У `Development` інтерактивний Swagger UI відкривається за `/swagger` (`/swagger/v1/swagger.json`).

2. **Описи endpoints у специфікації**
   - У `RecipeShare.csproj` увімкнено генерацію XML-документації, яку `IncludeXmlComments(..., includeControllerXmlComments: true)` підключає до OpenAPI; контролери й DTO супроводжуються XML-коментарями (`/// <summary>`, `/// <param>`, `/// <response code="...">`) та атрибутами `[ProducesResponseType]`.

3. **Інтеграційні тести з окремою тестовою БД («запит → відповідь → стан БД»)**
   - **Testcontainers PostgreSQL** (`RecipeShareWebApplicationFactory`, `RecipeEndpointsTests`, `RecipeCoverTests`): підіймає ізольований контейнер `postgres:16-alpine`, застосовує міграції EF Core й очищує таблиці перед кожним тестом.
   - **File-backed SQLite** (`SqliteApiTestFactory`, `ApiWorkflowTests`, `AuthEndpointsTests`, `AuthorizationEndpointsTests`, `SecurityAndOAuthTests`): перевіряє наскрізні HTTP-сценарії, міграції, авторизацію та стан БД без зовнішньої залежності від Docker.
   - Поточний прогін unit + SQLite integration-тестів: 111 тестів (`Line` coverage ~93.75% при мінімальному порозі 80% у `RecipeShare.Tests.csproj`).

4. **Завантаження та видача файлів**
   - `POST /api/recipes/{id:int}/cover` приймає `multipart/form-data` (`IFormFile file`), перевіряє право власності (`RecipesCoverOwn` / `RecipesCoverAny`) **до** запису на диск, валідує файл через `CoverImageUploadValidator` (непорожній, `<= FileStorage:MaxFileSizeMb` = 5 МБ, розширення `.jpg`/`.jpeg`/`.png`, відповідний MIME-тип і перевірка магічних байтів заголовка файлу) та `FormOptions.MultipartBodyLengthLimit`.
   - `LocalCoverImageStorage` (`Infrastructure/Storage/LocalCoverImageStorage.cs`) зберігає файл під випадковим GUID-іменем у `FileStorage:UploadPath` із захистом від path traversal (`GetContainedPath`) і відкатом при помилці оновлення БД (`RollbackUploadedCoverAsync`).
   - `GET /api/recipes/{id:int}/cover` повертає файл з коректним `Content-Type` (`image/jpeg` або `image/png`) або `404`.

---

### Етап 4. Фонове опрацювання задач, зовнішні інтеграції та оптимізація

1. **Конфігурація та секрети поза кодом (12-factor)**
   - Нечутливі параметри розділено за середовищами (`appsettings.json`, `appsettings.Development.json`, `appsettings.Staging.json`, `appsettings.Production.json`); рядок підключення `ConnectionStrings:DefaultConnection`, `Geoapify:ApiKey`, `Jwt:Secret`, `Jwt:PreviousSecrets` та `OAuth:Providers:*:ClientSecret` передаються виключно через `user-secrets` або змінні оточення.
   - Усі опції (`FileStorageOptions`, `DatabaseOptions`, `GeocodingOptions`, `JwtOptions`, `OAuthOptions`, `RequestLimitsOptions`, `CorsOptions`) перевіряються на старті через `.Validate(...).ValidateOnStart()`.

2. **Фонове опрацювання задач у межах застосунку (без брокера)**
   - При реєстрації через `POST /api/registrations` (`UserService`) запис у БД і встановлення сесії не чекають завершення відправки підтвердження: задача ставиться в `Channel`-чергу `BackgroundTaskQueue` (`IBackgroundTaskQueue`), а клієнт одразу отримує `201 Created` з `JobId`.
   - `BackgroundTaskWorker` (`BackgroundService` в `Api/BackgroundTasks/BackgroundTaskWorker.cs`) виконує задачі у фоні, оновлюючи статус в `InMemoryJobStatusStore` (`Pending` → `Processing` → `Done` / `Failed` / `Cancelled`).
   - Стан задачі опитується через `GET /jobs/{id:guid}` (`JobsController`).

3. **Зовнішній REST-сервіс із тайм-аутом, обробкою збоїв і кешуванням**
   - `GeoapifyGeocodingService` (`Infrastructure/Geocoding/GeoapifyGeocodingService.cs`) викликає Geoapify через типізований `HttpClient` із налаштованим тайм-аутом (`Geoapify:TimeoutSeconds`), обробляє `HttpRequestException` та `TaskCanceledException` (`TimeoutException`), перевіряє валідність координат.
   - Результати (включно з негативним кешем при відсутності координат) зберігаються в `IMemoryCache` з обмеженням розміру (`Geoapify:CacheSize`) та різним TTL (`CacheDurationMinutes` / `NegativeCacheDurationMinutes`).

4. **Оптимізація запитів до БД (план виконання та індекси)**
   - Клас `PerformanceDataSeeder` (`Infrastructure/Persistence/PerformanceDataSeeder.cs`, лише в `Development`) заповнює БД 100 000 тестовими рецептами пакетами по 2 000 без викликів Geoapify та виконує `ANALYZE "Recipes";`:
     ```powershell
     dotnet run --project RecipeShare.csproj -- --PerformanceSeed:Enabled=true --PerformanceSeed:RecipeCount=100000 --PerformanceSeed:BatchSize=2000
     ```
   - Міграція `AddRecipeQueryIndexes` (`Data/Configurations/RecipeConfiguration.cs`) додала складені B-tree індекси `IX_Recipes_CategoryId_Title_Id`, `IX_Recipes_CategoryId_CookingTimeInMinutes_Id`, `IX_Recipes_Title_Id`, `IX_Recipes_CookingTimeInMinutes_Id`.
   - Вимірювання в локальному SQLite (`EXPLAIN QUERY PLAN` на 100 000 записах):
     - `WHERE "CategoryId" = 1 ORDER BY "Title", "Id" LIMIT 20`: до індексу — `SEARCH ... USING INDEX IX_Recipes_CategoryId` + `USE TEMP B-TREE FOR ORDER BY` (~19.72 мс); після — `SEARCH ... USING INDEX IX_Recipes_CategoryId_Title_Id` без тимчасового сортування (~0.04 мс).
     - `ORDER BY "Title", "Id" LIMIT 20`: до індексу — `SCAN Recipes` + `USE TEMP B-TREE FOR ORDER BY` (~24.83 мс); після — `SCAN Recipes USING INDEX IX_Recipes_Title_Id` (~0.02 мс).
     - Додатково в `RecipeRepository` застосовано проєкцію `Select` після `Skip`/`Take`, `AsNoTracking()` та обмеження `PageSize` до 100.

---

### Етап 5. Автентифікація на основі веб-токенів (JWT)

1. **Реєстрація, вхід та хешування паролів**
   - `POST /auth/register` (`AuthController` + `AuthService`): створює `User` із роллю за замовчуванням `Member` (спроби передати ролі у запиті ігноруються; дублікати по email/username відхиляються як `409 Conflict` за унікальними індексами `IX_Users_NormalizedEmail`, `IX_Users_NormalizedUsername`).
   - Паролі перевіряються `PasswordAttribute` (8–72 символи ASCII `A-Z`, `a-z`, `0-9`) і хешуються через `BCrypt.Net.BCrypt.HashPassword(..., workFactor: 12)`.
   - `POST /auth/login`: для неіснуючого email виконує фіктивну перевірку `DummyPasswordHash`, щоб запобігти time-based enumeration акаунтів, повертаючи однаковий `401 Unauthorized` (`Invalid email or password.`).

2. **Видача та middleware-перевірка JWT**
   - `JwtTokenService` підписує access-токен алгоритмом `HS256` (`Jwt:ExpiryMinutes`, за замовчуванням `15` хвилин), додаючи `sub`, `email`, `jti`, `iat`, `nbf`, `exp`, `iss` (`Jwt:Issuer`) та claims `"role"` і `"authority"`.
   - `AuthenticationExtensions` налаштовує `JwtBearer` (`MapInboundClaims = false`, `ClockSkew = TimeSpan.Zero`, `ValidAlgorithms = [HS256]`, `IncludeErrorDetails = false`) та поєднує його через `PolicyScheme` (`BearerOrCookie`) із cookie-схемою для SPA `/api/registrations/*`.
   - `GET /auth/me` (`[Authorize]`) повертає `CurrentUserDto` (`Id`, `Email`, `Roles`, `Authorities`) із claims перевіреного токена без звернення до БД; без валідного токена повертається `401 Unauthorized` із `WWW-Authenticate: Bearer`.

3. **Пара токенів (access / refresh), ротація та вихід**
   - Таблиця `RefreshTokens` (міграція `AddRefreshTokens`): зберігається не сирий токен, а його SHA-256 хеш (`TokenHash`, 64 hex-символи) зі строком дії 30 днів; на полі `IsRevoked` встановлено `IsConcurrencyToken()`.
   - `POST /auth/refresh`: перевіряє `TokenHash`, `!IsRevoked`, `ExpiresAt > now`, зчитує актуальні ролі користувача з БД, відкликає старий токен і видає нову пару `TokenResponse` (`AccessToken` + новий `RefreshToken`) в одному `SaveChangesAsync`.
   - `POST /auth/logout` (`[Authorize]`): ідемпотентно відкликає переданий refresh-токен лише для поточного користувача через `ExecuteUpdateAsync` і повертає `204 No Content`. Відповіді `/auth/login`, `/auth/refresh`, `/auth/external/{provider}/callback` містять заголовки `Cache-Control: no-store` та `Pragma: no-cache`.

---

### Етап 6. Авторизація та захист від типових атак

1. **RBAC, гранулярні дозволи, перевірка власника ресурсу та 401 vs 403**
   - Каталог дозволів (`Models/Authority.cs`) і відображення `RoleAuthorities.ForRole(UserRole)` (`Member` → `FavoritesManageOwn`, `RecipesReadOwn`; `Author` → `RecipesCreate`, `RecipesUpdateOwn`, `RecipesCoverOwn`; `Admin` → усі 9 дозволів, включно з `RecipesUpdateAny`, `RecipesCoverAny`, `RecipesDeleteAny`, `UsersRolesManage`) із fail-closed гілкою `_ => []`.
   - У `AuthenticationExtensions` зареєстровано політики для кожного `Authority`, а також складені політики `"RecipesUpdate"` (`RecipesUpdateOwn` або `RecipesUpdateAny`) і `"RecipesCover"` (`RecipesCoverOwn` або `RecipesCoverAny`).
   - `CurrentActor` і `User.ToActor()` передаються в `RecipeService` і `UserRoleService`. `RequireOwnerOrAny(...)` перевіряє власника (`Recipe.AuthorId`) і в разі нестачі прав викидає `ForbiddenException` (`403 Forbidden`) **до** виклику Geoapify, збереження обкладинки на диск або оновлення БД; при відсутності ресурсу повертається `404 Not Found`, при відсутності/невалідності токена — `401 Unauthorized`.
   - `UserRolesController` (`PUT` / `DELETE /users/{userId}/roles/{role}`, політика `UsersRolesManage`) ідемпотентно керує лише роллю `Author` (`400 Bad Request` для інших ролей). Для видачі початкової ролі `Admin` використовується CLI-режим:
     ```powershell
     dotnet run --project RecipeShare.csproj -- --GrantAdmin admin@example.com
     ```

2. **Захист від CSRF та обґрунтування**
   - **Для Bearer JWT (`/auth/*`, `/api/recipes/*`, `/users/*`)** CSRF не застосовується, оскільки access-токен передається явно у заголовку `Authorization: Bearer` і не підставляється браузером автоматично.
   - **Для cookie-сесій (`RecipeShare.Auth` у `/api/registrations/*` та SPA)**: встановлено `HttpOnly = true`, `SameSite = SameSiteMode.Strict`, `CookieSecurePolicy.Always` поза `Development`; додатково працює `CsrfProtectionMiddleware` (`Api/Middleware/CsrfProtectionMiddleware.cs`), який для небезпечних методів без `Bearer` блокує `Sec-Fetch-Site: cross-site` та недовірені `Origin`/`Referer` (`403 ProblemDetails`) і валідує anti-forgery пару з `GET /api/security/csrf` (`Controllers/SecurityController.cs`: cookie `RecipeShare.Antiforgery` + `XSRF-TOKEN` та заголовок `X-XSRF-TOKEN`, підтриманий у `wwwroot/app.js`).

3. **CORS, HTTPS/HSTS та заголовки безпеки**
   - **CORS** (`Options/CorsOptions.cs`, `ServiceCollectionExtensions.AddRecipeShareCors`): конфігурується через `Cors:AllowedOrigins` (тільки явні HTTP/HTTPS origin-адреси; wildcard `*` блокується валідацією опцій на старті). За замовчуванням список порожній (fail-closed), оскільки `wwwroot` працює same-origin; за наявності `AllowedOrigins` дозволяються `GET`, `POST`, `PUT`, `DELETE`, `OPTIONS` і заголовки `Authorization`, `Content-Type`, `X-XSRF-TOKEN`.
   - **HTTPS та HSTS**: у середовищах поза `Development` та `Testing` увімкнено `UseHsts()` (`MaxAge = 365 днів`, `IncludeSubDomains = true`) і `UseHttpsRedirection()`.
   - **Заголовки безпеки** (`Api/Middleware/SecurityHeadersMiddleware.cs`): на всі відповіді встановлюються `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `X-Permitted-Cross-Domain-Policies: none`, `Permissions-Policy: geolocation=(), camera=(), microphone=()` та контекстна політика `Content-Security-Policy` (`default-src 'none'; frame-ancestors 'none'` для API; обмежена CSP для SPA та Swagger у `Development`).

---

### Етап 7. Зовнішня автентифікація (OAuth), керування секретами та валідація

1. **Вхід через зовнішнього провайдера (OAuth 2.0 Authorization Code Flow + PKCE)**
   - `ExternalAuthController` (`/auth/external/{provider}/login` і `/auth/external/{provider}/callback`), `ExternalAuthService`, `OAuthProviderClient` і сутність `ExternalLogin` (`Migrations/20261209132340_AddExternalLogins.cs`):
     - `GET /auth/external/{provider}/login` генерує одноразовий `state` (зберігається в `IMemoryCache` на 5 хв) та PKCE-пару (`code_verifier` / `code_challenge` за `S256`) і перенаправляє (`302 Found`) на `AuthorizationEndpoint` провайдера (підтримуються Google / OIDC та GitHub, включно з `EmailsEndpoint`).
     - `GET /auth/external/{provider}/callback` валідує та негайно видаляє `state` (захист від replay та login CSRF), обмінює `code` + `code_verifier` через `TokenEndpoint`, перевіряє підтверджений email, знаходить або створює `User` з роллю `Member` і маркером `!EXTERNAL_AUTH_ONLY!` та повертає пару `TokenResponse`.
   - Налаштування провайдера винесено в конфігурацію (`OAuth:Providers:<Provider>:*`, наприклад `GitHub` або `Google`):
     - `OAuth__Providers__GitHub__Enabled=true`, `ClientId`, `ClientSecret`, `AuthorizationEndpoint`, `TokenEndpoint`, `UserInfoEndpoint`, `EmailsEndpoint`, `Scopes`.

2. **Керування секретами та їх ротація**
   - Усі чутливі ключі (`ConnectionStrings:DefaultConnection`, `Geoapify:ApiKey`, `Jwt:Secret`, `Jwt:PreviousSecrets`, `OAuth:Providers:*:ClientSecret`) зберігаються виключно в `user-secrets` (локально) або змінних оточення (production/CI) та проходять перевірку на старті (`ValidateOnStart()`).
   - **Ротація ключа підпису JWT**: `JwtOptions.PreviousSecrets` дозволяє задавати попередні ключі підпису на перехідний період. `JwtTokenService.CreateSigningKey` обчислює `KeyId` і підписує нові access-токени актуальним `Jwt:Secret`, а `JwtBearer` через `IssuerSigningKeys` приймає як новий ключ, так і ключі з `PreviousSecrets`, доки не закінчиться строк життя старих access-токенів (`Jwt:ExpiryMinutes`, 15 хв).

3. **Обмеження розміру запитів/файлів, захист від mass assignment та безпечна обробка помилок**
   - **Обмеження розміру**: `RequestBodySizeMiddleware` (`Options/RequestLimitsOptions.cs`) обмежує не-multipart запити значенням `RequestLimits:MaxJsonBodyBytes` (за замовчуванням 1 МБ) із відповіддю `413 Payload Too Large` (`application/problem+json`), а `FormOptions.MultipartBodyLengthLimit` і `CoverImageUploadValidator` обмежують завантаження обкладинок параметром `FileStorage:MaxFileSizeMb` (5 МБ).
   - **Захист від mass assignment**: контролери приймають лише спеціалізовані DTO (`RegisterRequest`, `CreateRecipeRequest`, `UpdateRecipeRequest` тощо), а не EF-сутності; службові поля (`Id`, `AuthorId`, `Roles`, `CreatedAt`) задаються лише на сервері.
   - **Безпечна обробка помилок**: `ExceptionHandlingMiddleware` приховує деталі винятків і stack trace при `500 Internal Server Error` (клієнт отримує лише узагальнений RFC 7807 `ProblemDetails` із `traceId`), а `JwtBearerOptions.IncludeErrorDetails` вимкнено (`false`).
   - **Чек-лист захищеності**:
     - [x] Секрети винесено з коду (`user-secrets` / env) з `ValidateOnStart()`; реалізовано безшовну ротацію `Jwt:Secret` через `Jwt:PreviousSecrets`.
     - [x] Усі вхідні дані валідуються (`DataAnnotations`, `PasswordAttribute`, `CoverImageUploadValidator`) та захищені від mass assignment.
     - [x] Обмежено розмір JSON-тіла (`MaxJsonBodyBytes`) і завантажуваних файлів (`MaxFileSizeMb` + перевірка сигнатур PNG/JPEG).
     - [x] Налаштовано CORS без wildcard, HTTPS redirection, HSTS, security headers із CSP та CSRF-захист для cookie-сесій (і обґрунтування для stateless JWT).
     - [x] Працюють RBAC + `Authority` + перевірка власника ресурсу (`401` / `403`) та OAuth 2.0 Authorization Code Flow + PKCE + одноразовий `state`.
