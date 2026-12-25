# Гайд миграции меню с Legacy SS14 UI на SPACE-WEB-KIT (SWK) WebUI

Этот документ описывает полный сквозной процесс перевода любого Legacy-интерфейса SS14 (`BoundUserInterface`, `UIController` / `BaseWindow`, `EUI`) на SPACE-WEB-KIT WebUI с сохранением полной функциональности, обратной совместимости и безопасного переключения обратно на Legacy.

---

## Шаг 1. Аудит Legacy-интерфейса до написания кода

Перед созданием новых файлов собери полную карту исходного интерфейса:

1. **Найди реального владельца UI:**
   - Для entity-owned UI найди `UiKey` в `*.Shared` и поищи атрибуты `[BoundUserInterface(typeof(...), ...)]` или регистрации в `Content.Arcane.Client` и `Content.Client`.
   - **Критично:** в форке один и тот же `UiKey` или прототип устройства может использовать отдельный `BoundUserInterface` в `Content.Arcane.Client` (или другом модуле), а не ванильный класс в `Content.Client`. Проверяй, какой именно класс указан в `UserInterfaceComponent` у прототипа сущности!
   - Для окон без сущности найди `UIController`, `BaseEui` или клиентскую команду, которая открывает окно.
2. **Выпиши полный контракт данных и действий:**
   - Какие `BoundUserInterfaceState` / сетевые сообщения приходят от сервера (`UpdateState` / `ReceiveMessage`) или читаются с компонентов сущности в `FrameUpdate`?
   - Какие клиентские действия отправляются наружу (`SendMessage(...)`, `SendPredictedMessage(...)`, консольные команды, вызовы систем)?
   - Какие есть визуальные превью (сущности внутри слотов/контейнеров, `SpriteView`, `EntityPrototypeView`, графики, индикаторы температуры/заряда/давления, цветовые маркеры, состояния блокировки/доступа/перегрузки)?
   - Какие есть опасные действия, требующие подтверждения (например двойной клик)?
3. **Зафиксируй правило полноты:** новый SWK-интерфейс должен сохранять 100% данных и возможностей Legacy-версии. Улучшение UX (поиск, вкладки, сетка/список, визуальные графики, превью спрайтов) приветствуется, но ничего из полезной телеметрии или управления терять нельзя.

---

## Шаг 2. Выбор паттерна интеграции на C#

### Паттерн A: `BoundUserInterface` (UI, привязанный к сущности)

Типовой контракт в BUI должен обеспечивать:
- динамический выбор SWK или Legacy в `Open()` через `SwkWebUiSupport.IsSwkEnabled()`;
- кэширование последнего состояния (`_lastState`) для повторного воспроизведения при аварийном фоллбэке на Legacy;
- безопасный фоллбэк без падения `UserInterfaceSystem.RegisterControl` и без модификации дерева UI во время `FrameUpdate`.

Шаблон доработки существующего `BoundUserInterface`:

```csharp
// Arcane-Start
using Content.Client._Arcane.SwkWebUI;
using Content.Client._Arcane.SwkWebUI.Windows;
// Arcane-End

public sealed class ExampleDeviceBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private ExampleDeviceWindow? _window;

    // Arcane-Start
    private SwkExampleDeviceWindow? _swkWindow;
    private ExampleDeviceBoundUserInterfaceState? _lastState;
    // Arcane-End

    public ExampleDeviceBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        // Arcane-Start
        if (SwkWebUiSupport.IsSwkEnabled())
        {
            OpenSwk();
            return;
        }

        OpenLegacy();
        // Arcane-End
    }

    // Arcane-Start
    private void OpenSwk()
    {
        _swkWindow = this.CreateWindow<SwkExampleDeviceWindow>();
        _swkWindow.SetEntity(Owner); // если окну нужен доступ к сущности/компонентам/спрайтам
        _swkWindow.OnFallbackToLegacy += FallbackToLegacy;

        // Подписка на действия из SWK-окна -> стандартные сообщения BUI
        _swkWindow.OnTogglePower += () => SendMessage(new ExampleTogglePowerMessage());
        _swkWindow.OnSelectItem += id => SendMessage(new ExampleSelectItemMessage(id));

        if (_lastState != null)
            _swkWindow.UpdateState(_lastState);
    }

    private void FallbackToLegacy()
    {
        if (_swkWindow != null)
        {
            // ОБЯЗАТЕЛЬНО: сначала отпиши закрытие BUI, иначе Close() закроет весь BUI!
            _swkWindow.OnClose -= Close;
            _swkWindow.OnFallbackToLegacy -= FallbackToLegacy;
            _swkWindow.Close();
            _swkWindow = null;
        }

        OpenLegacy(isFallback: true);
    }

    private void OpenLegacy(bool isFallback = false)
    {
        // КРИТИЧНО: при фоллбэке используй CreateFallbackWindow<T>(),
        // а НЕ CreateWindow<T>() (иначе сработает DebugTools.Assert в RegisterControl).
        _window = isFallback
            ? this.CreateFallbackWindow<ExampleDeviceWindow>()
            : this.CreateWindow<ExampleDeviceWindow>();

        // Обычная подписка Legacy-окна на сообщения BUI
        _window.OnTogglePower += () => SendMessage(new ExampleTogglePowerMessage());
        _window.OnSelectItem += id => SendMessage(new ExampleSelectItemMessage(id));

        if (_lastState != null)
            _window.UpdateState(_lastState);
    }
    // Arcane-End

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not ExampleDeviceBoundUserInterfaceState cast)
            return;

        // Arcane-Start
        _lastState = cast;
        _swkWindow?.UpdateState(cast);
        // Arcane-End

        _window?.UpdateState(cast);
    }
}
```

