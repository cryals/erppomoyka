# C# Runtime, мост JS <-> C#, спрайты и ограничения SS14 / CEF

Этот справочник описывает внутреннее устройство подсистемы `Content.Client/_Arcane/SwkWebUI/` и `SwkWebUI/src/bridge.ts`, все виртуальные эндпоинты `http://swk.local/` и жесткие ограничения песочницы SS14 + CEF, нарушение которых приводит к крашам или нерабочему рендеру.

---

## 1. Архитектура C# Runtime (`Content.Client/_Arcane/SwkWebUI/`)

| Файл | Назначение и ключевой API |
| --- | --- |
| `SwkUiCVars.cs` | Клиентские CVar режима UI и настроек SWK + хелперы нормализации значений |
| `SwkWebUiSupport.cs` | `IsSwkEnabled()`, `CreateFallbackWindow<T>(this BoundUserInterface)`, `BuildPreferencesJson(IConfigurationManager)`, `ResolveUiLang()` |
| `SwkJson.cs` | Sandbox-safe JSON сериализатор `SwkJsonWriter` (включая `PropColor`, `QuoteForJs`) и парсер `SwkJsonParser` -> `SwkJsonNode` |
| `SwkWindow.cs` | Базовый `FancyWindow` с встроенным `SwkWebViewHost`, `PushStateJson(string)`, абстрактным `HandleAction(string, SwkJsonNode)` и событием `OnFallbackToLegacy` |
| `SwkWebViewHost.cs` | Контейнер `WebViewControl` + `SwkSpriteCaptureControl` + `SwkSkeletonOverlay`, перехват запросов `http://swk.local/*`, очередь сообщений, ресайз-дебаунс, синхронизация CVar |
| `SwkSkeletonOverlay.cs` | Нативный SS14-контрол с анимированным шиммер-скелетоном, закрывающий WebView до первого paint и во время drag-resize |
| `SwkSpriteCaptureControl.cs` | Рендер живых `EntityUid` и `EntityPrototype` в PNG через Clyde `RenderInRenderTarget` + ImageSharp с глобальным кэшем прототипов |
| `Windows/Swk*.cs` | Конкретные классы окон-адаптеров, наследующие `SwkWindow` |

### Требование проектных файлов (`WebView.props`)

Оба клиентских `.csproj` - базовый `Content.Client/Content.Client.csproj` и запускаемый entry-проект `Content.Trauma.Client/Content.Trauma.Client.csproj` - должны импортировать:

```xml
<Import Project="../RobustToolbox/Imports/WebView.props" />
```

Если этот импорт отсутствует в запускаемом клиентском проекте, в его `.deps.json` не попадут нативные библиотеки `Robust.Natives.Cef.*`, `IWebViewManager` упадет в headless-режим, и `SwkWebUiSupport.IsSwkEnabled()` всегда будет возвращать `false`.

---

## 2. Виртуальный домен `http://swk.local/` и протокол моста

`WebViewControl` полностью изолирован от внешней сети: `HandleBeforeBrowse` отменяет любую навигацию кроме `http://swk.local/index.html`, а `HandleResourceRequest` пропускает только `GET`-запросы на `http://swk.local/*` и отменяет любые загрузки (`IsDownload`) и попытки выхода из каталога (`..`).

### Эндпоинты `http://swk.local`

| URL | Назначение | MIME / Статус |
| --- | --- | --- |
| `http://swk.local/index.html?view=<name>` | Точка входа SPA из `Resources/SwkWebUI/index.html` | `text/html`, 200 |
| `http://swk.local/assets/*` | JS/CSS/шрифты/ассеты Vite-бандла из `Resources/SwkWebUI/` | `text/javascript`, `text/css`, `font/woff2`, и др., 200 |
| `http://swk.local/__swk__/msg?action=<act>&data=<b64url>` | Сообщение JS -> C# (полезная нагрузка JSON в Base64Url UTF-8) | `text/plain`, 204 |
| `http://swk.local/__swk__/sprite?key=<key>&v=<ver>` | PNG-спрайт живой сущности из кэша текущего окна | `image/png`, 200 / 404 |
| `http://swk.local/__swk__/proto?id=<protoId>&v=<ver>` | PNG-спрайт прототипа из глобального кэша `SwkSpriteCaptureControl` | `image/png`, 200 / 404 |
| `http://swk.local/__swk__/asset?path=/Textures/...png` | Прямая раздача статического PNG из `Resources/Textures/` | `image/png`, 200 / 404 |
| `http://swk.local/__swk__/font/<file>.ttf` | Раздача кастомных шрифтов из `Resources/Fonts/` (добавляются в `HandleResourceRequest` по белому списку) | `font/ttf`, 200 / 404 |

