# Дизайн-система, CSS-токены, темы, M3E-анимации и антипаттерны верстки

Справочник по стилизации SWK WebUI: какие CSS-переменные и классы использовать, как работают темы и профили движения, и каких ошибок верстки необходимо избегать.

---

## 1. Где лежат токены и стили

| Файл | Назначение |
| --- | --- |
| `SwkWebUI/packages/design-system/scss/_tokens-primitives.scss` | Примитивные цвета, шрифты, размеры текста, отступы, радиусы/фаски, высоты контролов, тени и все M3E-токены движения (`expressive`, `standard`, `reduced`, `off`) |
| `SwkWebUI/packages/design-system/scss/_themes.scss` | Семантические темы (`nanotrasen` Navy и `ss14-system` Cyan), режимы (`dark` / `light`) и геометрия углов (`nano` Chamfer / `tgui` Sharp) |
| `SwkWebUI/packages/design-system/scss/_motion-keyframes.scss` | Базовые `@keyframes` для всех M3E-эффектов |
| `SwkWebUI/packages/design-system/scss/_reset.scss` | Базовый сброс стилей |
| `SwkWebUI/packages/design-system/scss/index.scss` | Точка входа дизайн-системы (подключается в `src/styles/app.scss`) |
| `SwkWebUI/packages/components/styles.scss` | Точка входа стилей всех компонентов `@swk/components` |
| `SwkWebUI/src/styles/app.scss` | Оболочка SPA, скроллбары, общие layout-утилиты и изолированные стили конкретных views |

---

## 2. DOM-атрибуты тем и динамическое масштабирование скорости

`applyPreferencesToDom(prefs)` в `SwkWebUI/src/bridge.ts` выставляет на `<html>`:

- `data-swk-theme`: `'nanotrasen'` (Navy) | `'ss14-system'` (Cyan)
- `data-swk-mode`: `'dark'` | `'light'`
- `data-swk-shape`: `'nano'` (Chamfer - скосы 45deg) | `'tgui'` (Sharp - прямые углы `0px`)
- `data-swk-motion`: `'expressive'` | `'standard'` | `'reduced'` | `'off'`
- `lang`: `'ru'` | `'en'`

Дополнительно `applyPreferencesToDom` пересчитывает inline CSS-переменные длительностей `--swk-motion-*-duration` и `--swk-motion-stagger-step`, деля базовые миллисекунды на `prefs.speed` (`0.5` .. `2.0`, где `2.0` в два раза быстрее, минимум `16ms`; при `motion === 'off'` все длительности принудительно `0ms`).

**Следствие:** если в кастомных стилях твоего view использовать CSS-переменные `--swk-motion-*-duration` и `--swk-motion-*-curve` вместо захардкоженных `200ms ease`, то настройки скорости и профиля анимации игрока будут автоматически работать и на твоем view!

---

## 3. Семантические CSS-переменные (используй вместо хардкода цветов)

Никогда не пиши в стилях view жесткие hex-цвета фонов/текста/рамок вроде `#1a1d27` или `#ffffff` - такой интерфейс сломается в светлой теме (`light`) или палитре `Cyan`. Используй только семантические токены:

### Поверхности и границы

| Переменная | Назначение |
| --- | --- |
| `--swk-bg-canvas` | Основной фон окна SPA |
| `--swk-bg-surface` | Поверхность панели / карточки |
| `--swk-bg-elevated` | Приподнятая строка списка, плитка, активный блок |
| `--swk-bg-inset` | Утопленная область (инпуты, слоты спрайтов, треки, превью) |
| `--swk-bg-subtle` | Легкая подсветка/разделительный фон |
| `--swk-border-subtle` | Тонкая рамка секций и строк |
| `--swk-border-default` | Стандартная рамка контролов и карточек |
| `--swk-border-strong` | Акцентная рамка при hover / активном состоянии |
| `--swk-focus-border`, `--swk-focus-halo` | Тонкий фокус-контур и мягкое свечение |
| `--swk-backdrop` | Полупрозрачное затемнение за модалками |

### Текст

| Переменная | Назначение |
| --- | --- |
| `--swk-text-primary` | Основной текст и заголовки |
| `--swk-text-secondary` | Вторичные подписи, заголовки секций, метаданные |
| `--swk-text-muted` | Приглушенные подсказки, пустые состояния |
| `--swk-text-disabled` | Неактивный текст |
| `--swk-text-on-accent` | Текст поверх акцентных кнопок/плашек |