**Важно для `BoundUserInterface`:**
- Если BUI лежит в унаследованном файле (`Content.Client/**`, `Content.Trauma.*/**`), соблюдай `.agents/rules/arcane-edit-markers.md`: ставь `// Arcane-Start` / `// Arcane-End`, добавляй `using` в отдельную отсортированную финальную группу и не переформатируй чужие строки.
- Если BUI лежит в `Content.Arcane.Client/**` (owner-local), Arcane-маркеры не ставятся.
- Если Legacy-окно получает доп. события (например `ReceiveMessage`, `OnProtoReload`, подписки на `EntitySystem`), прокидывай их одинаково и в `_swkWindow`, и в `_window`.

---

### Паттерн B: `UIController`, `BaseWindow`, `EUI` или команда

Для окон без `BoundUserInterface` (например глобальных меню, админ-панелей, модалок голосования, EUI):

1. Проверяй `SwkWebUiSupport.IsSwkEnabled()` **в момент открытия/переключения** (`Open()` / `Toggle()`), а не один раз в `Initialize()`. Тогда игрок сможет переключить режим Legacy <-> SWK в настройках и сразу открыть меню в новом режиме без перезапуска клиента.
2. Храни ссылки на оба возможных окна (`_legacyWindow` и `_swkWindow`) и при открытии одного корректно закрывай другое, если режим сменился.
3. Подпиши `_swkWindow.OnFallbackToLegacy`: внутри отпиши обработчики, закрой `_swkWindow`, обнули ссылку и открой `_legacyWindow` с актуальным состоянием.
4. Для `BaseEui`: `Opened()` выбирает SWK или Legacy, `HandleState(EuiStateBase state)` кэширует состояние и обновляет активное окно, `Closed()` закрывает оба (если открыты), а `SendMessage(EuiMessageBase)` вызывается из событий окна.

---

## Шаг 3. Создание C# окна-адаптера (`SwkWindow`)

Создай новый файл в `Content.Client/_Arcane/SwkWebUI/Windows/Swk<Feature>Window.cs` (это Arcane-owned путь - маркеры не нужны).

### Базовые требования к `Swk<Feature>Window`

1. Класс **обязан** быть `public sealed partial class Swk<Feature>Window : SwkWindow` (модификатор `partial` обязателен, если в классе есть поля `[Dependency]`, иначе анализатор `RA0049` провалит сборку; сами поля `[Dependency]` не должны быть `readonly`, иначе `RA0051`).
2. Вызови `base(viewName, initialSize, minSize)`:
   - `viewName` - уникальный строковый идентификатор в `snake_case` (например `"example_device"`), который ровно так же используется в `switch (view)` в `SwkWebUI/src/App.tsx`.
   - `initialSize` и `minSize` подбирай плотно под контент, без лишних пустых полей и с запасом, чтобы кнопки и строки не переносились некрасиво.
