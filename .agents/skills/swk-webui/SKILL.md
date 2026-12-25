---
name: swk-webui
description: Build and migrate SS14 client interfaces from Legacy XAML/UI to SPACE-WEB-KIT (SWK) WebUI over Robust.Client.WebView (CEF). Covers BoundUserInterface/EUI/UIController migration, C# SwkWindow & JSON bridge, live entity/prototype sprites, React views, @swk/components usage, design tokens, M3E motion, and SS14 sandbox/CEF constraints.
---

# swk-webui

## Когда применять

Используй этот скилл при любой работе с SPACE-WEB-KIT (SWK) WebUI:

- перевод существующего Legacy UI (XAML `BoundUserInterface`, `BaseWindow`, `UIController`, `EUI`) на WebUI;
- создание нового окна или view на React + `@swk/components`;
- работа с C#-инфраструктурой `Content.Client/_Arcane/SwkWebUI/` (мост JS <-> C#, захват спрайтов, скелетон-оверлей, настройки SWK);
- подбор, стилизация и компоновка компонентов `@swk/components`, токенов `@swk/design-system`, иконок Material Symbols и анимаций M3E.

Серверная валидация, игровая авторитетность и сетевые контракты BUI/EUI остаются в сфере скиллов `bound-user-interface`, `eui` и `security-and-validation`.

## Подходит ли интерфейс для SWK WebUI

- **Подходит (переводим на SWK WebUI):** окна устройств и машин (`BoundUserInterface`), терминалы и консоли, формы, таблицы, списки, меню с вкладками, графики, инвентарные/каталожные сетки, модальные диалоги, служебные/админские панели (`BaseWindow` / `UIController` / `EUI`).
- **Не подходит (оставляем нативным SS14 UI):** прозрачный игровой HUD поверх вьюпорта, хотбары, тултипы над тайлами мира, живые камеры/миникарты реального времени с попиксельным кликом по миру, сверхлегкие однострочные оверлеи, где WebView-контекст избыточен.

## Карта ключевых директорий и файлов

| Слой | Путь в репозитории | Назначение |
| --- | --- | --- |
| C# WebUI runtime | `Content.Client/_Arcane/SwkWebUI/` | `SwkWindow`, `SwkWebViewHost`, `SwkWebUiSupport`, `SwkJson`, `SwkSkeletonOverlay`, `SwkSpriteCaptureControl`, `SwkUiCVars` |
| C# окна-адаптеры | `Content.Client/_Arcane/SwkWebUI/Windows/` | Классы `Swk<Feature>Window : SwkWindow` для конкретных экранов |
| SPA корень | `SwkWebUI/` | Vite + React 19 + TypeScript 5.8 + SCSS сборка (`package.json`, `vite.config.ts`, `tsconfig.json`) |
| SPA ядро и мост | `SwkWebUI/src/` | `main.tsx`, `App.tsx` (роутер `view` и `SpriteContext`), `bridge.ts`, `i18n.ts`, `styles/app.scss` |
| React views | `SwkWebUI/src/views/` | Экраны `<Feature>View.tsx`, рендеримые внутри `App.tsx` |
| Библиотека компонентов | `SwkWebUI/packages/components/` | Алиас `@swk/components` - все UI-компоненты, иконки (`Icon`), хуки M3E (`motion/index.ts`) и их SCSS |
| Дизайн-система и токены | `SwkWebUI/packages/design-system/` | Алиас `@swk/design-system` - примитивы, темы, M3E-кривые, спецификации компонентов |
| Собранный бандл | `Resources/SwkWebUI/` | Выход `pnpm build` из `SwkWebUI/`, загружаемый клиентом через `IResourceManager` |

## До изменения (обязательный preflight)

1. Найди **фактический активный** C# `BoundUserInterface`, `UIController`, `EUI` или команду для целевого меню. Обязательно проверь, не переопределен ли контроллер или BUI в `Content.Arcane.Client` или другом форк-модуле (не редактируй неиспользуемый ванильный BUI впустую).
2. Прочитай существующее Legacy-окно и его XAML/code-behind целиком: выпиши **все** отображаемые данные, состояния ошибок/блокировок, живые спрайты/превью и **все** исходящие сообщения (`SendMessage` / `SendPredictedMessage` / команды), чтобы при переводе на WebUI не потерять ни одной функции и телеметрии.
3. Проверь владельца изменяемых файлов по `.agents/rules/architecture-and-ownership.md` и `.agents/rules/arcane-edit-markers.md`:
   - новые файлы в `Content.Client/_Arcane/SwkWebUI/` и `SwkWebUI/` - Arcane-owned, маркеры не ставятся;
   - правки в существующих унаследованных `Content.Client/**` / `Content.Trauma.*/**` - минимальные и строго с маркерами `// Arcane` / `// Arcane-Start` .. `// Arcane-End` / `// Arcane-Edit`.
4. Не трогай `RobustToolbox/` и не изменяй строки `SPDX-`.

## Краткий алгоритм перевода меню с Legacy на SWK WebUI

1. **C# окно (`Content.Client/_Arcane/SwkWebUI/Windows/Swk<Feature>Window.cs`):**
   - унаследуй от `SwkWindow(viewName, initialSize, minSize)`;
   - сериализуй состояние только через `SwkJsonWriter` (передавай готовые локализованные строки сущностей/реагентов/категорий с клиента, цвета через `PropColor`);
   - запрашивай живые спрайты сущностей через `Host.RequestEntitySprite(...)`, а спрайты прототипов - через `Host.RequestPrototypeSprite(...)`;
   - обрабатывай действия из React в `HandleAction(string action, SwkJsonNode payload)` и пробрасывай события наружу в BUI/контроллер (окно само не решает игровую авторитетность).