### Акценты и статусы

| Семейство | Переменные |
| --- | --- |
| Primary (Navy / Cyan) | `--swk-primary`, `--swk-primary-hover`, `--swk-primary-active`, `--swk-primary-border`, `--swk-primary-tint` |
| Secondary | `--swk-secondary`, `--swk-secondary-hover`, `--swk-secondary-active`, `--swk-secondary-border`, `--swk-secondary-tint` |
| Danger (критический) | `--swk-danger`, `--swk-danger-hover`, `--swk-danger-active`, `--swk-danger-border`, `--swk-danger-tint` |
| Positive (норма / включено) | `--swk-positive`, `--swk-positive-hover`, `--swk-positive-active`, `--swk-positive-border`, `--swk-positive-tint` |
| Warning (предупреждение) | `--swk-warning`, `--swk-warning-border`, `--swk-warning-tint` |
| Highlight (особый акцент) | `--swk-highlight`, `--swk-highlight-border`, `--swk-highlight-tint` |
| Ghost / Link / Disabled | `--swk-ghost-hover`, `--swk-ghost-active`, `--swk-link-text`, `--swk-link-hover`, `--swk-disabled-bg`, `--swk-disabled-border` |

### Типографика, отступы, геометрия и движение

| Группа | Переменные |
| --- | --- |
| Шрифты | `--swk-font-sans`, `--swk-font-mono` |
| Размеры шрифта | `--swk-text-xs` (11px), `--swk-text-sm` (12px), `--swk-text-md` (13px), `--swk-text-base` (14px), `--swk-text-lg` (15px), `--swk-text-xl` (18px), `--swk-text-2xl` (22px) |
| Насыщенность | `--swk-weight-regular` (400), `--swk-weight-medium` (500), `--swk-weight-semibold` (600), `--swk-weight-bold` (700) |
| Отступы | `--swk-space-0` .. `--swk-space-20` (шаг 2px/4px) |
| Геометрия | `--swk-surface-cut-sm/md/lg` (`5px/7px/9px` в `nano`, `0px` в `tgui`), `--swk-control-radius` (`2px`), `--swk-control-h-sm/md/lg` (`26px/34px/42px`) |
| Тени (только внешние!) | `--swk-shadow-none`, `--swk-shadow-sm`, `--swk-shadow-md` (НЕ используй `box-shadow: inset` - совместимость дизайн-системы!) |
| M3E Spatial (перемещение, масштаб, поворот - допускают overshoot) | `--swk-motion-spatial-fast/default/slow-curve` и `-duration` |
| M3E Effects (цвет, фон, рамка, opacity - БЕЗ overshoot, `ζ = 1`) | `--swk-motion-effects-fast/default/slow-curve` и `-duration` |
| M3E Exit (быстрое закрытие без отскока) | `--swk-motion-exit-curve`, `--swk-motion-exit-fast/default/slow-duration` |
| Микро-физические параметры | `--swk-motion-hover-lift`, `--swk-motion-card-lift`, `--swk-motion-press-scale`, `--swk-motion-stagger-step` |

---

## 4. Готовые утилиты раскладки из `SwkWebUI/src/styles/app.scss`

Перед написанием новых CSS-правил используй уже готовые общие классы:

- `.swk-stack` - вертикальный flex-стек (`gap: 8px`)
- `.swk-row` - горизонтальный flex-ряд (`align-items: center; gap: 8px`)
- `.swk-row--wrap` - разрешить перенос в `.swk-row`
- `.swk-row--between` - `justify-content: space-between`
- `.swk-grow` - `flex: 1; min-width: 0` (обязательно для сжатия длинного текста внутри flex!)
- `.swk-nowrap` - `white-space: nowrap; flex-shrink: 0` (защита подписей и кнопок от уродливого переноса)
- `.swk-split`, `.swk-split--two` - CSS Grid на две равные колонки (`height: 100%; min-height: 0`)
- `.swk-panel`, `.swk-panel--scroll`, `.swk-panel__title` - базовая панель с тонкой рамкой и скроллом
- `.swk-list`, `.swk-item`, `.swk-item--disabled`, `.swk-item__meta`, `.swk-item__name`, `.swk-item__sub` - стандартные строки списков с hover-реакцией M3E и обрезкой длинного имени (`ellipsis`)
- `.swk-mono` - моноширинный шрифт для чисел, координат, молей, ID
- `.swk-swatch` - квадратный цветовой индикатор `10x10px` (например для реагентов/газов)
- `.swk-empty` - центрированная заглушка пустой области

