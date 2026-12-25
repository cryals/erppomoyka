# Каталог компонентов `@swk/components`, иконок и хуков M3E

Полный справочник для поиска, выбора и корректного использования всех компонентов SPACE-WEB-KIT внутри `SwkWebUI`.

---

## 1. Где искать исходники компонентов и как их импортировать

Все компоненты, типы пропов, иконки и хуки анимаций экспортируются из единой точки входа `@swk/components` (настроена в `SwkWebUI/tsconfig.json` и `SwkWebUI/vite.config.ts`). Токены и математика пружин экспортируются из `@swk/design-system`.

```tsx
import {
  Alert,
  Badge,
  Button,
  ButtonGroup,
  Card,
  Icon,
  Input,
  Label,
  Modal,
  Progress,
  Search,
  Select,
  Tab,
  Table,
  Tooltip,
  usePresence,
  getStaggerStyle,
} from '@swk/components';
```

### Карта файлов исходного кода компонентов

Если нужно проверить точную верстку, поведение или CSS-классы конкретного компонента, открывай соответствующий файл в `SwkWebUI/packages/components/`:

| Категория | Исходный TSX / TS | Стили SCSS | Экспортируемые символы |
| --- | --- | --- | --- |
| Главный barrel | `packages/components/index.ts` | `packages/components/styles.scss` | Реэкспорт всех модулей ниже |
| Кнопки | `packages/components/button/Button.tsx`, `ButtonGroup.tsx`, `Button.types.ts` | `packages/components/button/styles/index.scss` | `Button`, `ButtonGroup` |
| Действия | `packages/components/actions/index.tsx` | `packages/components/actions/actions.scss` | `Close`, `Link`, `Toggle`, `Totop` |
| Формы и ввод | `packages/components/forms/index.tsx` | `packages/components/forms/forms.scss` | `FormField`, `Input`, `Textarea`, `Select`, `Checkbox`, `Radio`, `Range`, `Search`, `Upload` |
| Навигация | `packages/components/navigation/index.tsx` | `packages/components/navigation/navigation.scss` | `Breadcrumb`, `Nav`, `Navbar`, `Subnav`, `Tab`, `Switcher`, `Pagination`, `Dotnav`, `Iconnav`, `Thumbnav`, `Slidenav`, `SlidenavContainer`, `Dropnav` |
| Данные и фидбек | `packages/components/data-feedback/index.tsx` | `packages/components/data-feedback/data-feedback.scss` | `Alert`, `Badge`, `Label`, `NotificationStack`, `Placeholder`, `Progress`, `Spinner`, `Countdown`, `Table`, `Accordion`, `Filter`, `Sortable` |
| Лэйаут и контейнеры | `packages/components/layout/index.tsx` | `packages/components/layout/layout.scss` | `Container`, `Section`, `Grid`, `Flex`, `Column`, `Card`, `Tile`, `Align`, `Margin`, `Padding`, `Width`, `Height`, `Position`, `Sticky`, `Visibility`, `UtilityPanel`, `Inverse`, `Print` |
| Контент и типографика | `packages/components/content/index.tsx` | `packages/components/content/content.scss` | `Base`, `Heading`, `Text`, `Article`, `Comment`, `DescriptionList`, `List`, `Leader`, `Divider` |
| Оверлеи и попапы | `packages/components/overlays/index.tsx` | `packages/components/overlays/overlays.scss` | `Modal`, `Offcanvas`, `Dropdown`, `Drop`, `Dropbar`, `Tooltip`, `Overlay`, `Lightbox` |
| Медиа и обертки движения | `packages/components/media/index.tsx` | `packages/components/media/media.scss` | `Svg`, `Image`, `Background`, `Cover`, `Marker`, `Video`, `Slider`, `Slideshow`, `Animation`, `Transition`, `ScrollTrigger`, `Scrollspy`, `Parallax` |
| Иконки | `packages/components/icons/Icon.tsx`, `iconRegistry.ts` | (через `material-symbols/sharp.css` в `src/main.tsx`) | `Icon`, `resolveMaterialSymbol`, `FEATURED_MATERIAL_ICONS`, `SwkIconName` |
| Хуки M3E | `packages/components/motion/index.ts` | `packages/design-system/scss/_motion-keyframes.scss` | `getActiveMotionScheme`, `usePresence`, `useCollapsible`, `useSlidingIndicator`, `useNavigationDirection`, `getStaggerStyle` |
| Спецификации и токены | `packages/design-system/index.ts`, `specs/catalog.ts`, `tokens/motion.ts`, `tokens/themes.ts` | `packages/design-system/scss/_tokens-primitives.scss`, `_themes.scss` | `SWK_MOTION_*`, `getMotionExitMs`, `evaluateM3Spring`, `advanceM3Spring` |