2. **Подключение переключения Legacy <-> SWK и фоллбэка:**
   - при открытии проверяй `SwkWebUiSupport.IsSwkEnabled()` динамически (чтобы настройка в игре работала без перезапуска);
   - в `BoundUserInterface` кэшируй последнее `BoundUserInterfaceState` и реализуй `OpenSwk()` + `OpenLegacy(bool isFallback = false)`;
   - при фоллбэке в BUI **всегда** отписывай `OnClose -= Close` перед закрытием SWK-окна и создавай Legacy-окно через `this.CreateFallbackWindow<TLegacyWindow>()` (а не `CreateWindow<T>()`!).
3. **React View (`SwkWebUI/src/views/<Feature>View.tsx`):**
   - собирай интерфейс из готовых компонентов `@swk/components` (`Card`, `Tab`, `Table`, `Button`, `ButtonGroup`, `Input`, `Search`, `Select`, `Progress`, `Badge`, `Label`, `Alert`, `Modal`, `Tooltip` и др.) - не верстай сырые HTML-таблицы, самописные селекты и фейковые вкладки;
   - зарегистрируй `case '<view_name>':` в `SwkWebUI/src/App.tsx`;
   - вынеси подписи оболочки (кнопки, заголовки колонок, пустые состояния) в `SwkWebUI/src/i18n.ts` (`ru` и `en`), используя локализацию `Loc.GetString(...)` со стороны C# для игровых терминов;
   - стили конкретного view добавляй в `SwkWebUI/src/styles/app.scss` с уникальным префиксом (например `.swk-v-<feature>__*`), **никогда** не переопределяя базовые классы компонентов `.swk-select`, `.swk-btn`, `.swk-input`, `.swk-tab`, `.swk-card`, `.swk-table`.
4. **Сборка и проверка:**
   - собери SPA: `pnpm build` в `SwkWebUI/` (выполнит `tsc --noEmit && vite build` и обновит `Resources/SwkWebUI/`);
   - собери клиент: `dotnet build Content.Trauma.Client/Content.Trauma.Client.csproj`;
   - проверь `git diff --check` и убедись, что клиент проходит песочницу (`res.typecheck`), окно открывается без артефактов, корректно ресайзится, работает в обеих темах (`dark`/`light`) и обеих палитрах (`nanotrasen`/`ss14-system`), а переключение на Legacy не вызывает исключений.

## Критические правила и границы (кратко)

- **Песочница SS14 (`res.typecheck`):** в C# `Content.Client` запрещены `System.Text.Json`, рефлексия, `System.Uri` и `System.UriKind`. Используй `SwkJsonWriter` / `SwkJsonParser` и ручной строковый разбор.
- **Потокобезопасность и цикл кадра:** колбэки CEF работают в фоновом потоке; мутации дерева UI (открытие/закрытие окон, фоллбэк) запрещены синхронно внутри `FrameUpdate` - `SwkWebViewHost` уже откладывает их через `UserInterfaceManager.DeferAction(...)`.
- **Заголовок окна:** не дублируй внутри React шапку нативного `FancyWindow` (заголовок и кнопка закрытия уже рисуются окном SS14).
- **DI в C#:** классы с `[Dependency]` обязаны быть `partial`, а сами поля - не `readonly` (`RA0049`/`RA0051`).
- **Цвета:** передавай `Robust.Shared.Maths.Color` через `SwkJsonWriter.PropColor("color", color)`, никогда не пиши `"#" + color`.

## References (читай по конкретному триггеру)

- [Гайд миграции Legacy -> SWK WebUI](references/legacy-to-webui-migration.md): Читай обязательно при переводе любого Legacy-меню (`BoundUserInterface`, `BaseWindow`, `UIController`, `EUI`) или создании нового SWK-окна - содержит полные шаблоны C# и React, паттерны фоллбэка, работу со спрайтами, i18n и чеклист проверки.
- [C# Runtime, мост, спрайты и ограничения SS14/CEF](references/runtime-bridge-and-constraints.md): Читай при работе с `Content.Client/_Arcane/SwkWebUI/`, добавлении эндпоинтов `http://swk.local/*`, шрифтов, захвате спрайтов (`SwkSpriteCaptureControl`), скелетоне (`SwkSkeletonOverlay`), CVar или отладке падений песочницы/CEF.
- [Каталог компонентов @swk/components, иконок и хуков](references/components-catalog.md): Читай при проектировании и верстке любого React view - содержит карту файлов, таблицу соответствия Legacy XAML -> SWK, полный каталог всех компонентов с точными пропами, реестр иконок `Icon` и хуки M3E (`usePresence`, `useCollapsible`, `useSlidingIndicator`, `useNavigationDirection`, `getStaggerStyle`).
- [Дизайн-система, CSS-токены, темы, M3E и антипаттерны](references/design-system-and-styling.md): Читай при стилизации view, работе с CSS-переменными, темами (`nanotrasen`/`ss14-system`, `dark`/`light`, `nano`/`tgui`), анимациями M3E и проверке, чтобы не сломать классы `.swk-*`.
