# RecipeShare API

Початковий Web API для платформи обміну кулінарними рецептами на ASP.NET Core з SQLite.

## Вимоги

- .NET 10 SDK

## Запуск

```powershell
dotnet restore
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Data Source=recipes.Development.db" --project RecipeShare.csproj
dotnet user-secrets set "Geoapify:ApiKey" "<your-geoapify-api-key>" --project RecipeShare.csproj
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
dotnet test RecipeShare.Tests/RecipeShare.Tests.csproj --filter "FullyQualifiedName~RecipeShare.Tests.Unit|FullyQualifiedName~ApiWorkflowTests" /p:CollectCoverage=true
```