---

## 2. Таблица соответствия: Legacy SS14 XAML -> `@swk/components`

При переводе XAML-файла всегда сначала подбирай готовый компонент SWK вместо ручных `<div>` / `<button>` / `<select>` / `<table>`:

| Legacy SS14 XAML контрол / паттерн | Компонент `@swk/components` |
| --- | --- |
| `Button`, `TextureButton`, `ConfirmButton` | `Button` (`variant`, `size`, `icon`, `selected`, `loading`, `square`, `fullWidth`) |
| Связанные кнопки-переключатели (`ButtonGroup`, `OpenRight`/`OpenBoth`/`OpenLeft`) | `ButtonGroup` (`orientation`, `fullWidth`) + `Button selected={...}` |
| `TabContainer` | `Tab` (`variant="underline"` или `"chamfer"`, с `items[].content`) или `Switcher` |
| `OptionButton` (выпадающий список выбора) | `Select` (`options`, `value`, `onChange`, `size`) |
| `LineEdit` (обычный ввод) | `Input` (`value`, `onChange`, `type`, `icon`, `state`, `size`) |
| `LineEdit` (поиск / фильтр) | `Search` (`value`, `placeholder`, `onChange`, `onSubmit`) |
| `TextEdit` (многострочный ввод) | `Textarea` (`value`, `rows`, `state`, `onChange`) |
| `CheckBox` | `Checkbox` (`label`, `checked`, `onChange`) |
| Радио-кнопки выбора режима | `Radio` (`name`, `value`, `label`, `checked`, `onChange`) |
| `Slider` / `FloatSpinBox` (ползунок) | `Range` (`value`, `min`, `max`, `step`, `unit`, `variant`, `formatValue`, `onChange`) |
| `ProgressBar` | `Progress` (`value`, `max`, `variant`, `size`, `label`, `showValue`) |
| `PanelContainer` / `StripeBack` / карточка секции | `Card` (`variant`, `size`, `title`, `badge`, `headerActions`, `footer`) или `Tile` |
| Таблица / список с колонками и сортировкой | `Table` (`columns`, `rows`, `sortable`, `compact`, `selectable`, `selectedId`, `onSelectRow`) |
| Предупреждение / статус-баннер / ошибка доступа | `Alert` (`variant`, `title`, `icon`, `closable`) |
| Короткий статус (`ВКЛ`, `ПЕРЕГРУЗКА`, `НЕТ ДОСТУПА`) | `Label` (`variant`, `icon`, `size`) или `Badge` (`variant`, `shape`, `outline`) |
| Пустое состояние (`Очередь пуста`, `Нет емкости`) | `Placeholder` (`icon`, `title`, `description`, `action`) |
| Сворачиваемая секция (`Collapsible`) | `Accordion` (`items`, `multiple`, `collapsible`, `variant`) или `Toggle` |
| Диалог подтверждения / всплывающая форма | `Modal` (`open`, `title`, `size`, `footer`, `onClose`) |
| Боковая панель / выдвижной инспектор | `Offcanvas` (`open`, `side`, `title`, `onClose`) |
| Контекстное или выпадающее меню действий | `Dropdown` (`trigger`, `items` / `columns`, `position`, `onSelect`) |
| Всплывающая подсказка (`ToolTip`) | `Tooltip` (`content`, `position`, `variant`) |
| Пары "Ключ - Значение" (характеристики) | `DescriptionList` (`items`, `divider`, `horizontal`) или `Leader` (`label`, `value`) |
| Заголовок / разделитель / текст | `Heading`, `Text`, `Divider` |
| `SpriteView` (живая сущность) | `<img src={entitySpriteUrl(key, ver)} />` + `Host.RequestEntitySprite(...)` |
| `EntityPrototypeView` (иконка прототипа) | `<img src={protoSpriteUrl(id, ver)} />` + `Host.RequestPrototypeSprite(...)` |

---

## 3. Полный каталог всех компонентов `@swk/components`

