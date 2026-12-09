const API = "/api/recipes";
const PAGE_SIZE = 9;
const main = document.querySelector("main");
const homeMarkup = main.innerHTML;
const toastRegion = document.querySelector("#toastRegion");
const state = {
  page: 1,
  totalCount: 0,
  request: null,
  categories: [],
  user: null,
  scope: "all",
  coverVersions: new Map(),
  routeController: null,
  debounce: null
};

document.querySelector("#currentYear").textContent = new Date().getFullYear();

function escapeHtml(value = "") {
  return String(value).replace(/[&<>"']/g, character => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  })[character]);
}

function reportError(status, title, detail) {
  const headings = {
    400: "Перевірте дані",
    404: "Не знайдено",
    409: "Ця дія вже виконана",
    422: "Не вдалося обробити запит",
    500: "Тимчасова помилка сервера"
  };
  const toast = document.createElement("div");
  toast.className = "toast";
  toast.innerHTML = `<span class="toast-icon" aria-hidden="true">!</span><div><strong>${escapeHtml(title || headings[status] || "Щось пішло не так")}</strong><p>${escapeHtml(detail || `Помилка ${status ?? ""}. Перевірте підключення та спробуйте ще раз.`)}</p></div>`;
  toastRegion.append(toast);
  window.setTimeout(() => {
    toast.style.opacity = "0";
    toast.style.transform = "translateX(10px)";
    window.setTimeout(() => toast.remove(), 220);
  }, 5000);
}

function reportSuccess(title, detail) {
  const toast = document.createElement("div");
  toast.className = "toast";
  toast.innerHTML = `<span class="toast-icon" aria-hidden="true" style="background:#e5eee1;color:#496d53">✓</span><div><strong>${escapeHtml(title)}</strong><p>${escapeHtml(detail)}</p></div>`;
  toastRegion.append(toast);
  window.setTimeout(() => toast.remove(), 3600);
}

function getCookieValue(name) {
  const prefix = `${name}=`;
  const entry = document.cookie.split(";").map(part => part.trim()).find(part => part.startsWith(prefix));
  return entry ? decodeURIComponent(entry.slice(prefix.length)) : null;
}

async function ensureCsrfToken() {
  const existing = getCookieValue("XSRF-TOKEN");
  if (existing) return existing;
  const response = await fetch("/api/security/csrf", { method: "GET" });
  if (!response.ok) return null;
  const data = await response.json().catch(() => null);
  return data?.token ?? getCookieValue("XSRF-TOKEN");
}

async function apiRequest(url, options = {}) {
  const method = (options.method || "GET").toUpperCase();
  const headers = new Headers(options.headers || {});
  if (["POST", "PUT", "PATCH", "DELETE"].includes(method) && !headers.has("Authorization") && !headers.has("X-XSRF-TOKEN")) {
    const csrfToken = await ensureCsrfToken();
    if (csrfToken) headers.set("X-XSRF-TOKEN", csrfToken);
  }
  let response;
  try {
    response = await fetch(url, { ...options, headers });
  } catch (error) {
    if (error.name === "AbortError") throw error;
    reportError(null, "Не вдалося з’єднатися із сервером", "Перевірте підключення та спробуйте ще раз.");
    throw error;
  }
  if (!response.ok) {
    let problem = {};
    try { problem = await response.json(); } catch { }
    const errors = problem.errors
      ? Object.values(problem.errors).flat().filter(Boolean).join(" ")
      : "";
    reportError(
      response.status,
      problem.title,
      [problem.detail, errors].filter(Boolean).join(" ") ||
        `Сервер повернув помилку ${response.status}. Спробуйте ще раз.`
    );
    const error = new Error(problem.detail || problem.title || `HTTP ${response.status}`);
    error.status = response.status;
    throw error;
  }
  if (response.status === 204) return null;
  const contentType = response.headers.get("content-type") || "";
  return contentType.includes("json") ? response.json() : response;
}

function navigate(url, { replace = false } = {}) {
  const destination = new URL(url, window.location.origin);
  if (destination.origin !== window.location.origin) return;
  if (replace) history.replaceState(null, "", destination);
  else history.pushState(null, "", destination);
  renderRoute();
  window.scrollTo({ top: 0, behavior: "smooth" });
}

document.addEventListener("click", event => {
  const anchor = event.target.closest("a[href]");
  if (!anchor || event.defaultPrevented || event.button !== 0 ||
      event.metaKey || event.ctrlKey || event.shiftKey || event.altKey ||
      anchor.target || anchor.hasAttribute("download")) return;
  const destination = new URL(anchor.href, window.location.href);
  if (destination.origin !== window.location.origin || destination.hash) return;
  event.preventDefault();
  navigate(destination.href);
});

window.addEventListener("popstate", renderRoute);
document.querySelector("#authAction").addEventListener("click", async event => {
  if (!state.user) return;
  event.preventDefault();
  try {
    await apiRequest("/api/registrations/logout", { method: "POST" });
    state.user = null;
    state.scope = "all";
    updateAuthNavigation();
    reportSuccess("Ви вийшли", "Сесію завершено.");
    navigate("/recipes");
  } catch (error) {
    if (error.status === 401) {
      state.user = null;
      updateAuthNavigation();
    }
  }
});
window.addEventListener("keydown", event => {
  if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
    const input = document.querySelector("#searchInput");
    if (input) {
      event.preventDefault();
      input.focus();
    }
  }
});

function updateNavigation(path) {
  document.querySelectorAll(".header-nav .nav-link").forEach(link => {
    const target = new URL(link.href, location.origin).pathname;
    link.classList.toggle(
      "active",
      target === path || (target === "/recipes" && path.startsWith("/recipes"))
    );
  });
  updateAuthNavigation();
  document.querySelectorAll(".recipe-scope button").forEach(button => {
    const active = button.dataset.scope === state.scope;
    button.classList.toggle("active", active);
    button.setAttribute("aria-pressed", String(active));
    button.hidden = button.dataset.scope !== "all" && !state.user;
  });
}

function updateAuthNavigation() {
  const action = document.querySelector("#authAction");
  if (!action) return;
  action.href = state.user ? "/recipes" : "/signin";
  action.textContent = state.user ? "Вийти" : "Увійти";
  action.setAttribute("aria-label", state.user ? `Вийти з акаунта ${state.user.username}` : "Увійти");
}

async function renderRoute() {
  state.routeController?.abort();
  state.request?.abort();
  window.clearTimeout(state.debounce);
  const controller = new AbortController();
  state.routeController = controller;
  const path = location.pathname.replace(/\/+$/, "") || "/";
  updateNavigation(path);

  if (path === "/" || path === "/recipes") {
    main.innerHTML = homeMarkup;
    updateNavigation(path);
    initializeCatalog(controller.signal);
    return;
  }
  if (path === "/recipes/create") {
    if (!state.user) {
      navigate(`/signin?returnTo=${encodeURIComponent(path)}`, { replace: true });
      return;
    }
    await renderRecipeForm(null, controller.signal);
    return;
  }
  if (path === "/signin" || path === "/signup") {
    await renderAuthForm(path === "/signup" ? "signup" : "signin", controller.signal);
    return;
  }
  const editMatch = path.match(/^\/recipes\/(\d+)\/edit$/);
  if (editMatch) {
    if (!state.user) {
      navigate(`/signin?returnTo=${encodeURIComponent(path)}`, { replace: true });
      return;
    }
    await renderRecipeForm(Number(editMatch[1]), controller.signal);
    return;
  }
  const detailMatch = path.match(/^\/recipes\/(\d+)$/);
  if (detailMatch) {
    await renderRecipeDetails(Number(detailMatch[1]), controller.signal);
    return;
  }
  renderNotFound();
}

function updateCatalogUrl() {
  const search = document.querySelector("#searchInput")?.value.trim();
  const categoryId = document.querySelector("#categoryFilter")?.value;
  const sort = document.querySelector("#sortFilter")?.value || "title-asc";
  const query = new URLSearchParams({ page: String(state.page) });
  if (search) query.set("search", search);
  if (categoryId) query.set("categoryId", categoryId);
  if (state.scope !== "all") query.set("view", state.scope);
  const [sortBy, order] = sort.split("-");
  query.set("sortBy", sortBy);
  query.set("order", order);
  history.replaceState(null, "", `/recipes?${query}`);
}

function initializeCatalog(signal) {
  const query = new URLSearchParams(location.search);
  state.page = Math.max(1, Number(query.get("page")) || 1);
  state.scope = ["mine", "favorites"].includes(query.get("view")) && state.user
    ? query.get("view")
    : "all";
  updateNavigation(location.pathname);
  const searchInput = document.querySelector("#searchInput");
  const categoryFilter = document.querySelector("#categoryFilter");
  const sortFilter = document.querySelector("#sortFilter");
  searchInput.value = query.get("search") || "";
  const requestedCategory = query.get("categoryId") || "";
  const sortBy = query.get("sortBy") || "title";
  const order = query.get("order") || "asc";
  const sortValue = `${sortBy}-${order}`;
  if ([...sortFilter.options].some(option => option.value === sortValue)) {
    sortFilter.value = sortValue;
  }
  searchInput.addEventListener("input", () => {
    window.clearTimeout(state.debounce);
    state.debounce = window.setTimeout(() => {
      state.page = 1;
      updateCatalogUrl();
      loadRecipes();
    }, 300);
  });
  categoryFilter.addEventListener("change", () => {
    state.page = 1;
    updateCatalogUrl();
    loadRecipes();
  });
  sortFilter.addEventListener("change", () => {
    state.page = 1;
    updateCatalogUrl();
    loadRecipes();
  });
  document.querySelector("#clearFilters").addEventListener("click", () => {
    searchInput.value = "";
    categoryFilter.value = "";
    sortFilter.value = "title-asc";
    state.page = 1;
    updateCatalogUrl();
    loadRecipes();
  });
  document.querySelector("#retryLoad").addEventListener("click", loadRecipes);
  document.querySelectorAll(".recipe-scope button").forEach(button => {
    button.addEventListener("click", () => {
      if (button.dataset.scope !== "all" && !state.user) {
        navigate("/signin");
        return;
      }
      state.scope = button.dataset.scope;
      state.page = 1;
      updateCatalogUrl();
      updateNavigation(location.pathname);
      loadRecipes();
    });
  });
  loadCategories(signal).then(() => {
    if (signal.aborted) return;
    if (state.categories.some(category => String(category.id) === requestedCategory)) {
      categoryFilter.value = requestedCategory;
    }
    loadRecipes();
  });
}

async function loadCategories(signal) {
  try {
    state.categories = await apiRequest("/api/categories", { signal });
    const select = document.querySelector("#categoryFilter");
    if (!select) return;
    const selected = select.value;
    select.innerHTML = '<option value="">Усі категорії</option>' +
      state.categories.map(category =>
        `<option value="${category.id}">${escapeHtml(category.name)}</option>`
      ).join("");
    select.value = selected;
  } catch (error) {
    if (error.name !== "AbortError") state.categories = [];
  }
}

function recipeImageUrl(id) {
  const version = state.coverVersions.get(id);
  return `${API}/${id}/cover${version ? `?v=${version}` : ""}`;
}

function fallbackImage() {
  return '<div class="image-placeholder" aria-hidden="true"><span class="placeholder-food">✿</span></div>';
}

function recipeCard(recipe, index) {
  const saved = Boolean(recipe.isFavorite);
  const favoriteCount = Number(recipe.favoriteCount || 0);
  return `<article class="recipe-card" data-recipe-id="${recipe.id}" tabindex="0" role="link" aria-label="Відкрити рецепт ${escapeHtml(recipe.title)}" style="animation-delay:${Math.min(index * 45, 270)}ms">
    <div class="card-image">
      ${fallbackImage()}
      <img src="${recipeImageUrl(recipe.id)}" alt="Обкладинка: ${escapeHtml(recipe.title)}" loading="lazy" hidden>
      <span class="card-tag">${escapeHtml(recipe.categoryName || "Домашня кухня")}</span>
      <button class="card-bookmark${saved ? " saved" : ""}" type="button" data-favorite-count="${favoriteCount}" aria-label="${saved ? "Прибрати з обраного" : "Додати до обраного"}. ${favoriteCount} вподобань" aria-pressed="${saved}"><span aria-hidden="true">${saved ? "♥" : "♡"}</span><span class="favorite-count">${favoriteCount}</span></button>
    </div>
    <div class="card-body">
      <p class="card-category">${escapeHtml(recipe.categoryName || "Рецепт спільноти")}</p>
      <h3 class="card-title">${escapeHtml(recipe.title)}</h3>
      <p class="card-author">Додав: ${escapeHtml(recipe.authorUsername || "RecipeShare")}</p>
      <p class="card-description">${escapeHtml(recipe.description)}</p>
      <div class="card-footer">
        <div class="card-meta">
          <span class="meta-item"><span class="meta-icon" aria-hidden="true">◷</span>${Number(recipe.cookingTimeInMinutes)} хв</span>
        </div>
        <span class="card-open">Деталі <span aria-hidden="true">→</span></span>
      </div>
    </div>
  </article>`;
}

async function loadRecipes() {
  const recipeGrid = document.querySelector("#recipeGrid");
  if (!recipeGrid) return;
  state.request?.abort();
  const request = new AbortController();
  state.request = request;
  const loadingState = document.querySelector("#loadingState");
  const emptyState = document.querySelector("#emptyState");
  const errorState = document.querySelector("#errorState");
  const pagination = document.querySelector("#pagination");
  const resultsLabel = document.querySelector("#resultsLabel");
  loadingState.hidden = false;
  emptyState.hidden = true;
  errorState.hidden = true;
  pagination.hidden = true;
  resultsLabel.textContent = "Шукаємо щось смачненьке…";
  const query = new URLSearchParams({
    page: String(state.page),
    pageSize: String(PAGE_SIZE),
    sortBy: document.querySelector("#sortFilter").value.split("-")[0],
    order: document.querySelector("#sortFilter").value.split("-")[1]
  });
  const search = document.querySelector("#searchInput").value.trim();
  const categoryId = document.querySelector("#categoryFilter").value;
  if (search) query.set("search", search);
  if (categoryId) query.set("categoryId", categoryId);
  try {
    const endpoint = state.scope === "mine" ? `${API}/mine` :
      state.scope === "favorites" ? `${API}/favorites` : API;
    const page = await apiRequest(`${endpoint}?${query}`, { signal: request.signal });
    if (state.request !== request) return;
    const items = page.items ?? page.Items;
    if (!Array.isArray(items)) throw new Error("Recipe list response does not contain an items array.");
    state.totalCount = Number(page.totalCount ?? page.TotalCount ?? 0);
    recipeGrid.innerHTML = items.map(recipeCard).join("");
    setupCardImages(recipeGrid);
    renderPagination();
    const start = state.totalCount ? (state.page - 1) * PAGE_SIZE + 1 : 0;
    const end = Math.min(state.page * PAGE_SIZE, state.totalCount);
    resultsLabel.innerHTML = `<strong>${state.totalCount}</strong> рецептів${state.totalCount ? ` · показано ${start}–${end}` : ""}`;
    emptyState.hidden = items.length !== 0;
    errorState.hidden = true;
    pagination.hidden = items.length === 0;
  } catch (error) {
    if (error.name !== "AbortError" && state.request === request) {
      recipeGrid.replaceChildren();
      pagination.hidden = true;
      errorState.hidden = false;
      emptyState.hidden = true;
      resultsLabel.textContent = "Не вдалося завантажити рецепти";
    }
  } finally {
    if (state.request === request) loadingState.hidden = true;
  }
}

function setupCardImages(container) {
  container.querySelectorAll(".recipe-card").forEach(card => {
    const open = () => navigate(`/recipes/${card.dataset.recipeId}`);
    card.addEventListener("click", event => {
      const bookmark = event.target.closest(".card-bookmark");
      if (bookmark) {
        event.stopPropagation();
        toggleFavorite(Number(card.dataset.recipeId), bookmark);
        return;
      }
      open();
    });
    card.addEventListener("keydown", event => {
      if (event.target.closest("button")) return;
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        open();
      }
    });
    const image = card.querySelector("img");
    const fallback = card.querySelector(".image-placeholder");
    image.addEventListener("load", () => {
      image.hidden = false;
      fallback.hidden = true;
    });
    image.addEventListener("error", () => { image.hidden = true; });
  });
}