### Направление C# -> JS (`window.__swkReceive`)

C# отправляет JSON-конверты через `_webView.ExecuteJavaScript(...)` и `SwkJsonWriter.QuoteForJs(json)`:

```ts
export interface SwkBridgeEnvelope<T = unknown> {
  type: 'prefs' | 'state' | 'sprite' | 'proto_sprite';
  view?: string;
  title?: string;
  prefs?: Partial<SwkPreferences>;
  data?: T;
  key?: string;
  id?: string;
  v?: number;
}
```

- `type: 'prefs'` - актуальные тема, режим, геометрия, профиль и скорость анимации, язык (`ru`/`en`). Пушится автоматически при `__ready` и при каждом изменении любого `SwkUiCVars.*`.
- `type: 'state'` - состояние активного экрана (`view`, `data`). Если `SendState(...)` вызван до `__ready`, JSON сохраняется в `_pendingStateJson` и отправляется сразу после рукопожатия.
- `type: 'sprite'` - уведомление, что PNG для живой сущности `key` отрендерен (версия `v`).
- `type: 'proto_sprite'` - уведомление, что PNG для прототипа `id` готов (версия `v`).
- **Pre-ready flush:** все спрайты, успевшие отрендериться до `__ready`, хранятся в `_entitySpriteVersions` / `_protoSpriteVersions` и автоматически досылаются в `FlushCapturedSprites()` сразу после `__ready`.

### Направление JS -> C# (`sendAction`)

Функция `sendAction(action, payload?)` в `SwkWebUI/src/bridge.ts` кодирует `payload` в Base64Url и делает `fetch('http://swk.local/__swk__/msg?...')`.

Зарезервированные системные действия (обрабатываются в `SwkWebViewHost.FrameUpdate`):
- `__ready` - SPA смонтирован и готов принимать `prefs`, `state` и спрайты;
- `__painted` - подтверждение двойного `requestAnimationFrame` после `__swkRequestPaintAck()` (плавно скрывает `SwkSkeletonOverlay`);
- `__close` - запрос закрыть окно (например по клавише `Escape` в `App.tsx`);
- `__fallback` - аварийный или явный переход на Legacy UI с полем `{ reason?: string }`.

Любые другие `action` передаются в `SwkWindow.HandleAction(string action, SwkJsonNode payload)`.

---

## 3. Анти-артефактный скелетон (`SwkSkeletonOverlay`)

CEF в offscreen-режиме (OSR) может кратковременно показывать старый или смещенный по stride буфер текстуры при первом открытии и при перетаскивании границ окна. `SwkWebViewHost` решает это автоматически:

1. При создании `SwkWebViewHost` сразу показывает `SwkSkeletonOverlay` поверх `WebViewControl`.
2. После `__ready` и доставки первого состояния хост вызывает `window.__swkRequestPaintAck()`, который ждет два `requestAnimationFrame` и шлет `__painted` -> скелетон плавно затухает (`BeginFadeOut()`).
3. При изменении `PixelSize` в `Resized()` скелетон мгновенно включается (`ShowImmediately()`), запускается дебаунс `0.22s`, затем снова запрашивается `__swkRequestPaintAck()` -> после `__painted` (или страховочного таймаута `0.65s`) скелетон плавно исчезает.
4. Если SPA не прислал `__ready` за `10s`, автоматически вызывается `TriggerFallback("WebView ready timeout")`.

Новым окнам не нужно настраивать скелетон вручную - он встроен в `SwkWindow` / `SwkWebViewHost`.

---