### 3.1. Actions (6 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Button` | `variant?: 'primary' \| 'secondary' \| 'default' \| 'danger' \| 'ghost' \| 'link'` (def `'default'`), `size?: 'small' \| 'medium' \| 'large'`, `icon?: SwkIconName`, `iconPosition?: 'left' \| 'right'`, `disabled?`, `loading?`, `fullWidth?`, `selected?`, `square?`, `title?`, `ariaLabel?`, `type?`, `onClick?` | Основная кнопка. Встроена M3E-пружина нажатия, морфинг фаски/скругления, спиннер при `loading`. Для активных переключателей используй `selected`. Для компактной квадратной иконки - `square`. |
| `ButtonGroup` | `orientation?: 'horizontal' \| 'vertical'`, `fullWidth?`, `children` | Связанная группа кнопок с физикой отклика соседей (M3E connected group). Идеально для сегментированных переключателей режимов, дозировок, степперов `- / +`. |
| `Close` | `size?: 'small' \| 'medium' \| 'large'`, `disabled?`, `ariaLabel?`, `onClick?` | Компактная кнопка закрытия/удаления (крестик) внутри карточек, баннеров, чипов. |
| `Link` | `href?`, `variant?: 'default' \| 'muted' \| 'heading' \| 'text' \| 'reset'`, `external?`, `onClick?`, `children` | Текстовая кликабельная ссылка/действие (в WebUI передавай `onClick` + `preventDefault`, не веди на внешние URL - CEF их блокирует). |
| `Toggle` | `defaultOpen?`, `open?`, `mode?: 'click' \| 'hover'`, `onOpenChange?`, `trigger: ({ open, toggle }) => ReactNode`, `children` | Плавное раскрытие/скрытие блока с `useCollapsible` и кастомным триггером. |
| `Totop` | `label?`, `targetSelector?`, `onClick?` | Кнопка быстрого возврата к началу прокручиваемого списка. |

### 3.2. Forms & Input (9 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `FormField` | `label?`, `hint?`, `error?`, `layout?: 'stacked' \| 'horizontal'`, `children` | Обертка поля формы с единым стилем подписи, подсказки и текста ошибки. |
| `Input` | `value?`, `defaultValue?`, `placeholder?`, `type?: 'text' \| 'password' \| 'email' \| 'number'`, `size?: 'small' \| 'medium' \| 'large'`, `state?: 'default' \| 'success' \| 'danger'`, `icon?: SwkIconName`, `disabled?`, `onChange?: (value: string) => void` | Однострочный текстовый/числовой ввод. Обрати внимание: `onChange` сразу передает `string`, а не `ChangeEvent`! |
| `Textarea` | `value?`, `defaultValue?`, `placeholder?`, `rows?`, `state?: 'default' \| 'success' \| 'danger'`, `disabled?`, `onChange?: (value: string) => void` | Многострочный ввод (причины, заметки, описания). `onChange` передает `string`. |
| `Select` | `options: { value: string; label: string }[]`, `value?`, `defaultValue?`, `size?: 'small' \| 'medium' \| 'large'`, `disabled?`, `onChange?: (value: string) => void` | Кастомный стилизованный выпадающий список с M3E-анимацией меню и галочкой выбранного пункта. **Никогда не переопределяй `.swk-select` в `app.scss`!** |
| `Checkbox` | `label: string`, `checked?`, `defaultChecked?`, `disabled?`, `onChange?: (checked: boolean) => void` | Флажок с анимированной галочкой. `onChange` передает `boolean`. |
| `Radio` | `name: string`, `value: string`, `label: string`, `checked?`, `disabled?`, `onChange?: (value: string) => void` | Радиокнопка для взаимоисключающего выбора. `onChange` передает `value`. |
| `Range` | `value: number`, `min?`, `max?`, `step?`, `unit?`, `variant?: 'positive' \| 'primary' \| 'warning' \| 'danger'`, `disabled?`, `formatValue?: (v: number) => string`, `onChange: (value: number) => void` | Ползунок с цветным заполнением трека и форматированным выводом значения. |
| `Search` | `value?`, `placeholder?`, `variant?: 'default' \| 'large' \| 'navbar'`, `onChange?: (value: string) => void`, `onSubmit?: (value: string) => void` | Поле поиска с иконкой лупы и встроенной кнопкой очистки. |
| `Upload` | `accept?`, `multiple?`, `label?`, `hint?`, `onFilesSelected?: (files: File[]) => void` | Зона выбора/загрузки файлов (в основном для инструментов вне ограниченного CEF). |