async function toggleFavorite(id, button) {
  if (!state.user) {
    navigate("/signin");
    return;
  }
  const wasSaved = button.getAttribute("aria-pressed") === "true";
  button.disabled = true;
  try {
    await apiRequest(`${API}/${id}/favorite`, { method: wasSaved ? "DELETE" : "POST" });
    const saved = !wasSaved;
    const count = Math.max(0, Number(button.dataset.favoriteCount) + (saved ? 1 : -1));
    button.dataset.favoriteCount = String(count);
    button.classList.toggle("saved", saved);
    button.innerHTML = `<span aria-hidden="true">${saved ? "♥" : "♡"}</span><span class="favorite-count">${count}</span>`;
    button.setAttribute("aria-pressed", String(saved));
    button.setAttribute("aria-label", `${saved ? "Прибрати з обраного" : "Додати до обраного"}. ${count} вподобань`);
    if (state.scope === "favorites" && !saved) loadRecipes();
  } catch (error) {
    if (error.status === 401) navigate("/signin");
  } finally {
    button.disabled = false;
  }
}

function renderPagination() {
  const pagination = document.querySelector("#pagination");
  const pages = Math.ceil(state.totalCount / PAGE_SIZE);
  if (pages <= 1) {
    pagination.replaceChildren();
    return;
  }
  const buttons = [];
  buttons.push(pageButton("←", state.page - 1, state.page === 1, "Попередня сторінка"));
  const shown = new Set([1, pages, state.page - 1, state.page, state.page + 1]
    .filter(number => number >= 1 && number <= pages));
  let prior = 0;
  for (const number of [...shown].sort((a, b) => a - b)) {
    if (number - prior > 1) buttons.push('<span class="page-gap" aria-hidden="true">…</span>');
    buttons.push(pageButton(String(number), number, false, `Сторінка ${number}`, number === state.page));
    prior = number;
  }
  buttons.push(pageButton("→", state.page + 1, state.page === pages, "Наступна сторінка"));
  pagination.innerHTML = buttons.join("");
  pagination.querySelectorAll("button[data-page]").forEach(button =>
    button.addEventListener("click", () => {
      state.page = Number(button.dataset.page);
      updateCatalogUrl();
      loadRecipes();
      document.querySelector("#recipes").scrollIntoView({ behavior: "smooth" });
    }));
}