3. Задай `Title` окна нативно на `FancyWindow` (например из `MetaData(entity).EntityName` или `Loc.GetString(...)`) - React не должен дублировать шапку окна.
4. Собирай JSON-состояние **только** через `SwkJsonWriter` (в песочнице SS14 запрещен `System.Text.Json`).
5. Локализованные имена сущностей, реагентов, газов, категорий и системные сообщения разрешай на C# стороне через `Loc.GetString(...)` и передавай готовыми строками в JSON.

### Полный шаблон `Swk<Feature>Window.cs`

```csharp
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.SwkWebUI.Windows;

public sealed partial class SwkExampleDeviceWindow : SwkWindow
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private EntityUid _owner;
    private ExampleDeviceBoundUserInterfaceState? _state;

    public event Action? OnTogglePower;
    public event Action<string, int>? OnSelectItem;

    public SwkExampleDeviceWindow()
        : base("example_device", new Vector2(680, 480), new Vector2(540, 380))
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("example-device-window-title");
    }

    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        if (_entMan.TryGetComponent<MetaDataComponent>(owner, out var meta))
            Title = meta.EntityName;

        // Запрос живого спрайта самой сущности (опционально)
        Host.RequestEntitySprite("device", owner);
    }

    public void UpdateState(ExampleDeviceBoundUserInterfaceState state)
    {
        _state = state;

        // 1. Запросить спрайты (если нужны превью сущностей или прототипов)
        if (state.InsertedContainer is { } netEnt)
        {
            var containerEnt = _entMan.GetEntity(netEnt);
            if (containerEnt.Valid)
                Host.RequestEntitySprite("container", containerEnt);
        }
        else
        {
            Host.ClearEntitySprite("container");
        }

        foreach (var item in state.Items)
            Host.RequestPrototypeSprite(item.PrototypeId);

        // 2. Собрать JSON-конверт { type: "state", view: "...", data: { ... } }
        var w = new SwkJsonWriter(2048);
        w.StartObject()
            .Prop("type", "state")
            .Prop("view", "example_device")
            .Property("data").StartObject()
                .Prop("powered", state.Powered)
                .Prop("charge", state.ChargePercent)
                .Prop("hasContainer", state.InsertedContainer != null)
                .Prop("statusText", Loc.GetString(state.StatusLocKey))
                .PropColor("accentColor", state.AccentColor)
                .Property("items").StartArray();

        foreach (var item in state.Items)
        {
            w.StartObject()
                .Prop("id", item.Id)
                .Prop("protoId", item.PrototypeId)
                .Prop("name", item.DisplayName)
                .Prop("count", item.Count)
                .Prop("available", item.Available)
            .EndObject();
        }

        w.EndArray()
            .EndObject()
        .EndObject();

        PushStateJson(w.ToString());
    }

    protected override void HandleAction(string action, SwkJsonNode payload)
    {
        switch (action)
        {
            case "toggle_power":
                OnTogglePower?.Invoke();
                break;

            case "select_item":
                var id = payload.GetString("id");
                var amount = Math.Clamp(payload.GetInt("amount", 1), 1, 100);
                if (!string.IsNullOrEmpty(id))
                    OnSelectItem?.Invoke(id, amount);
                break;
        }
    }
}
```

### Обновление по `FrameUpdate` (живые таймеры и опрос состояния)

Если в Legacy-окне часть состояния читается прямо в `FrameUpdate` (например тикающий таймер, прогресс-бар, список живых игроков или обновляемая телеметрия):
- не шли JSON каждый кадр без необходимости - троттль отправку (например раз в `0.2f` - `0.5f` секунды) и сравнивай хеш/ключевые поля перед вызовом `PushStateJson(...)`, чтобы не перегружать мост `ExecuteJavaScript`;
- при обновлении спрайта живой сущности (например после изменения содержимого емкости) вызывай `Host.RequestEntitySprite(key, entity)` заново - `SwkSpriteCaptureControl` перерендерит PNG и автоматически отправит новую версию `v` в React, что обновит `<img src={entitySpriteUrl(key, v)} />` без мерцания.

---

## Шаг 4. Создание React View в `SwkWebUI/`

### 4.1. Создай `SwkWebUI/src/views/<Feature>View.tsx`

- Опиши строгий TypeScript-интерфейс состояния (`export interface <Feature>State`), точно совпадающий с полями внутри `data` в `SwkJsonWriter`.
- Импортируй компоненты **только** из `@swk/components` (подробный список и пропы - в [references/components-catalog.md](components-catalog.md)).
- Используй `sendAction(action, payload)` из `../bridge` для отправки действий в C#.
- Используй `useSprites()` из `../App` + `entitySpriteUrl` / `protoSpriteUrl` из `../bridge` для спрайтов.
- Используй `tr(lang, key)` из `../i18n` для всех подписей UI-оболочки.