### 3.3. Navigation (13 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Tab` | `items: { id, label, icon?, badge?, disabled?, content? }[]`, `activeId?`, `defaultActiveId?`, `position?: 'top' \| 'bottom' \| 'left' \| 'right'`, `align?: 'left' \| 'center' \| 'right' \| 'justify'`, `variant?: 'underline' \| 'chamfer'`, `onChange?: (id: string) => void` | **Главный компонент вкладок.** Имеет M3E скользящий индикатор (`useSlidingIndicator`) и направленную анимацию смены панелей (`useNavigationDirection`). Для вкладок в консолях и меню предпочитай `variant="underline"` и передавай содержимое в `items[].content`. |
| `Switcher` | `panels: { id, label, icon?, content }[]`, `activeId?`, `triggerStyle?: 'pill' \| 'subnav' \| 'tab'`, `onChange?` | Переключатель сцен/панелей с выбором стиля триггеров (`pill` / `subnav` / `tab`). |
| `Subnav` | `items: { id, label, icon?, disabled? }[]`, `activeId`, `variant?: 'default' \| 'divider' \| 'pill'`, `shape?: 'chamfer' \| 'square'`, `align?`, `onSelect` | Вторичная полоса фильтров/категорий (например категории каталога или режимы просмотра). |
| `Breadcrumb` | `items: { id, label, icon?, disabled? }[]`, `separator?: 'chevron' \| 'slash'`, `onSelect?` | Навигационная цепочка пути (директории, уровни иерархии). |
| `Nav` | `items: NavItem[]` (`item` / `header` / `divider`, поддержка вложенных `children`), `activeId?`, `variant?: 'default' \| 'primary' \| 'secondary'`, `size?`, `divider?`, `multiple?`, `parentIcon?`, `onSelect?` | Вертикальное меню навигации с раскрывающимися подпунктами и бейджами. |
| `Navbar` | `brand?`, `items: NavbarItem[]`, `activeId?`, `variant?: 'default' \| 'transparent' \| 'primary'`, `centeredBrand?`, `rightSlot?`, `onSelect?` | Горизонтальная верхняя панель навигации с дропдаунами и правым слотом. |
| `Dropnav` | `menus: DropnavMenu[]` (одно- и многоколоночные), `mode?: 'click, hover' \| 'click' \| 'hover'`, `variant?: 'bar' \| 'subnav' \| 'subnav-pill' \| 'tab'`, `align?`, `dropbar?`, `stretch?`, `parentIcon?`, `activeItemId?`, `onSelect?` | Панель меню с выпадающими многоколоночными панелями. |
| `Pagination` | `current: number`, `total: number`, `variant?: 'default' \| 'attached' \| 'prev-next'`, `shape?`, `align?`, `onChange: (page: number) => void` | Постраничная навигация для больших таблиц и журналов. |
| `Dotnav` | `count`, `activeIndex`, `orientation?`, `variant?: 'circle' \| 'diamond' \| 'bar'`, `onChange` | Компактные индикаторы шагов/слайдов. |
| `Iconnav` | `items: { id, icon, label, badge?, disabled? }[]`, `activeId?`, `orientation?`, `variant?: 'attached' \| 'spaced'`, `shape?`, `size?`, `onSelect` | Панель компактных иконочных кнопок (тулбары, переключение вида Сетка/Список). |
| `Thumbnav` | `items: { id, label, color, icon? }[]`, `activeId`, `orientation?`, `shape?`, `onSelect` | Превью-плитки переключения (цвета, пресеты, каналы). |
| `Slidenav` / `SlidenavContainer` | `direction: 'prev' \| 'next'`, `size?`, `variant?: 'default' \| 'primary' \| 'ghost'`, `shape?`, `disabled?`, `onClick?` (`SlidenavContainer`: `joined?`) | Кнопки перелистывания назад/вперед (шаги, камеры, каналы). |