function pageButton(label, page, disabled, ariaLabel, current = false) {
  return `<button class="page-button${current ? " current" : ""}" type="button" data-page="${page}" aria-label="${ariaLabel}"${current ? ' aria-current="page"' : ""}${disabled ? " disabled" : ""}>${label}</button>`;
}

function pageShell(eyebrow, title, subtitle = "") {
  return `<section class="recipe-section">
    <div class="section-heading">
      <div><span class="eyebrow section-eyebrow">${eyebrow}</span><h2>${title}</h2></div>
      ${subtitle ? `<p class="section-intro">${subtitle}</p>` : ""}
    </div>
    <p><a class="text-button" href="/recipes">← До каталогу рецептів</a></p>
    <div id="routeContent"><div class="loading-state"><span class="spinner" aria-hidden="true"></span><span>Завантажуємо…</span></div></div>
  </section>`;
}

function renderNotFound() {
  main.innerHTML = `<section class="recipe-section"><div class="empty-state">
    <span class="empty-icon" aria-hidden="true">!</span><h3>Сторінку не знайдено</h3>
    <p>Перевірте адресу або поверніться до каталогу рецептів.</p>
    <a class="text-button" href="/recipes">Перейти до рецептів</a>
  </div></section>`;
}

async function renderAuthForm(mode, signal) {
  if (state.user) {
    navigate("/recipes", { replace: true });
    return;
  }
  const isSignUp = mode === "signup";
  main.innerHTML = pageShell(
    isSignUp ? "Створення акаунта" : "Ваш акаунт",
    isSignUp ? "Приєднуйтеся до спільноти" : "Раді вас бачити"
  );
  const target = document.querySelector("#routeContent");
  if (signal.aborted) return;
  target.innerHTML = `<article class="recipe-card auth-card" style="grid-column:1/-1;cursor:default"><div class="card-body">
    <div class="dialog-body">
      <form class="register-form auth-form" id="authForm" novalidate>
        ${isSignUp ? '<input name="username" type="text" minlength="2" maxlength="50" placeholder="Ім’я користувача" aria-label="Ім’я користувача" autocomplete="username" required>' : '<input name="login" type="text" maxlength="320" placeholder="Ім’я або електронна пошта" aria-label="Ім’я або електронна пошта" autocomplete="username" required>'}
        ${isSignUp ? '<input name="email" type="email" maxlength="320" placeholder="Електронна пошта" aria-label="Електронна пошта" autocomplete="email" required>' : ""}
        <input name="password" type="password" minlength="8" maxlength="100" placeholder="Пароль" aria-label="Пароль" autocomplete="${isSignUp ? "new-password" : "current-password"}" required>
        <button class="register-button" type="submit">${isSignUp ? "Створити акаунт" : "Увійти"}</button>
      </form>
      <p class="section-intro">${isSignUp
        ? 'Вже маєте акаунт? <a class="text-button" href="/signin">Увійти</a>'
        : 'Ще не маєте акаунта? <a class="text-button" href="/signup">Зареєструватися</a>'}</p>
    </div>
  </div></article>`;
  target.querySelector("#authForm").addEventListener("submit", async event => {
    event.preventDefault();
    const form = event.currentTarget;
    if (!form.reportValidity()) return;
    const button = form.querySelector("button");
    const originalLabel = button.textContent;
    button.disabled = true;
    button.textContent = "Зачекайте…";
    const formData = new FormData(form);
    const payload = Object.fromEntries(formData);
    try {
      const endpoint = isSignUp ? "/api/registrations" : "/api/registrations/login";
      state.user = await apiRequest(endpoint, {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      });
      updateAuthNavigation();
      reportSuccess(isSignUp ? "Акаунт створено" : "Ви увійшли", `Вітаємо, ${state.user.username}!`);
      let destination = new URLSearchParams(location.search).get("returnTo") || "/recipes";
      if (!destination.startsWith("/") || destination.startsWith("//")) destination = "/recipes";
      navigate(destination);
    } catch (error) {
      if (error.name !== "AbortError") {
        button.disabled = false;
        button.textContent = originalLabel;
      }
    }
  });
}