## 4. Захват спрайтов (`SwkSpriteCaptureControl`)

Вместо ручной склейки RSI-слоев в JS используй встроенный захват через движок Clyde:

### Живые сущности (с динамическими слоями, цветом жидкости, состоянием)

- В C# окне:
  ```csharp
  Host.RequestEntitySprite("beaker", beakerEntity, Direction.South);
  // Когда сущность извлечена:
  Host.ClearEntitySprite("beaker");
  ```
- В React view:
  ```tsx
  const sprites = useSprites();
  const ver = sprites.entities['beaker'];
  {ver && <img src={entitySpriteUrl('beaker', ver)} alt="" className="my-pixel-sprite" />}
  ```

### Прототипы сущностей (каталоги, рецепты, витрины - глобальный кэш)

- В C# окне:
  ```csharp
  Host.RequestPrototypeSprite(entry.PrototypeId);
  ```
- В React view:
  ```tsx
  const sprites = useSprites();
  const ver = sprites.protos[item.protoId];
  {ver && <img src={protoSpriteUrl(item.protoId, ver)} alt="" className="my-pixel-sprite" />}
  ```
- Примечания:
  - `SwkSpriteCaptureControl` рендерит батчами (до 12 живых сущностей и до 8 новых прототипов за кадр) через `Draw(IRenderHandle)` с асинхронным GPU PBO readback (`CopyPixelsToMemory<Rgba32>`). Внутри `RenderInRenderTarget` обязательно сбрасываются `SetScissor(null)` и `DrawingHandleScreen.SetTransform(Matrix3x2.Identity)`, а `IRenderTexture` освобождается строго внутри колбэка `CopyPixelsToMemory` (никогда до него!).
  - Контрол держит минимальный ненулевой размер `1x1`, чтобы `UserInterfaceManager` не отбрасывал `Draw()`.
  - Временные клиентские сущности для прототипов автоматически удаляются на следующем кадре и в `ExitedTree()` / `Dispose()`.
  - Готовые PNG прототипов лежат в статическом `GlobalProtoPngCache` и переиспользуются мгновенно между разными окнами.

### Статические текстуры и кастомные шрифты

- Статический PNG из `Resources/Textures/**`:
  `http://swk.local/__swk__/asset?path=/Textures/Interface/.../icon.png` (проверяется префикс `/Textures/`, расширение `.png` и отсутствие `..`).
- Кастомный шрифт из `Resources/Fonts/**`:
  добавь явный маршрут в `SwkWebViewHost.HandleResourceRequest` по аналогии с `/__swk__/font/...` (MIME `font/ttf` или `font/woff2`) и подключи его через `@font-face` в `SwkWebUI/src/styles/app.scss`.

---

## 5. Клиентские CVar и живые настройки (`SwkUiCVars`)

| CVar | Ключ | Допустимые значения | По умолчанию |
| --- | --- | --- | --- |
| `SwkUiCVars.UiMode` | `swk.ui_mode` | `"swk"`, `"legacy"` | `"swk"` |
| `SwkUiCVars.Palette` | `swk.palette` | `"nanotrasen"` (Navy), `"ss14-system"` (Cyan) | `"nanotrasen"` |
| `SwkUiCVars.ColorMode` | `swk.color_mode` | `"dark"`, `"light"` | `"dark"` |
| `SwkUiCVars.Shape` | `swk.shape` | `"nano"` (Chamfer), `"tgui"` (Sharp) | `"nano"` |
| `SwkUiCVars.MotionProfile` | `swk.motion_profile` | `"expressive"`, `"standard"`, `"reduced"`, `"off"` | `"expressive"` |
| `SwkUiCVars.AnimationSpeed` | `swk.animation_speed` | `0.5f` .. `2.0f` | `1.0f` |

Все 6 CVar объявлены с `CVar.CLIENTONLY | CVar.ARCHIVE`. Изменение палитры, темы, геометрии, профиля или скорости анимаций в настройках применяется ко всем открытым SWK-окнам в реальном времени через подписку в `SwkWebViewHost`.

---

## 6. Критические ограничения SS14 Sandbox и CEF (обязательно знать)