### 3.4. Data & Feedback (12 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Table<T>` | `columns: TableColumn<T>[]` (`key`, `header`, `align?`, `sortable?`, `render?: (val, row) => ReactNode`), `rows: T[]` (каждая строка обязана иметь `id: string`), `striped?` (def `true`), `hover?` (def `true`), `compact?`, `divider?`, `selectable?`, `selectedId?`, `onSelectRow?` | **Основной табличный компонент.** Встроенная числовая/текстовая сортировка по клику на заголовок с анимированной стрелкой, выделение строк и кастомный `render` ячеек. |
| `Alert` | `variant?: 'default' \| 'primary' \| 'success' \| 'warning' \| 'danger'`, `title?`, `icon?`, `closable?`, `onClose?`, `children` | Важные системные уведомления, предупреждения о перегрузке, отсутствии прав, ошибках. |
| `Badge` | `variant?: 'default' \| 'primary' \| 'secondary' \| 'success' \| 'warning' \| 'danger' \| 'highlight'`, `shape?: 'chamfer' \| 'square' \| 'pill'`, `size?: 'small' \| 'medium' \| 'large'`, `outline?`, `icon?`, `children` | Счетчики (количество элементов, остаток, емкость) и компактные метки. |
| `Label` | `variant?: 'default' \| 'primary' \| 'success' \| 'warning' \| 'danger' \| 'highlight'`, `shape?: 'square' \| 'chamfer'`, `size?: 'small' \| 'medium'`, `icon?`, `children` | Тактические плашки статуса (питание, безопасность атмосферы, режим работы). |
| `Progress` | `value: number`, `max?: number` (def `100`), `variant?: 'default' \| 'primary' \| 'success' \| 'warning' \| 'danger'`, `size?: 'small' \| 'medium' \| 'large'`, `shape?: 'chamfer' \| 'square'`, `label?`, `showValue?` | Прогресс-бар заряда батареи, заполненности емкости, времени процесса. |
| `Spinner` | `size?: 'small' \| 'medium' \| 'large'`, `label?` | Индикатор активного процесса или ожидания ответа. |
| `Countdown` | `initialSeconds?`, `running?`, `showDays?`, `separator?`, `shape?: 'chamfer' \| 'square'` | Тикающий цифровой таймер обратного отсчета с M3E-обновлением цифр. |
| `Placeholder` | `icon?`, `title?`, `description?`, `action?`, `children?` | Аккуратное пустое состояние (нет предметов, нет контейнера, пустой поиск) с опциональной кнопкой действия. |
| `NotificationStack` | `items: { id, title?, message, variant? }[]`, `position?: 'top-right' \| 'top-left' \| 'bottom-right' \| 'bottom-center' \| 'inline'`, `onDismiss: (id) => void` | Всплывающие уведомления (рендерятся через portal при не-`inline` позиции). |
| `Accordion` | `items: { id, title, meta?, icon?, content }[]`, `multiple?`, `collapsible?`, `variant?: 'default' \| 'separated'`, `defaultOpenIds?` | Раскрывающиеся секции с плавной высотой (`useCollapsible`). |
| `Filter` | `items: { id, title, category, meta?, priority? }[]`, `categories: string[]` | Готовая фильтруемая/сортируемая карточная сетка по категориям. |
| `Sortable` | `items: { id, label, meta? }[]`, `onChange?: (next) => void` | Список с изменением порядка элементов (очереди, приоритеты). |

### 3.5. Layout & Containers (18 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Card` | `variant?: 'default' \| 'primary' \| 'secondary' \| 'elevated'`, `size?: 'small' \| 'medium' \| 'large'`, `shape?: 'square' \| 'chamfer'`, `hover?`, `title?`, `badge?`, `headerActions?`, `mediaTop?`, `mediaBottom?`, `footer?`, `children` | **Основной контейнер-секция.** Используй `size="small"` в плотных игровых консолях. `headerActions` и `badge` автоматически выравниваются в шапке карточки. |
| `Tile` | `variant?: 'default' \| 'muted' \| 'primary' \| 'secondary'`, `size?: 'small' \| 'medium' \| 'large'`, `shape?: 'chamfer' \| 'square'`, `children` | Плитка-блок без отдельной шапки (метрики, KPI, плитки каталога). |
| `Grid` | `cols?: 1 \| 2 \| 3 \| 4`, `gap?: 'collapse' \| 'small' \| 'medium' \| 'large'`, `divider?`, `match?`, `shape?`, `children` | Равномерная сетка на 1-4 колонки. |
| `Flex` | `direction?: 'row' \| 'column' \| 'row-reverse' \| 'column-reverse'`, `align?`, `justify?`, `wrap?`, `gap?: '0' \| 'xs' \| 'sm' \| 'md' \| 'lg'`, `style?`, `children` | Flex-раскладка без ручного CSS. |
| `Section` | `variant?: 'default' \| 'muted' \| 'primary' \| 'secondary'`, `size?: 'xsmall' \| 'small' \| 'medium' \| 'large'`, `children` | Крупная секция с фоновым тоном и вертикальными отступами. |
| `Container` | `size?: 'xsmall' \| 'small' \| 'medium' \| 'large' \| 'expand'`, `children` | Центрирующий контейнер с ограниченной шириной. |
| `Column` | `count?: 2 \| 3 \| 4`, `divider?`, `children` | Многоколоночный поток текста/списков. |
| `UtilityPanel` | `scrollable?`, `elevated?`, `bordered?`, `children` | Прокручиваемая служебная панель. |
| `Align` / `Margin` / `Padding` / `Width` / `Height` | `Align(side)`, `Margin(size, side)`, `Padding(size)`, `Width(fraction: '1-1'..'3-4'\|'auto'\|'expand')`, `Height(size, scrollable)` | Утилитарные обертки размеров и отступов. |
| `Position` / `Sticky` / `Visibility` | `Position(anchor, inset)`, `Sticky(offset)`, `Visibility(mode: 'visible'\|'hidden'\|'hover-reveal')` | Позиционирование внутри родителя, липкие шапки, показ при наведении. |
| `Inverse` / `Print` | `Inverse(mode: 'light'\|'dark')`, `Print(mode, simulatePrint)` | Инвертированная полярность подблока и режимы печати. |