async function renderRecipeDetails(id, signal) {
  main.innerHTML = pageShell("Рецепт спільноти", "Відкриваємо рецепт…");
  const target = document.querySelector("#routeContent");
  try {
    const recipe = await apiRequest(`${API}/${id}`, { signal });
    if (signal.aborted) return;
    target.innerHTML = recipePanel(recipe, { editable: false });
    initializeDetails(recipe);
  } catch (error) {
    if (!signal.aborted) target.innerHTML = '<div class="empty-state"><span class="empty-icon">!</span><h3>Не вдалося відкрити рецепт</h3><a class="text-button" href="/recipes">Повернутися до каталогу</a></div>';
  }
}

function recipePanel(recipe, { editable }) {
  const actionButtons = editable
    ? `<div class="dialog-actions"><label class="cover-upload">＋ <span>Змінити обкладинку</span><input id="coverFile" type="file" accept=".jpg,.jpeg,.png,image/jpeg,image/png"></label></div>`
    : `<div class="dialog-actions">${state.user && recipe.authorUsername === state.user.username ? `<a class="cover-upload" href="/recipes/${recipe.id}/edit">Редагувати рецепт</a>` : ""}</div>`;
  return `<article class="recipe-card" style="grid-column:1/-1;cursor:default">
    <div class="dialog-cover">${fallbackImage()}<img src="${recipeImageUrl(recipe.id)}" alt="Обкладинка: ${escapeHtml(recipe.title)}" hidden></div>
    <div class="dialog-body">
      <p class="dialog-category">${escapeHtml(recipe.categoryName || "Рецепт спільноти")}</p>
      <h2>${escapeHtml(recipe.title)}</h2>
      <p class="dialog-subtitle">${escapeHtml(recipe.description)}</p>
      <p class="card-author">Додав: ${escapeHtml(recipe.authorUsername || "RecipeShare")}</p>
      <div class="dialog-stats">
        <span><span aria-hidden="true">◷</span> ${Number(recipe.cookingTimeInMinutes)} хвилин</span>
        <span><span aria-hidden="true">♥</span> ${Number(recipe.favoriteCount || 0)} обраних</span>
      </div>
      <section class="dialog-section"><h3>Інгредієнти</h3><p>${escapeHtml(recipe.ingredients || "Автор ще не додав список інгредієнтів.")}</p></section>
      <section class="dialog-section"><h3>Як готувати</h3><p>${escapeHtml(recipe.instructions || "Інструкція з’явиться незабаром.")}</p></section>
      ${actionButtons}
      ${editable ? `<p><a class="text-button" href="/recipes/${recipe.id}">← До рецепта</a></p>` : ""}
    </div>
  </article>`;
}