Нарушение любого пункта ниже приводит к падению клиента при старте, рендере или фоллбэке:

1. **Запрещенные типы в песочнице (`res.typecheck`):**
   - **НЕЛЬЗЯ** использовать `System.Text.Json`, `System.Reflection`, `System.Uri`, `System.UriKind` в `Content.Client` / `Content.Arcane.Client`.
   - **ВСЕГДА** используй `SwkJsonWriter` / `SwkJsonParser` из `SwkJson.cs` и ручной разбор URL/строк.
2. **MIME-типы в `CefResponse.MimeType`:**
   - **НЕЛЬЗЯ** добавлять `; charset=utf-8` (например `"text/html; charset=utf-8"`). Chromium/CEF воспринимает MIME с параметрами как некорректный и отображает исходный текст HTML как `text/plain`!
   - **ВСЕГДА** передавай строго `type/subtype`: `"text/html"`, `"text/javascript"`, `"text/css"`, `"image/png"`, `"font/woff2"`, `"font/ttf"`.
3. **Потокобезопасность CEF:**
   - `HandleBeforeBrowse` и `HandleResourceRequest` вызываются из фонового IO-потока CEF. Внутри них нельзя обращаться к `IEntityManager`, контролам UI или вызывать события окон напрямую - складывай данные в `ConcurrentQueue` / `ConcurrentDictionary` и разбирай в `FrameUpdate`.
4. **Запрет синхронной мутации дерева UI в `FrameUpdate`:**
   - Закрытие/открытие окон (`Close()`, `OpenLegacy()`, `OnAction`, `OnFallbackRequested`) синхронно внутри `Control.FrameUpdate` ломает обход `WindowRoot.Children` (`InvalidOperationException: Collection was modified`).
   - **ВСЕГДА** оборачивай мутации дерева окон, инициированные из `FrameUpdate`, в `UserInterfaceManager.DeferAction(...)`.
5. **Повторная регистрация окна в `BoundUserInterface`:**
   - Повторный вызов `bui.CreateWindow<T>()` для того же BUI вызывает `DebugTools.Assert(!_registeredControls.ContainsKey(bui))` в `UserInterfaceSystem.RegisterControl`.
   - При фоллбэке на Legacy **всегда** отписывай `_swkWindow.OnClose -= Close;` до `_swkWindow.Close();` и открывай Legacy через `this.CreateFallbackWindow<TLegacyWindow>()`.
6. **Сериализация `Robust.Shared.Maths.Color`:**
   - `Color.ToString()` возвращает строку вида `#RRGGBBAA` (или формат RGBA), поэтому `"#" + color` дает невалидный CSS-цвет `##...`.
   - **ВСЕГДА** используй `w.PropColor("color", color)` (генерирует валидный `#RRGGBB` через `color.ToHexNoAlpha()`).
7. **Анализаторы Robust (`RA0049` / `RA0051`):**
   - Каждый класс с `[Dependency]` обязан иметь модификатор `partial`.
   - Поля `[Dependency]` не могут быть `readonly`.
8. **Не модифицируй `RobustToolbox/`:**
   - Вся WebUI-обвязка строится строго поверх публичного API `Robust.Client.WebView` на стороне контента.
9. **Повторное открытие переиспользуемого `SwkWindow`:**
   - `WebViewControl` в `Robust.Client.WebView` при `EnteredTree()` создает текстуру `1x1` и пересоздает ее только в `Resized()`. Если переиспользовать старый `WebViewControl` с уже сохраненным `Size`, `Resized()` не вызовется и `SetSubImage` упадет с `ArgumentOutOfRangeException`. `SwkWebViewHost` автоматически пересоздает свежий `WebViewControl` в `ExitedTree()` / `EnteredTree()`.
10. **Дедупликация `Update()` и `RequestEntitySprite()`:**
   - Если `BoundUserInterface.Update()` вызывается каждый кадр, обязательно сравнивай сигнатуру состояния/спрайтов перед `Host.RequestEntitySprite(...)` и `PushStateJson(...)`, иначе покадровый захват GPU PBO + `ExecuteJavaScript` просадит FPS и забьет очередь запросов `http://swk.local`.