### 3.6. Content & Typography (9 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Heading` | `as?: 'h1'..'h6'`, `size?: 'small' \| 'medium' \| 'large' \| 'xlarge'`, `modifier?: 'none' \| 'divider' \| 'bullet' \| 'line'`, `align?`, `children` | Заголовки разделов внутри окна. |
| `Text` | `as?: 'p' \| 'span' \| 'div'`, `variant?: 'default' \| 'lead' \| 'meta' \| 'muted' \| 'emphasis' \| 'primary' \| 'secondary' \| 'success' \| 'warning' \| 'danger'`, `size?: 'small' \| 'default' \| 'large'`, `weight?`, `align?`, `mono?`, `uppercase?`, `truncate?`, `children` | Типографика, числовые показатели (`mono`), вторичные подписи (`muted`/`meta`), обрезка длинных имен (`truncate`). |
| `DescriptionList` | `items: { term: string; description: ReactNode }[]`, `divider?`, `horizontal?` | Список пар "параметр -> значение" (характеристики устройства, метаданные объекта). |
| `Leader` | `label: ReactNode`, `value: ReactNode`, `fill?` | Строка с отточием между названием и значением (как в чеке/спецификации). |
| `Divider` | `variant?: 'default' \| 'small' \| 'icon' \| 'vertical'`, `icon?`, `label?` | Разделительная линия (горизонтальная, вертикальная, с иконкой или подписью). |
| `List` | `items: ReactNode[]`, `marker?: 'none' \| 'disc' \| 'square' \| 'decimal' \| 'hyphen'`, `divider?`, `striped?`, `size?`, `tone?` | Стилизованный список строк. |
| `Article` / `Comment` / `Base` | `Article(title, meta, lead, footer)`, `Comment(author, meta, avatarIcon, primary, actions, replies)`, `Base(children)` | Документы, логи сообщений, комментарии и базовые типографские блоки. |

### 3.7. Overlays & Popups (8 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Modal` | `open: boolean`, `title?`, `size?: 'default' \| 'large' \| 'full'`, `centered?`, `onClose: () => void`, `footer?: ReactNode`, `children` | Модальное окно с M3E enter/exit (`usePresence`), затемнением backdrop и слотом футера. |
| `Offcanvas` | `open: boolean`, `side?: 'left' \| 'right'`, `mode?: 'slide' \| 'overlay'`, `title?`, `onClose: () => void`, `children` | Выдвижная боковая панель (инспектор деталей, настройки). |
| `Dropdown` | `trigger: ReactNode`, `items?: DropdownItem[]` (`id`, `label`, `description`, `shortcut`, `icon`, `active`, `danger`, `disabled`, `type`: `'item'\|'header'\|'divider'`), `columns?`, `align?`, `position?: SwkDropPosition`, `mode?: 'click'\|'hover'\|'click, hover'`, `size?`, `animation?`, `onSelect?` | Выпадающее меню действий (12 позиций, поддержка иконок, описаний, хоткеев, danger-пунктов и колонок). |
| `Drop` | `trigger`, `mode?`, `position?`, `width?: 'default' \| 'medium' \| 'large'`, `offset?`, `animation?`, `children` | Произвольный всплывающий контейнер привязанный к триггеру (например мини-форма или фильтры). |
| `Dropbar` | `open`, `direction?: 'top' \| 'bottom' \| 'left' \| 'right'`, `size?`, `title?`, `onClose?`, `children` | Полноширинная выпадающая панель от края контейнера. |
| `Tooltip` | `content: string`, `position?: 'top' \| 'top-left' \| 'top-right' \| 'bottom' \| 'bottom-left' \| 'bottom-right' \| 'left' \| 'right'`, `delay?`, `variant?: 'default' \| 'primary' \| 'danger'`, `children` | Всплывающая подсказка для кнопок с иконками и сокращенных значений. |
| `Overlay` / `Lightbox` | `Overlay(variant, position, children)`, `Lightbox(slides, openIndex, onChangeIndex)` | Поверхностные оверлеи поверх медиа и полноэкранный просмотр слайдов. |