Пример `SwkWebUI/src/views/ExampleDeviceView.tsx`:

```tsx
import { useMemo, useState } from 'react';
import {
  Alert,
  Badge,
  Button,
  ButtonGroup,
  Card,
  Icon,
  Label,
  Placeholder,
  Progress,
  Search,
  Tab,
  type TabItem,
} from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface ExampleDeviceItem {
  id: string;
  protoId: string;
  name: string;
  count: number;
  available: boolean;
}

export interface ExampleDeviceState {
  powered: boolean;
  charge: number;
  hasContainer: boolean;
  statusText: string;
  accentColor: string;
  items: ExampleDeviceItem[];
}

interface ExampleDeviceViewProps {
  data: ExampleDeviceState;
  lang: SwkLang;
}

export function ExampleDeviceView({ data, lang }: ExampleDeviceViewProps) {
  const sprites = useSprites();
  const [query, setQuery] = useState('');
  const [tab, setTab] = useState('catalog');

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return data.items;
    return data.items.filter((x) => x.name.toLowerCase().includes(q));
  }, [data.items, query]);

  const containerSpriteVer = sprites.entities['container'];

  const tabs: TabItem[] = [
    {
      id: 'catalog',
      label: tr(lang, 'exampleTabCatalog'),
      icon: 'grid_view',
      badge: filtered.length,
      content: (
        <div className="swk-stack">
          <Search
            value={query}
            placeholder={tr(lang, 'searchPlaceholder')}
            onChange={setQuery}
          />
          {filtered.length === 0 ? (
            <Placeholder icon="search" title={tr(lang, 'empty')} />
          ) : (
            <div className="swk-list">
              {filtered.map((item) => {
                const pVer = sprites.protos[item.protoId];
                return (
                  <div
                    key={item.id}
                    className={`swk-item ${!item.available ? 'swk-item--disabled' : ''}`}
                  >
                    <div className="swk-row swk-grow">
                      {pVer ? (
                        <img
                          className="swk-v-example__sprite"
                          src={protoSpriteUrl(item.protoId, pVer)}
                          alt=""
                        />
                      ) : (
                        <Icon name="layers" size={18} />
                      )}
                      <div className="swk-item__meta">
                        <span className="swk-item__name">{item.name}</span>
                        <span className="swk-item__sub">x{item.count}</span>
                      </div>
                    </div>
                    <Button
                      size="small"
                      variant="primary"
                      icon="play_arrow"
                      disabled={!item.available || !data.powered}
                      onClick={() => sendAction('select_item', { id: item.id, amount: 1 })}
                    >
                      {tr(lang, 'exampleRun')}
                    </Button>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      ),
    },
    {
      id: 'status',
      label: tr(lang, 'exampleTabStatus'),
      icon: 'bolt',
      content: (
        <Card title={tr(lang, 'examplePowerCard')} size="small">
          <div className="swk-stack">
            <Progress
              value={data.charge}
              max={100}
              variant={data.charge < 25 ? 'danger' : 'success'}
              label={tr(lang, 'exampleCharge')}
              showValue
            />
            {data.hasContainer && containerSpriteVer && (
              <img
                className="swk-v-example__preview"
                src={entitySpriteUrl('container', containerSpriteVer)}
                alt=""
              />
            )}
          </div>
        </Card>
      ),
    },
  ];

  return (
    <div className="swk-stack swk-v-example">
      <div className="swk-row swk-row--between">
        <div className="swk-row">
          <Label variant={data.powered ? 'success' : 'danger'} icon="power_settings_new">
            {data.statusText}
          </Label>
          <Badge variant="default" size="small">
            {data.items.length}
          </Badge>
        </div>
        <ButtonGroup>
          <Button
            size="small"
            variant={data.powered ? 'danger' : 'primary'}
            icon="power_settings_new"
            onClick={() => sendAction('toggle_power')}
          >
            {data.powered ? tr(lang, 'statusOff') : tr(lang, 'statusReady')}
          </Button>
        </ButtonGroup>
      </div>

      {!data.powered && (
        <Alert variant="warning" icon="warning">
          {tr(lang, 'exampleNoPowerHint')}
        </Alert>
      )}

      <Tab
        items={tabs}
        activeId={tab}
        variant="underline"
        onChange={setTab}
      />
    </div>
  );
}
```