function initializeDetails(recipe) {
  const container = document.querySelector("#routeContent");
  initializeCoverPreview(container, recipe.id);
}

function initializeCoverPreview(container, recipeId) {
  const input = container.querySelector("#coverFile");
  if (!input) return;
  const image = container.querySelector(".dialog-cover img");
  const fallback = container.querySelector(".dialog-cover .image-placeholder");
  input.addEventListener("change", async () => {
    const file = input.files?.[0];
    if (!file) return;
    const previewUrl = URL.createObjectURL(file);
    image.src = previewUrl;
    image.hidden = false;
    fallback.hidden = true;
    const formData = new FormData();
    formData.append("file", file);
    const label = input.closest(".cover-upload");
    const labelText = label.querySelector("span");
    input.disabled = true;
    label.setAttribute("aria-busy", "true");
    labelText.innerHTML = '<span class="spinner" aria-hidden="true"></span> Завантажуємо…';
    try {
      await apiRequest(`${API}/${recipeId}/cover`, { method: "POST", body: formData });
      state.coverVersions.set(recipeId, Date.now());
      image.src = recipeImageUrl(recipeId);
      reportSuccess("Обкладинку оновлено", "Зображення збережено для цього рецепта.");
    } catch (error) {
      if (error.name !== "AbortError") image.src = recipeImageUrl(recipeId);
    } finally {
      URL.revokeObjectURL(previewUrl);
      input.disabled = false;
      label.removeAttribute("aria-busy");
      labelText.textContent = "Змінити обкладинку";
      input.value = "";
    }
  });
}