### 3.8. Media & Motion Wrappers (13 компонентов)

| Компонент | Ключевые пропы и значения | Когда использовать |
| --- | --- | --- |
| `Svg` | `viewBox?`, `width?`, `height?`, `color?`, `children` | Обертка для кастомной векторной графики (диаграммы, схемы, мнемосхемы). |
| `Image` | `src?`, `alt`, `aspect?: '16-9' \| '4-3' \| '1-1'`, `fit?: 'cover' \| 'contain'`, `caption?`, `fallbackIcon?` | Карточка изображения с соотношением сторон и иконкой-заглушкой при отсутствии `src`. |
| `Background` / `Cover` / `Marker` | `Background(variant: 'default'\|'muted'\|'primary'\|'secondary'\|'grid')`, `Cover(height, overlay)`, `Marker(xPercent, yPercent, label, active, onClick)` | Фоновые сетки, обложки и интерактивные маркеры на схемах/картах (в процентах X/Y). |
| `Animation` | `type: 'spring-pop' \| 'fade' \| 'scale-up' \| 'scale-down' \| 'slide-top' \| 'slide-bottom' \| 'slide-left' \| 'slide-right' \| 'shake'`, `speed?: 'fast' \| 'default' \| 'slow'`, `playKey?: number`, `children` | Одноразовая или перезапускаемая по `playKey` M3E-анимация (например `shake` при ошибке, `spring-pop` при новом элементе). |
| `Transition` | `effect?: 'fade' \| 'scale-up' \| 'slide-bottom' \| 'slide-top'`, `overlay: ReactNode`, `children` | Показ оверлея поверх карточки при наведении. |
| `Slider` / `Slideshow` / `Video` / `ScrollTrigger` / `Scrollspy` / `Parallax` | См. `packages/components/media/index.tsx` | Карусели карточек, слайдшоу, имитация видеофида, якорный скролл и трекинг секций. |

---

## 4. Иконки (`Icon`)

`Icon` рендерит шрифтовые иконки **Google Material Symbols Sharp** (подключены локально через `material-symbols/sharp.css` в `SwkWebUI/src/main.tsx` - без внешних запросов в интернет!).

```tsx
<Icon name="bolt" size={16} />
<Icon name="warning" size={18} filled color="var(--swk-warning)" />
```

Пропы `Icon`: `name: SwkIconName`, `size?: number`, `filled?: boolean`, `weight?: 300 | 400 | 500 | 600`, `color?: string`, `className?`, `style?`, `ariaLabel?`.

Можно передавать **любое** валидное имя лигатуры Material Symbols Sharp (`science`, `thermostat`, `local_fire_department`, `inventory_2`, `memory`, `radar`, `hub`, `print`, `security`, `bolt`, `tune`, `grid_view`, `view_list` и т. д.), а также короткие алиасы из `iconRegistry.ts`:

| Алиас | Лигатура Material Symbols Sharp |
| --- | --- |
| `power` | `power_settings_new` |
| `alert` | `warning` |
| `x` | `close` |
| `plus` / `minus` | `add` / `remove` |
| `unlock` | `lock_open` |
| `arrow-right` / `arrow-left` | `arrow_forward` / `arrow_back` |
| `chevron-right` | `chevron_right` |
| `trash` | `delete` |
| `copy` | `content_copy` |
| `play` | `play_arrow` |
| `radio` | `sensors` |
| `wrench` | `build` |
| `sun` / `moon` | `light_mode` / `dark_mode` |
| `monitor` | `desktop_windows` |
| `eye` | `visibility` |
| `external-link` | `open_in_new` |