---

## 5. Строгое правило нейминга и главные антипаттерны

### АНТИПАТТЕРН 1: Переопределение зарезервированных классов `.swk-*`

**КАТЕГОРИЧЕСКИ ЗАПРЕЩЕНО** объявлять в `SwkWebUI/src/styles/app.scss` глобальные правила для имен классов, принадлежащих `packages/components/` (например `.swk-select`, `.swk-btn`, `.swk-input`, `.swk-search`, `.swk-tab`, `.swk-card`, `.swk-table`, `.swk-badge`, `.swk-label`, `.swk-progress`, `.swk-alert`, `.swk-modal`, `.swk-dropdown`, `.swk-checkbox`, `.swk-radio`, `.swk-tooltip`).

- **Почему это опасно:** правило `.swk-select { border: 1px solid ...; padding: ... }` ломает внутренний триггер компонента `<Select />` и создает "двойную рамку/контейнер вокруг кнопки дропдауна". А переопределение `background` / `border-color` напрямую на `.swk-btn` рисует прямоугольный фон позади скошенных полигонов `::before`/`::after`, из-за чего по углам кнопки торчат цветные треугольники (для окраски `.swk-btn` нужно менять только CSS-переменные `--_btn-bg` и `--_btn-border`).
- **Как правильно:** всегда используй уникальный префикс своего view, например `.swk-v-<feature>__*` (или `.myview-*`), а модификации внутри конкретного view жестко ограничивай селектором-оберткой `.swk-v-<feature> ...`.

### АНТИПАТТЕРН 2: Дублирование заголовка `FancyWindow`

Нативное окно `SwkWindow : FancyWindow` уже рисует заголовок `Title` и кнопку закрытия `X`. Не добавляй внутри React вторую шапку с названием окна и лишними кнопками переключения режима.

### АНТИПАТТЕРН 3: Сырой HTML вместо `@swk/components`

- Не пиши `<select>` -> используй `<Select />`.
- Не пиши сырой `<table>` с ручной версткой -> используй `<Table />`.
- Не собирай вкладки из набора обычных кнопок, если это полноценные табы -> используй `<Tab variant="underline" items={...} />`.
- Если вкладок много, делай полосу вкладок однострочной с горизонтальной прокруткой (`flex-wrap: nowrap; overflow-x: auto;`) внутри обертки view, чтобы они не рассыпались в 2-3 рваных ряда.

### АНТИПАТТЕРН 4: Поломка верстки на длинных русских строках и узких окнах

- Не оставляй подписи вроде `"Кол-во"` в узких flex-контейнерах без `.swk-nowrap` (иначе получится перенос `"Кол-\nво"`).
- На контейнерах с длинными именами предметов/игроков всегда ставь `min-width: 0` и `text-overflow: ellipsis; overflow: hidden; white-space: nowrap;`.
- Подбирай `initialSize` и `minSize` в конструкторе `SwkWindow` под реальную плотность контента: без огромного пустого черного поля снизу и без горизонтального переполнения на `minSize`.

### АНТИПАТТЕРН 5: Размытые спрайты и потеря визуального фидбека

- Всегда задавай для игровых спрайтов SS14:
  ```scss
  image-rendering: pixelated;
  object-fit: contain;
  ```
- Не убирай визуальные превью из Legacy-окна (емкости, предметы внутри камеры, иконки товаров, цветовые индикаторы) - переноси их через `SwkSpriteCaptureControl` (`Host.RequestEntitySprite` / `Host.RequestPrototypeSprite`).
- Для числовой телеметрии (газы, проценты, загрузка, состав) дополняй таблицы наглядными визуализациями (SVG-диаграммы, `Progress`, цветовые `swk-swatch`, тактические `Label`), сохраняя 100% исходных цифр.

### АНТИПАТТЕРН 6: Разделение пространственной и цветовой анимации (M3E)

- **Spatial (`transform`, `width`, `height`, `clip-path`)** -> `--swk-motion-spatial-*-curve` + `-duration`.
- **Effects (`color`, `background-color`, `border-color`, `opacity`)** -> `--swk-motion-effects-*-curve` + `-duration` (никогда не вешай overshoot-кривую `spatial` на `opacity` или цвет - цвет не должен "перелетать").
- **Не используй `transition: all ...`** - перечисляй конкретные свойства, чтобы пространственные и цветовые переходы работали на своих кривых и не тормозили CEF.