async function renderRecipeForm(id, signal) {
  const isEdit = id !== null;
  main.innerHTML = pageShell(
    isEdit ? "Редагування рецепта" : "Новий рецепт",
    isEdit ? "Оновіть свій рецепт" : "Поділіться улюбленою стравою"
  );
  const target = document.querySelector("#routeContent");
  try {
    const [categories, recipe] = await Promise.all([
      apiRequest("/api/categories", { signal }),
      isEdit ? apiRequest(`${API}/${id}`, { signal }) : Promise.resolve(null)
    ]);
    if (signal.aborted) return;
    target.innerHTML = isEdit ? recipePanel(recipe, { editable: true }) : "";
    const existingPanel = isEdit ? target.querySelector(".dialog-body") : null;
    const formMarkup = `<form class="register-form" id="recipeForm" novalidate>
      <input name="title" type="text" maxlength="200" placeholder="Назва рецепта" aria-label="Назва рецепта" value="${escapeHtml(recipe?.title || "")}" required>
      <input name="description" type="text" maxlength="4000" placeholder="Короткий опис" aria-label="Короткий опис" value="${escapeHtml(recipe?.description || "")}" required>
      <input name="ingredients" type="text" maxlength="4000" placeholder="Інгредієнти" aria-label="Інгредієнти" value="${escapeHtml(recipe?.ingredients || "")}" required>
      <input name="instructions" type="text" maxlength="10000" placeholder="Інструкція" aria-label="Інструкція" value="${escapeHtml(recipe?.instructions || "")}" required>
      <input name="cookingTimeInMinutes" type="number" min="1" max="1440" placeholder="Час приготування, хв" aria-label="Час приготування, хвилини" value="${recipe?.cookingTimeInMinutes || ""}" required>
      <label class="select-wrap"><span class="sr-only">Категорія рецепта</span><select name="categoryId" required>
        <option value="">Оберіть категорію</option>
        ${categories.map(category => `<option value="${category.id}"${category.id === recipe?.categoryId ? " selected" : ""}>${escapeHtml(category.name)}</option>`).join("")}
      </select><span class="select-chevron" aria-hidden="true">⌄</span></label>
      <button class="register-button" type="submit">${isEdit ? "Зберегти зміни" : "Створити рецепт"}</button>
    </form>`;
    if (existingPanel) {
      const section = document.createElement("section");
      section.className = "dialog-section";
      section.innerHTML = `<h3>Дані рецепта</h3>${formMarkup}`;
      existingPanel.append(section);
      initializeCoverPreview(target, id);
    } else {
      target.innerHTML = `<article class="recipe-card" style="grid-column:1/-1;cursor:default"><div class="card-body"><div class="dialog-body">${formMarkup}</div></div></article>`;
    }
    target.querySelector("#recipeForm").addEventListener("submit", event =>
      saveRecipe(event, id));
  } catch (error) {
    if (!signal.aborted) target.innerHTML = '<div class="empty-state"><span class="empty-icon">!</span><h3>Не вдалося завантажити форму</h3><p>Спробуйте оновити сторінку.</p></div>';
  }
}