---

## 5. Хуки M3E-анимаций (`packages/components/motion/index.ts`)

Все хуки автоматически уважают текущий профиль `data-swk-motion` (`expressive` / `standard` / `reduced` / `off`):

| Хук / функция | Сигнатура | Назначение |
| --- | --- | --- |
| `usePresence` | `usePresence(open: boolean, speed?: 'fast' \| 'default' \| 'slow') => { mounted, state, isExiting }` | Прерываемый цикл входа/выхода (для кастомных попапов и баннеров). На выходе добавляет состояние `exiting` ровно на время `getMotionExitMs`, а в профиле `off` размонтирует за `0ms`. |
| `useCollapsible` | `useCollapsible(open: boolean) => { mounted, isOpen, isExiting, containerRef, style }` | Плавное сворачивание/разворачивание высоты (`0px <-> scrollHeight <-> auto`) на flexbox без `grid-template-rows`. |
| `useSlidingIndicator` | `useSlidingIndicator(containerRef, activeKey, activeSelector?, deps?) => { style, ready, animated }` | Измеряет активный элемент и вычисляет `translate3d`/`width`/`height` для единого скользящего индикатора. |
| `useNavigationDirection` | `useNavigationDirection(index: number) => { direction: 'forward' \| 'backward' \| 'none', stepKey }` | Определяет направление переключения между индексированными панелями, чтобы анимация ехала в сторону выбора пользователя. |
| `getStaggerStyle` | `getStaggerStyle(index: number, maxIndex = 8) => CSSProperties` | Выставляет CSS-переменную `--swk-stagger-i` (ограничена `maxIndex`, чтобы длинные списки не запаздывали) для каскадного появления элементов. |
| `getActiveMotionScheme` | `getActiveMotionScheme() => SwkMotionScheme` | Возвращает текущий активный профиль движения из `document.documentElement`. |

---

## 6. Типовые рабочие паттерны JSX

### Вкладки с таблицей и сортировкой

```tsx
interface RowItem {
  id: string;
  name: string;
  value: number;
  status: 'ok' | 'warn' | 'crit';
}

const columns: TableColumn<RowItem>[] = [
  { key: 'name', header: 'Параметр', sortable: true },
  {
    key: 'value',
    header: 'Значение',
    align: 'right',
    sortable: true,
    render: (v) => <Text as="span" mono>{Number(v).toFixed(2)}</Text>,
  },
  {
    key: 'status',
    header: 'Статус',
    align: 'center',
    render: (v) => (
      <Label size="small" variant={v === 'crit' ? 'danger' : v === 'warn' ? 'warning' : 'success'}>
        {String(v).toUpperCase()}
      </Label>
    ),
  },
];

<Table<RowItem>
  columns={columns}
  rows={rows}
  compact
  selectable
  selectedId={selectedId}
  onSelectRow={(row) => setSelectedId(row.id)}
/>
```

### Компактный степпер количества без переноса подписи

```tsx
<div className="swk-row swk-nowrap">
  <span className="swk-nowrap">{tr(lang, 'amountLabel')}</span>
  <ButtonGroup>
    <Button size="small" square icon="remove" onClick={() => setQty((q) => Math.max(1, q - 1))} />
    <Input
      size="small"
      type="number"
      value={String(qty)}
      onChange={(v) => setQty(Math.max(1, Math.min(99, parseInt(v, 10) || 1)))}
      className="swk-v-myview__qty-input"
    />
    <Button size="small" square icon="add" onClick={() => setQty((q) => Math.min(99, q + 1))} />
  </ButtonGroup>
</div>
```

### Двойное подтверждение опасного действия

```tsx
const [confirmId, setConfirmId] = useState<string | null>(null);

<Button
  size="small"
  variant="danger"
  icon={confirmId === actionId ? 'warning' : 'delete'}
  onClick={() => {
    if (confirmId !== actionId) {
      setConfirmId(actionId);
      return;
    }
    setConfirmId(null);
    sendAction('dangerous_action', { id: actionId });
  }}
>
  {confirmId === actionId ? tr(lang, 'confirmAction') : tr(lang, 'runAction')}
</Button>
```