### 4.2. Зарегистрируй View в `SwkWebUI/src/App.tsx`

1. Импортируй компонент и тип состояния:
   ```tsx
   import { ExampleDeviceView, type ExampleDeviceState } from './views/ExampleDeviceView';
   ```
2. Добавь ветку в `switch (view)` внутри `renderView()`:
   ```tsx
   case 'example_device':
     return <ExampleDeviceView data={stateData as ExampleDeviceState} lang={prefs.lang} />;
   ```

### 4.3. Добавь ключи оболочки в `SwkWebUI/src/i18n.ts`

Добавь одинаковые ключи одновременно в `DICT.ru` и `DICT.en` (тип `I18nKey = keyof typeof DICT.ru`, поэтому TypeScript гарантирует синхронность).
Не дублируй здесь игровые названия сущностей/предметов/реагентов - их нужно передавать локализованными из C# (`Loc.GetString(...)` / `MetaData.EntityName`).

### 4.4. Добавь стили view в `SwkWebUI/src/styles/app.scss`

- Используй только семантические токены (`var(--swk-bg-surface)`, `var(--swk-border-subtle)`, `var(--swk-text-primary)`, `var(--swk-motion-*)`).
- Именуй классы с уникальным префиксом своего view (например `.swk-v-example__*`), чтобы **никогда** не задеть классы компонентов из `packages/components/`.
- Для пиксель-арта SS14 всегда задавай `image-rendering: pixelated; object-fit: contain;`.

---

## Шаг 5. Сборка и проверка

### Команды сборки (Windows PowerShell)

1. Сборка SPA и проверка типов TypeScript (выводит бандл в `Resources/SwkWebUI/`):
   ```powershell
   Set-Location D:\ss\erppomoyka\SwkWebUI
   pnpm build
   ```
   (Скрипт `build` запускает `tsc --noEmit && vite build` и очищает/пересобирает `../Resources/SwkWebUI`.)

2. Сборка клиентского проекта (entry-проект, которым запускается клиент):
   ```powershell
   Set-Location D:\ss\erppomoyka
   dotnet build Content.Trauma.Client/Content.Trauma.Client.csproj
   ```
   Если менялись файлы в `Content.Arcane.Client`, `Content.Trauma.Client` потянет зависимость автоматически (либо собери сначала `Content.Arcane.Client/Content.Arcane.Client.csproj`).

3. Проверка форматирования diff:
   ```powershell
   Set-Location D:\ss\erppomoyka
   git diff --check
   git diff --stat
   ```

### Чеклист приемки мигрированного меню

- [ ] **Песочница:** клиент запускается без ошибок `res.typecheck` (нет запрещенных BCL-типов вроде `System.Text.Json`, `System.Uri`, рефлексии).
- [ ] **Нет артефактов:** при открытии и при перетаскивании границ окна работает `SwkSkeletonOverlay`, контент проявляется плавно без сдвигов строк текстуры CEF.
- [ ] **Функциональный паритет:** все кнопки, поля, фильтры, спрайты, индикаторы и статусы Legacy-окна присутствуют и отправляют корректные сообщения.
- [ ] **Спрайты:** живые сущности и прототипы рендерятся четко (`image-rendering: pixelated`) и обновляются при изменении состояния (например вставка/извлечение емкости).
- [ ] **Темы и режимы:** интерфейс читаем в обеих темах (`dark` и `light`), в обеих палитрах (`nanotrasen` Navy и `ss14-system` Cyan), в обеих геометриях (`nano` Chamfer и `tgui` Sharp) и на длинных русских строках (без переноса букв и обрезания контролов).
- [ ] **Фоллбэк и переключение настроек:** переключение SWK <-> Legacy в настройках срабатывает на новом открытии без перезапуска клиента; программный фоллбэк (таймаут или `__fallback`) открывает Legacy-окно с последним состоянием без краша.
- [ ] **Escape и закрытие:** нажатие `Escape` сначала снимает фокус с активного `INPUT`/`TEXTAREA`/`SELECT`, а повторное `Escape` закрывает окно; закрытие крестиком корректно диспозит `SwkWebViewHost` и отписывает CVar/BUI события.