async function saveRecipe(event, id) {
  event.preventDefault();
  const form = event.currentTarget;
  if (!form.reportValidity()) return;
  const button = form.querySelector("button[type=submit]");
  const originalLabel = button.textContent;
  button.disabled = true;
  button.textContent = "Зберігаємо…";
  const formData = new FormData(form);
  const payload = {
    title: formData.get("title"),
    description: formData.get("description"),
    ingredients: formData.get("ingredients"),
    instructions: formData.get("instructions"),
    cookingTimeInMinutes: Number(formData.get("cookingTimeInMinutes")),
    categoryId: Number(formData.get("categoryId"))
  };
  try {
    const recipe = await apiRequest(
      id === null ? API : `${API}/${id}`,
      {
        method: id === null ? "POST" : "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(payload)
      }
    );
    reportSuccess(id === null ? "Рецепт створено" : "Зміни збережено", "Дані рецепта успішно оновлено.");
    navigate(`/recipes/${recipe.id}`);
  } catch (error) {
    if (error.name !== "AbortError") {
      button.disabled = false;
      button.textContent = originalLabel;
    }
  }
}

async function initializeApp() {
  try {
    const response = await fetch("/api/registrations/me");
    if (response.ok && response.status !== 204) state.user = await response.json();
  } catch {
    state.user = null;
  }
  updateAuthNavigation();
  renderRoute();
}

initializeApp();
