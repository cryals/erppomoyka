import { pickLocaleText, type SwkLocale, type SwkLocalizedText } from '../tokens/locale';
import { getButtonSpec } from './button.spec';
import { COMPONENT_CATALOG, getCatalogSummary } from './catalog';
import type {
  ComponentSpec,
  EventSpec,
  PropSpec,
  StateSpec,
  TokenUsageSpec,
  VariantSpec,
} from './types';

function toPascal(id: string): string {
  return id
    .split('-')
    .map((part) => part.charAt(0).toUpperCase() + part.slice(1))
    .join('');
}

interface LocalizedPropSpec extends Omit<PropSpec, 'type' | 'description'> {
  type: string | SwkLocalizedText;
  description: SwkLocalizedText;
}

interface LocalizedEventSpec extends Omit<EventSpec, 'description'> {
  description: SwkLocalizedText;
}

interface LocalizedStateSpec extends Omit<StateSpec, 'trigger' | 'description'> {
  trigger: SwkLocalizedText;
  description: SwkLocalizedText;
}

interface LocalizedVariantSpec extends Omit<VariantSpec, 'intent' | 'description'> {
  intent: SwkLocalizedText;
  description: SwkLocalizedText;
}

interface LocalizedTokenUsageSpec extends Omit<TokenUsageSpec, 'purpose'> {
  purpose: SwkLocalizedText;
}

interface LocalizedComponentMetaOverride {
  properties?: LocalizedPropSpec[];
  events?: LocalizedEventSpec[];
  states?: LocalizedStateSpec[];
  variants?: LocalizedVariantSpec[];
  layoutRules?: SwkLocalizedText[];
  tokens?: LocalizedTokenUsageSpec[];
}

const p = (
  name: string,
  type: string | SwkLocalizedText,
  defaultValue: string,
  ru: string,
  en: string,
  sboxParamType: string
): LocalizedPropSpec => ({
  name,
  type,
  defaultValue,
  description: { ru, en },
  sboxParamType,
});

const ev = (
  name: string,
  payload: string,
  ru: string,
  en: string,
  sboxCallback: string
): LocalizedEventSpec => ({
  name,
  payload,
  description: { ru, en },
  sboxCallback,
});

// Complete per-component API metadata for all 80 non-Button components (Button is in button.spec.ts -> 81/81 total).
const COMPONENT_META_OVERRIDES: Record<string, LocalizedComponentMetaOverride> = {
  // === ACTIONS ===
  close: {
    properties: [
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Размер кнопки закрытия (22/28/34px).',
        'Close button size (22/28/34px).',
        'SwkControlSize'
      ),
      p(
        'disabled',
        'boolean',
        'false',
        'Отключает взаимодействие.',
        'Disables user interaction.',
        'bool'
      ),
      p(
        'ariaLabel',
        'string',
        "'Close'",
        'Подпись доступности.',
        'Accessible aria-label text.',
        'string'
      ),
    ],
    events: [
      ev(
        'onClick',
        '(event: MouseEvent) => void',
        'Вызывается при закрытии элемента.',
        'Fired when dismissing the target element.',
        'Action? OnClick'
      ),
    ],
  },
  link: {
    properties: [
      p(
        'href',
        'string',
        "'#'",
        'Целевой URL или идентификатор перехода.',
        'Destination URL or navigation target.',
        'string'
      ),
      p(
        'variant',
        "'default' | 'muted' | 'heading' | 'text' | 'reset'",
        "'default'",
        'Визуальный стиль ссылки.',
        'Visual link style.',
        'SwkLinkVariant'
      ),
      p(
        'external',
        'boolean',
        'false',
        'Показывает иконку внешнего перехода open_in_new.',
        'Displays the external open_in_new indicator icon.',
        'bool'
      ),
    ],
  },
  toggle: {
    properties: [
      p(
        'defaultOpen',
        'boolean',
        'false',
        'Начальное состояние открытости.',
        'Initial open state.',
        'bool'
      ),
      p(
        'mode',
        "'click' | 'hover'",
        "'click'",
        'Способ переключения целевой панели.',
        'Interaction mode used to toggle the target panel.',
        'SwkTriggerMode'
      ),
      p(
        'trigger',
        '(ctx: { open: boolean; toggle: () => void }) => ReactNode',
        'required',
        'Элемент-триггер переключения.',
        'Render prop producing the toggle trigger element.',
        'RenderFragment<ToggleCtx>'
      ),
    ],
    events: [
      ev(
        'onOpenChange',
        '(open: boolean) => void',
        'Изменение состояния видимости.',
        'Fired when the visibility state changes.',
        'Action<bool>? OnOpenChange'
      ),
    ],
  },
  totop: {
    properties: [
      p(
        'targetSelector',
        'string?',
        'undefined',
        'CSS-селектор скроллируемого контейнера (или window).',
        'CSS selector for the scrollable container (defaults to window).',
        'Panel? Target'
      ),
      p(
        'label',
        'string?',
        'undefined',
        'Опциональная текстовая подпись рядом со стрелкой.',
        'Optional text label rendered beside the arrow.',
        'string?'
      ),
    ],
    events: [
      ev(
        'onClick',
        '() => void',
        'Плавный скролл к началу контейнера.',
        'Smoothly scrolls back to the top of the container.',
        'Action? OnScrollTop'
      ),
    ],
  },

  // === FORMS & INPUT ===
  form: {
    properties: [
      p(
        'layout',
        "'stacked' | 'horizontal'",
        "'stacked'",
        'Раскладка подписи и поля в FormField.',
        'Label and control arrangement inside FormField.',
        'SwkFormLayout'
      ),
      p(
        'state',
        "'default' | 'success' | 'danger'",
        "'default'",
        'Состояние валидации для Input, Textarea и Select.',
        'Validation state for Input, Textarea, and Select.',
        'SwkValidationState'
      ),
      p(
        'variant',
        "'primary' | 'positive' | 'warning' | 'danger'",
        "'positive'",
        'Цветовая роль SS14 слайдера Range.',
        'SS14 semantic color role for the Range slider.',
        'SwkStatusVariant'
      ),
      p(
        'disabled',
        'boolean',
        'false',
        'Блокирует редактирование контролов формы.',
        'Disables editing across form controls.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(value: string | number | boolean) => void',
        'Обновление значения поля, чекбокса, селекта или слайдера.',
        'Updates the value of an input, checkbox, select, or slider.',
        'Action<T>? ValueChanged'
      ),
    ],
  },
  search: {
    properties: [
      p(
        'value',
        'string?',
        'undefined',
        'Текущая строка поискового запроса.',
        'Current search query string.',
        'string'
      ),
      p(
        'variant',
        "'default' | 'large' | 'navbar'",
        "'default'",
        'Масштаб и стиль поисковой строки UIkit.',
        'UIkit search field scale and surface variant.',
        'SwkSearchVariant'
      ),
      p(
        'placeholder',
        'string',
        "'Search...'",
        'Подсказка при пустом вводе.',
        'Placeholder hint shown when empty.',
        'string'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(value: string) => void',
        'Изменение поискового запроса и сброс кнопкой очистки.',
        'Fired on query input or when cleared via the reset button.',
        'Action<string>? OnQueryChange'
      ),
    ],
  },
  upload: {
    properties: [
      p(
        'accept',
        'string?',
        'undefined',
        'Разрешённые MIME-типы и расширения файлов.',
        'Allowed MIME types and file extensions.',
        'string?'
      ),
      p(
        'multiple',
        'boolean',
        'true',
        'Разрешает выбор нескольких файлов.',
        'Allows selecting multiple files at once.',
        'bool'
      ),
      p(
        'disabled',
        'boolean',
        'false',
        'Блокирует перетаскивание и выбор файлов.',
        'Disables drag-and-drop and file selection.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onFilesSelected',
        '(files: File[]) => void',
        'Передаёт выбранные или перетащенные файлы.',
        'Delivers files selected via picker or drag-and-drop.',
        'Action<List<string>>? OnFilesSelected'
      ),
    ],
  },

  // === NAVIGATION ===
  breadcrumb: {
    properties: [
      p(
        'items',
        'BreadcrumbItem[]',
        '[]',
        'Цепочка элементов пути (id, label, icon, disabled).',
        'Path items sequence (id, label, icon, disabled).',
        'List<SwkBreadcrumbItem>'
      ),
      p(
        'separator',
        "'chevron' | 'slash'",
        "'chevron'",
        'Вид разделителя между шагами пути.',
        'Separator style between breadcrumb segments.',
        'SwkBreadcrumbSeparator'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Переход по выбранному сегменту пути.',
        'Navigates to the selected breadcrumb segment.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  dotnav: {
    properties: [
      p(
        'count',
        'number',
        'required',
        'Количество точек-индикаторов.',
        'Total number of indicator dots.',
        'int'
      ),
      p(
        'activeIndex',
        'number',
        '0',
        'Индекс активного элемента.',
        'Zero-based index of the active item.',
        'int'
      ),
      p(
        'orientation',
        "'horizontal' | 'vertical'",
        "'horizontal'",
        'Направление ряда точек.',
        'Axis direction of the indicator row.',
        'SwkOrientation'
      ),
      p(
        'variant',
        "'circle' | 'diamond' | 'bar'",
        "'circle'",
        'Геометрия маркера (точка, ромб, полоска).',
        'Marker shape (circle, diamond, or bar).',
        'SwkDotVariant'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(index: number) => void',
        'Выбор индекса слайда или страницы.',
        'Selects a target slide or page index.',
        'Action<int>? OnChange'
      ),
    ],
  },
  dropnav: {
    properties: [
      p(
        'menus',
        'DropnavMenu[]',
        '[]',
        'Элементы панели, одиночные и многоколоночные подменю.',
        'Bar items along with single- and multi-column submenus.',
        'List<SwkDropnavMenu>'
      ),
      p(
        'mode',
        "'click, hover' | 'click' | 'hover'",
        "'click, hover'",
        'Режим открытия меню (клик фиксирует панель, hover держит задержку delayHide).',
        'Menu activation mode (click pins the panel; hover honors delayHide).',
        'SwkDropMode'
      ),
      p(
        'variant',
        "'bar' | 'subnav' | 'subnav-pill' | 'tab'",
        "'bar'",
        'Стиль навигационной полосы (панель, subnav, пилюли, вкладки).',
        'Navigation strip presentation (bar, subnav, pills, or tabs).',
        'SwkDropnavVariant'
      ),
      p(
        'align',
        "'left' | 'center' | 'right'",
        "'left'",
        'Горизонтальное выравнивание панели и выпадающих меню.',
        'Horizontal alignment of the bar and dropdown panels.',
        'SwkAlign'
      ),
      p(
        'dropbar',
        'boolean',
        'false',
        'Раскрывает меню как полноширинную секцию Dropbar под навигацией.',
        'Expands menus as a full-width Dropbar section below the bar.',
        'bool'
      ),
      p(
        'stretch',
        'boolean',
        'false',
        'Растягивает выпадающую панель на всю ширину контейнера.',
        'Stretches the dropdown panel across the full container width.',
        'bool'
      ),
      p(
        'parentIcon',
        'boolean',
        'true',
        'Отображает вращающуюся стрелку родительского пункта.',
        'Displays a rotating chevron indicator on parent items.',
        'bool'
      ),
      p(
        'delayHide',
        'number',
        '420',
        'Задержка скрытия (мс) в режиме hover при уходе курсора.',
        'Hide delay in milliseconds when the pointer leaves in hover mode.',
        'int'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(menuId: string, itemId: string) => void',
        'Выбор пункта верхнего уровня или вложенного меню.',
        'Fired when selecting a top-level or nested menu item.',
        'Action<string, string>? OnSelect'
      ),
    ],
  },
  iconnav: {
    properties: [
      p(
        'items',
        'IconnavItem[]',
        '[]',
        'Список кнопок с иконкой Material Sharp, подписью и опциональным badge.',
        'Toolbar buttons with Material Sharp icon, label, and optional badge.',
        'List<SwkIconnavItem>'
      ),
      p(
        'activeId',
        'string?',
        'undefined',
        'Идентификатор активной кнопки.',
        'Identifier of the active button.',
        'string?'
      ),
      p(
        'orientation',
        "'horizontal' | 'vertical'",
        "'horizontal'",
        'Горизонтальная или вертикальная панель.',
        'Horizontal or vertical toolbar orientation.',
        'SwkOrientation'
      ),
      p(
        'variant',
        "'attached' | 'spaced'",
        "'attached'",
        'Сцепленная полоса со скосом внешних углов или раздельные кнопки.',
        'Joined strip with chamfered outer corners or spaced buttons.',
        'SwkIconnavVariant'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенные 45° углы SS14 или строгие прямоугольники.',
        '45° SS14 chamfered corners or crisp rectangles.',
        'SwkShape'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Габарит кнопки (26 / 32 / 40px).',
        'Button footprint size (26 / 32 / 40px).',
        'SwkControlSize'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Нажатие на кнопку панели.',
        'Fired when clicking a toolbar button.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  nav: {
    properties: [
      p(
        'items',
        'NavItem[]',
        '[]',
        'Пункты, заголовки, разделители, подписи subtitle и вложенные ветки.',
        'Menu items, headers, dividers, subtitles, and nested branches.',
        'List<SwkNavItem>'
      ),
      p(
        'variant',
        "'default' | 'primary' | 'secondary'",
        "'default'",
        'Визуальный стиль UIkit Nav.',
        'UIkit Nav visual hierarchy variant.',
        'SwkNavVariant'
      ),
      p(
        'size',
        "'default' | 'medium' | 'large'",
        "'default'",
        'Масштаб типографики для primary nav.',
        'Typography scale for primary nav.',
        'SwkNavSize'
      ),
      p(
        'divider',
        'boolean',
        'false',
        'Добавляет горизонтальные разделители между пунктами.',
        'Adds horizontal dividers between menu items.',
        'bool'
      ),
      p(
        'center',
        'boolean',
        'false',
        'Центрирует текст и вложенные элементы.',
        'Centers labels and nested items.',
        'bool'
      ),
      p(
        'multiple',
        'boolean',
        'true',
        'Разрешает одновременно открывать несколько веток.',
        'Allows multiple nested branches to stay open at once.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Выбор пункта вертикального меню.',
        'Fired when selecting a vertical menu item.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  navbar: {
    properties: [
      p(
        'brand',
        'string',
        "'NT-OS'",
        'Название бренда или консоли.',
        'Brand or console title.',
        'string'
      ),
      p(
        'items',
        'NavbarItem[]',
        '[]',
        'Пункты верхней панели с поддержкой subtitle и dropdownItems.',
        'Top bar items supporting subtitles and dropdownItems.',
        'List<SwkNavbarItem>'
      ),
      p(
        'variant',
        "'default' | 'transparent' | 'primary'",
        "'default'",
        'Стиль фона верхней панели.',
        'Background surface style of the navbar.',
        'SwkNavbarVariant'
      ),
      p(
        'centeredBrand',
        'boolean',
        'false',
        'Размещает заголовок бренда по центру панели.',
        'Places the brand title at the center of the bar.',
        'bool'
      ),
      p(
        'rightSlot',
        'ReactNode?',
        'undefined',
        'Правая зона действий и статусов.',
        'Right-aligned slot for actions and status indicators.',
        'RenderFragment? RightSlot'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Выбор раздела или пункта выпадающего меню.',
        'Fired when selecting a section or dropdown item.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  pagination: {
    properties: [
      p(
        'current',
        'number',
        '1',
        'Текущая активная страница.',
        'Currently active page number.',
        'int'
      ),
      p(
        'total',
        'number',
        'required',
        'Общее число страниц (автоматическое сокращение через …).',
        'Total page count (automatically truncated with an ellipsis).',
        'int'
      ),
      p(
        'variant',
        "'default' | 'attached' | 'prev-next'",
        "'default'",
        'Раздельные кнопки, сцепленная полоса SS14 или пара Previous/Next.',
        'Spaced buttons, joined SS14 strip, or Previous/Next pair.',
        'SwkPaginationVariant'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенные 45° внешние углы или прямоугольный режим.',
        '45° chamfered outer corners or square corners.',
        'SwkShape'
      ),
      p(
        'align',
        "'left' | 'center' | 'right'",
        "'left'",
        'Выравнивание блока пагинации.',
        'Horizontal alignment of the pagination bar.',
        'SwkAlign'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(page: number) => void',
        'Переход на выбранную страницу.',
        'Navigates to the selected page.',
        'Action<int>? OnPageChange'
      ),
    ],
  },
  slidenav: {
    properties: [
      p(
        'direction',
        "'prev' | 'next'",
        'required',
        'Направление (prev скашивает нижний левый угол, next - верхний правый).',
        'Navigation direction (prev chamfers bottom-left; next chamfers top-right).',
        'SwkSlideDirection'
      ),
      p(
        'size',
        "'small' | 'default' | 'large'",
        "'default'",
        'Размер кнопки (26 / 34 / 44px).',
        'Arrow button size (26 / 34 / 44px).',
        'SwkControlSize'
      ),
      p(
        'variant',
        "'default' | 'primary' | 'ghost'",
        "'default'",
        'Цветовой стиль кнопки.',
        'Color variant of the arrow button.',
        'SwkButtonVariant'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенный угол SS14 или прямоугольник.',
        'SS14 chamfered corner or square silhouette.',
        'SwkShape'
      ),
      p(
        'disabled',
        'boolean',
        'false',
        'Блокирует перелистывание на границе списка.',
        'Disables stepping when reaching the list boundary.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onClick',
        '() => void',
        'Переход к предыдущему или следующему слайду.',
        'Steps to the previous or next slide.',
        'Action? OnClick'
      ),
    ],
  },
  subnav: {
    properties: [
      p(
        'items',
        'SubnavItem[]',
        '[]',
        'Список вкладок вторичной навигации.',
        'List of secondary navigation items.',
        'List<SwkSubnavItem>'
      ),
      p(
        'activeId',
        'string',
        'required',
        'Активный пункт.',
        'Identifier of the active item.',
        'string'
      ),
      p(
        'variant',
        "'default' | 'divider' | 'pill'",
        "'default'",
        'Базовый, с разделителями или акцентные пилюли.',
        'Default links, vertical dividers, or accented pills.',
        'SwkSubnavVariant'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Геометрия пилюль (скосы SS14 или прямоугольник).',
        'Pill geometry (SS14 chamfers or square).',
        'SwkShape'
      ),
      p(
        'align',
        "'left' | 'center' | 'right'",
        "'left'",
        'Выравнивание списка.',
        'Horizontal alignment of the list.',
        'SwkAlign'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Переключение активного фильтра.',
        'Switches the active filter item.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  switcher: {
    properties: [
      p(
        'panels',
        'SwitcherPanel[]',
        '[]',
        'Набор панелей с заголовком, иконкой и контентом.',
        'Panels with title, icon, and body content.',
        'List<SwkSwitcherPanel>'
      ),
      p(
        'triggerStyle',
        "'pill' | 'subnav' | 'tab'",
        "'pill'",
        'Стиль переключателя (Subnav Pill, Divider или Tab).',
        'Trigger bar style (Subnav Pill, Divider, or Tab).',
        'SwkSwitcherTrigger'
      ),
      p(
        'activeId',
        'string?',
        'undefined',
        'Управляемый идентификатор активной панели.',
        'Controlled identifier of the active panel.',
        'string?'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(id: string) => void',
        'Смена отображаемой панели.',
        'Fired when switching to another panel.',
        'Action<string>? OnChange'
      ),
    ],
  },
  tab: {
    properties: [
      p(
        'items',
        'TabItem[]',
        '[]',
        'Набор вкладок (id, label, icon, badge, disabled, content).',
        'Tab definitions (id, label, icon, badge, disabled, content).',
        'List<SwkTabItem>'
      ),
      p(
        'position',
        "'top' | 'bottom' | 'left' | 'right'",
        "'top'",
        'Сторона размещения полосы вкладок.',
        'Edge where the tab strip is positioned.',
        'SwkTabPosition'
      ),
      p(
        'align',
        "'left' | 'center' | 'right' | 'justify'",
        "'left'",
        'Выравнивание или растягивание вкладок.',
        'Alignment or equal-width justification of tabs.',
        'SwkTabAlign'
      ),
      p(
        'variant',
        "'underline' | 'chamfer'",
        "'underline'",
        'Подчёркнутые вкладки или скошенные закладки SS14.',
        'Underlined tabs or chamfered SS14 folder tabs.',
        'SwkTabVariant'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(id: string) => void',
        'Выбор активной вкладки (поддерживает стрелки, Home/End).',
        'Selects the active tab (supports Arrow keys and Home/End).',
        'Action<string>? OnChange'
      ),
    ],
  },
  thumbnav: {
    properties: [
      p(
        'items',
        'ThumbnavItem[]',
        '[]',
        'Список карточек-миниатюр.',
        'List of thumbnail preview items.',
        'List<SwkThumbItem>'
      ),
      p(
        'activeId',
        'string',
        'required',
        'Активная миниатюра.',
        'Identifier of the active thumbnail.',
        'string'
      ),
      p(
        'orientation',
        "'horizontal' | 'vertical'",
        "'horizontal'",
        'Расположение ленты миниатюр.',
        'Orientation of the thumbnail strip.',
        'SwkOrientation'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенные 45° углы SS14 или прямоугольник.',
        '45° SS14 chamfered corners or square frame.',
        'SwkShape'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Выбор миниатюры.',
        'Fired when selecting a thumbnail.',
        'Action<string>? OnSelect'
      ),
    ],
  },

  // === LAYOUT & CONTAINERS ===
  align: {
    properties: [
      p(
        'side',
        "'left' | 'center' | 'right'",
        "'left'",
        'Горизонтальное выравнивание содержимого.',
        'Horizontal alignment of inner content.',
        'SwkAlign'
      ),
    ],
  },
  card: {
    properties: [
      p(
        'variant',
        "'default' | 'primary' | 'secondary' | 'elevated'",
        "'default'",
        'Тон поверхности карточки.',
        'Card background surface tone.',
        'SwkCardVariant'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Плотность внутренних отступов.',
        'Internal padding density.',
        'SwkControlSize'
      ),
      p(
        'shape',
        "'square' | 'chamfer'",
        "'square'",
        'Прямоугольная панель или скошенный контур SS14.',
        'Square panel or SS14 chamfered outline.',
        'SwkShape'
      ),
      p(
        'hover',
        'boolean',
        'false',
        'Подсветка рамки и внешняя тень при наведении.',
        'Highlights the border and adds an outer shadow on hover.',
        'bool'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок шапки карточки.',
        'Card header title.',
        'string?'
      ),
      p(
        'badge',
        'ReactNode?',
        'undefined',
        'Слот бейджа/метки в шапке.',
        'Badge or status tag slot in the header.',
        'RenderFragment? Badge'
      ),
      p(
        'footer',
        'ReactNode?',
        'undefined',
        'Нижняя панель действий карточки.',
        'Bottom footer action area.',
        'RenderFragment? Footer'
      ),
    ],
  },
  column: {
    properties: [
      p(
        'count',
        '2 | 3 | 4',
        '2',
        'Количество текстовых колонок.',
        'Number of text flow columns.',
        'int'
      ),
      p(
        'divider',
        'boolean',
        'true',
        'Рисует вертикальные линии между колонками.',
        'Draws vertical rules between columns.',
        'bool'
      ),
    ],
  },
  container: {
    properties: [
      p(
        'size',
        "'xsmall' | 'small' | 'medium' | 'large' | 'expand'",
        "'medium'",
        'Ограничение максимальной ширины (520 / 720 / 960 / 1200 / none).',
        'Maximum width constraint (520 / 720 / 960 / 1200 / none).',
        'SwkContainerSize'
      ),
    ],
  },
  divider: {
    properties: [
      p(
        'variant',
        "'default' | 'small' | 'icon' | 'vertical'",
        "'default'",
        'Тип разделителя (полный, короткий, с иконкой/подписью, вертикальный).',
        'Divider style (full, short, icon/label, or vertical).',
        'SwkDividerVariant'
      ),
      p(
        'icon',
        'SwkIconName',
        "'bolt'",
        'Иконка для варианта icon.',
        'Icon displayed when variant is icon.',
        'string'
      ),
      p(
        'label',
        'string?',
        'undefined',
        'Центральная текстовая метка.',
        'Centered text label.',
        'string?'
      ),
    ],
  },
  flex: {
    properties: [
      p(
        'direction',
        "'row' | 'column' | 'row-reverse' | 'column-reverse'",
        "'row'",
        'Направление главной оси (1:1 с S&box Yoga flex-direction).',
        'Main-axis direction (1:1 with S&box Yoga flex-direction).',
        'SwkFlexDirection'
      ),
      p(
        'align',
        "'start' | 'center' | 'end' | 'stretch' | 'baseline'",
        "'center'",
        'Выравнивание по поперечной оси.',
        'Cross-axis alignment.',
        'SwkFlexAlign'
      ),
      p(
        'justify',
        "'start' | 'center' | 'end' | 'between' | 'around'",
        "'start'",
        'Распределение вдоль главной оси.',
        'Main-axis distribution.',
        'SwkFlexJustify'
      ),
      p(
        'wrap',
        'boolean',
        'false',
        'Перенос элементов на следующую строку.',
        'Wraps items onto additional lines.',
        'bool'
      ),
      p(
        'gap',
        "'0' | 'xs' | 'sm' | 'md' | 'lg'",
        "'sm'",
        'Токен-интервал между элементами.',
        'Token-based gap between child items.',
        'SwkSpacingToken'
      ),
    ],
  },
  grid: {
    properties: [
      p(
        'cols',
        '1 | 2 | 3 | 4',
        '3',
        'Число колонок адаптивной сетки.',
        'Number of responsive grid columns.',
        'int'
      ),
      p(
        'gap',
        "'collapse' | 'small' | 'medium' | 'large'",
        "'medium'",
        'Отступ ячеек (collapse стыкует 1px швы и скашивает только внешние углы).',
        'Cell spacing (collapse joins 1px seams and chamfers only outer corners).',
        'SwkGridGap'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Автоматические фаски SS14 на внешних углах (collapse) или каждой ячейке (gapped).',
        'Automatic SS14 chamfers on outer corners (collapse) or each cell (gapped).',
        'SwkShape'
      ),
      p(
        'divider',
        'boolean',
        'false',
        'Вертикальные разделители между колонками.',
        'Vertical dividers between columns.',
        'bool'
      ),
      p(
        'match',
        'boolean',
        'false',
        'Выравнивает высоту карточек в строке.',
        'Matches card heights across each row.',
        'bool'
      ),
    ],
  },
  height: {
    properties: [
      p(
        'size',
        "'small' | 'medium' | 'large' | 'full'",
        "'small'",
        'Фиксированная высота (110 / 180 / 260px / 100%).',
        'Fixed height preset (110 / 180 / 260px / 100%).',
        'SwkHeightSize'
      ),
      p(
        'scrollable',
        'boolean',
        'false',
        'Включает вертикальную прокрутку при переполнении.',
        'Enables vertical scrolling on overflow.',
        'bool'
      ),
    ],
  },
  margin: {
    properties: [
      p(
        'size',
        "'none' | 'xs' | 'sm' | 'md' | 'lg' | 'xl'",
        "'md'",
        'Шаг внешней шкалы отступов.',
        'Outer margin token scale step.',
        'SwkSpacingToken'
      ),
      p(
        'side',
        "'all' | 'top' | 'bottom' | 'horizontal' | 'vertical'",
        "'all'",
        'Целевые стороны отступа.',
        'Target box sides receiving the margin.',
        'SwkBoxSide'
      ),
    ],
  },
  padding: {
    properties: [
      p(
        'size',
        "'none' | 'xs' | 'sm' | 'md' | 'lg' | 'xl'",
        "'md'",
        'Шаг внутренней шкалы отступов.',
        'Inner padding token scale step.',
        'SwkSpacingToken'
      ),
    ],
  },
  position: {
    properties: [
      p(
        'anchor',
        "'top-left' | 'top-center' | 'top-right' | 'center-left' | 'center' | 'center-right' | 'bottom-left' | 'bottom-center' | 'bottom-right' | 'cover'",
        "'top-right'",
        'Точка привязки внутри относительного контейнера.',
        'Anchor point inside a relative container.',
        'SwkPositionAnchor'
      ),
      p(
        'inset',
        "'none' | 'small' | 'medium'",
        "'small'",
        'Внутренний отступ от края контейнера (0 / 8 / 16px).',
        'Inset offset from the container edge (0 / 8 / 16px).',
        'SwkSpacingToken'
      ),
    ],
  },
  section: {
    properties: [
      p(
        'variant',
        "'default' | 'muted' | 'primary' | 'secondary'",
        "'default'",
        'Фоновый слой секции из палитры SS14.',
        'Section background layer from the SS14 palette.',
        'SwkSurfaceVariant'
      ),
      p(
        'size',
        "'xsmall' | 'small' | 'medium' | 'large'",
        "'medium'",
        'Вертикальный ритм внутренних отступов.',
        'Vertical padding rhythm.',
        'SwkSectionSize'
      ),
    ],
  },
  sticky: {
    properties: [
      p(
        'offset',
        'number',
        '0',
        'Верхний отступ закрепления в пикселях.',
        'Top sticky offset in pixels.',
        'float'
      ),
    ],
  },
  tile: {
    properties: [
      p(
        'variant',
        "'default' | 'muted' | 'primary' | 'secondary'",
        "'default'",
        'Тон плитки из палитры SS14.',
        'Tile surface tone from the SS14 palette.',
        'SwkSurfaceVariant'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Размер внутренних отступов плитки.',
        'Tile internal padding size.',
        'SwkControlSize'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенные 45° углы SS14 (автоматически адаптируются внутри Grid collapse).',
        '45° SS14 chamfered corners (auto-adapted inside a collapsed Grid).',
        'SwkShape'
      ),
    ],
  },
  width: {
    properties: [
      p(
        'fraction',
        "'1-1' | '1-2' | '1-3' | '2-3' | '1-4' | '3-4' | 'auto' | 'expand'",
        "'1-1'",
        'Доля ширины контейнера.',
        'Fractional share of the parent container width.',
        'SwkWidthFraction'
      ),
    ],
  },

  // === DATA DISPLAY & TYPOGRAPHY ===
  accordion: {
    properties: [
      p(
        'items',
        'AccordionItem[]',
        '[]',
        'Секции аккордеона (id, title, meta, icon, content).',
        'Accordion sections (id, title, meta, icon, content).',
        'List<SwkAccordionItem>'
      ),
      p(
        'multiple',
        'boolean',
        'false',
        'Разрешает держать открытыми сразу несколько секций.',
        'Allows multiple sections to remain open simultaneously.',
        'bool'
      ),
      p(
        'collapsible',
        'boolean',
        'true',
        'Если false, последняя открытая секция остаётся раскрытой.',
        'When false, keeps the last open section expanded.',
        'bool'
      ),
      p(
        'variant',
        "'default' | 'separated'",
        "'default'",
        'Единый блок с разделителями или отдельные карточки.',
        'Unified divided stack or separated individual cards.',
        'SwkAccordionVariant'
      ),
      p(
        'defaultOpenIds',
        'string[]',
        '[]',
        'Идентификаторы изначально раскрытых секций.',
        'IDs of sections expanded on initial render.',
        'List<string>'
      ),
    ],
    events: [
      ev(
        'toggle',
        '(id: string) => void',
        'Раскрытие или сворачивание секции.',
        'Fired when expanding or collapsing a section.',
        'Action<string>? OnToggle'
      ),
    ],
  },
  article: {
    properties: [
      p(
        'title',
        'string',
        'required',
        'Заголовок документа или рапорта.',
        'Document or report heading.',
        'string'
      ),
      p(
        'meta',
        'string?',
        'undefined',
        'Строка метаданных (автор, время, отдел).',
        'Metadata line (author, timestamp, department).',
        'string?'
      ),
      p(
        'lead',
        'string?',
        'undefined',
        'Вводный абзац повышенной читаемости.',
        'Introductory lead paragraph with larger typography.',
        'string?'
      ),
      p(
        'footer',
        'ReactNode?',
        'undefined',
        'Нижняя полоса меток, бейджей и ссылок.',
        'Footer row for tags, badges, and actions.',
        'RenderFragment? Footer'
      ),
    ],
  },
  badge: {
    properties: [
      p(
        'variant',
        "'default' | 'primary' | 'secondary' | 'success' | 'warning' | 'danger' | 'highlight'",
        "'primary'",
        'Цветовая роль счётчика из палитры SS14.',
        'Counter semantic color role from the SS14 palette.',
        'SwkStatusVariant'
      ),
      p(
        'shape',
        "'chamfer' | 'square' | 'pill'",
        "'chamfer'",
        'Скошенные 45° углы SS14 (по умолчанию), прямоугольник или капсула.',
        '45° SS14 chamfers (default), square, or pill capsule.',
        'SwkBadgeShape'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Размер счётчика (18 / 22 / 26px).',
        'Badge height scale (18 / 22 / 26px).',
        'SwkControlSize'
      ),
      p(
        'outline',
        'boolean',
        'false',
        'Полупрозрачный контурный стиль.',
        'Translucent outlined badge style.',
        'bool'
      ),
      p(
        'icon',
        'SwkIconName?',
        'undefined',
        'Опциональная рубленая иконка слева.',
        'Optional sharp leading icon.',
        'string?'
      ),
    ],
  },
  base: {
    properties: [
      p(
        'children',
        'ReactNode',
        'required',
        'HTML/разметка абзацев, kbd, code, mark, blockquote и pre.',
        'HTML content with paragraphs, kbd, code, mark, blockquote, and pre.',
        'RenderFragment ChildContent'
      ),
    ],
  },
  comment: {
    properties: [
      p(
        'author',
        'string',
        'required',
        'Имя автора или роль члена экипажа.',
        'Author name or crew role.',
        'string'
      ),
      p(
        'meta',
        'string?',
        'undefined',
        'Метка времени и канала связи.',
        'Timestamp and communication channel metadata.',
        'string?'
      ),
      p(
        'avatarIcon',
        'SwkIconName',
        "'person'",
        'Иконка аватара.',
        'Avatar icon name.',
        'string'
      ),
      p(
        'primary',
        'boolean',
        'false',
        'Выделяет приоритетное сообщение рамкой и фоном.',
        'Highlights a priority message with accented border and surface.',
        'bool'
      ),
      p(
        'actions',
        'ReactNode?',
        'undefined',
        'Слот тегов или кнопок в шапке комментария.',
        'Slot for tags or actions in the comment header.',
        'RenderFragment? Actions'
      ),
      p(
        'replies',
        'ReactNode?',
        'undefined',
        'Вложенная ветка ответов.',
        'Nested reply thread.',
        'RenderFragment? Replies'
      ),
    ],
  },
  countdown: {
    properties: [
      p(
        'initialSeconds',
        'number',
        '9425',
        'Начальное время отсчёта в секундах.',
        'Starting duration in seconds.',
        'int'
      ),
      p(
        'running',
        'boolean',
        'true',
        'Запуск или пауза таймера.',
        'Controls whether the timer is running or paused.',
        'bool'
      ),
      p(
        'showDays',
        'boolean',
        'true',
        'Отображать ли ячейку дней.',
        'Shows or hides the days cell.',
        'bool'
      ),
      p(
        'separator',
        'string',
        "':'",
        'Разделитель между ячейками времени.',
        'Separator character between time units.',
        'string'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Геометрия ячеек цифр.',
        'Digit cell corner geometry.',
        'SwkShape'
      ),
    ],
  },
  'description-list': {
    properties: [
      p(
        'items',
        'DescriptionListItem[]',
        '[]',
        'Пары term / description для телеметрии и спецификаций.',
        'Term / description pairs for telemetry and specifications.',
        'List<SwkDescriptionItem>'
      ),
      p(
        'divider',
        'boolean',
        'true',
        'Горизонтальные разделители строк.',
        'Horizontal dividers between rows.',
        'bool'
      ),
      p(
        'horizontal',
        'boolean',
        'false',
        'Табличное расположение ключа слева и значения справа.',
        'Tabular layout placing keys on the left and values on the right.',
        'bool'
      ),
    ],
  },
  filter: {
    properties: [
      p(
        'items',
        'FilterItem[]',
        '[]',
        'Набор карточек с категориями и приоритетами.',
        'Collection of cards with categories and priority values.',
        'List<SwkFilterItem>'
      ),
      p(
        'categories',
        'string[]',
        '[]',
        'Список фильтруемых категорий.',
        'List of filterable categories.',
        'List<string>'
      ),
    ],
  },
  heading: {
    properties: [
      p(
        'as',
        "'h1' | 'h2' | 'h3' | 'h4' | 'h5' | 'h6'",
        "'h2'",
        'Семантический тег заголовка.',
        'Semantic HTML heading tag.',
        'string'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large' | 'xlarge'",
        "'medium'",
        'Типографический масштаб.',
        'Typographic size scale.',
        'SwkHeadingSize'
      ),
      p(
        'modifier',
        "'none' | 'divider' | 'bullet' | 'line'",
        "'none'",
        'Декоративный модификатор UIkit.',
        'Decorative UIkit heading modifier.',
        'SwkHeadingModifier'
      ),
      p(
        'align',
        "'left' | 'center' | 'right'",
        "'left'",
        'Горизонтальное выравнивание.',
        'Horizontal text alignment.',
        'SwkAlign'
      ),
    ],
  },
  label: {
    properties: [
      p(
        'variant',
        "'default' | 'primary' | 'success' | 'warning' | 'danger' | 'highlight'",
        "'default'",
        'Семантический статус-бейдж SS14.',
        'Semantic SS14 status tone.',
        'SwkLabelVariant'
      ),
      p(
        'shape',
        "'square' | 'chamfer'",
        "'square'",
        'Прямоугольный или скошенный SS14 контур.',
        'Square or SS14 chamfered silhouette.',
        'SwkShape'
      ),
      p(
        'size',
        "'small' | 'medium'",
        "'medium'",
        'Высота метки (19 / 22px).',
        'Label height (19 / 22px).',
        'SwkControlSize'
      ),
      p(
        'icon',
        'SwkIconName?',
        'undefined',
        'Опциональная рубленая иконка слева.',
        'Optional sharp leading icon.',
        'string?'
      ),
    ],
  },
  leader: {
    properties: [
      p(
        'label',
        'ReactNode',
        'required',
        'Левая подпись позиции.',
        'Left-side item label.',
        'RenderFragment Label'
      ),
      p(
        'value',
        'ReactNode',
        'required',
        'Правое числовое значение или цена.',
        'Right-side numeric value or readout.',
        'RenderFragment Value'
      ),
    ],
  },
  list: {
    properties: [
      p(
        'items',
        'ReactNode[]',
        '[]',
        'Элементы списка.',
        'List item entries.',
        'List<RenderFragment>'
      ),
      p(
        'marker',
        "'none' | 'disc' | 'square' | 'decimal' | 'hyphen'",
        "'disc'",
        'Стиль маркера пунктов.',
        'Bullet or numbering marker style.',
        'SwkListMarker'
      ),
      p(
        'divider',
        'boolean',
        'false',
        'Разделители между строками.',
        'Horizontal dividers between rows.',
        'bool'
      ),
      p(
        'striped',
        'boolean',
        'false',
        'Чередование фона строк.',
        'Alternating striped row backgrounds.',
        'bool'
      ),
      p(
        'size',
        "'collapse' | 'default' | 'large'",
        "'default'",
        'Плотность вертикальных отступов.',
        'Vertical item spacing density.',
        'SwkControlSize'
      ),
      p(
        'tone',
        "'default' | 'muted' | 'primary' | 'secondary'",
        "'default'",
        'Цветовая тональность маркеров.',
        'Color tone of list markers.',
        'SwkSurfaceVariant'
      ),
    ],
  },
  sortable: {
    properties: [
      p(
        'items',
        'SortableItem[]',
        '[]',
        'Список перетаскиваемых элементов (id, label, meta).',
        'Reorderable items list (id, label, meta).',
        'List<SwkSortableItem>'
      ),
    ],
    events: [
      ev(
        'onChange',
        '(next: SortableItem[]) => void',
        'Вызывается после перестановки мышью или кнопками вверх/вниз.',
        'Fired after reordering via drag-and-drop or up/down controls.',
        'Action<List<SwkSortableItem>>? OnReorder'
      ),
    ],
  },
  table: {
    properties: [
      p(
        'columns',
        'TableColumn<T>[]',
        '[]',
        'Определение колонок, выравнивания и сортировки.',
        'Column definitions including alignment and sorting.',
        'List<SwkTableColumn>'
      ),
      p(
        'rows',
        'T[]',
        '[]',
        'Массив строк данных.',
        'Array of data rows.',
        'List<T>'
      ),
      p(
        'striped',
        'boolean',
        'true',
        'Чередование фона строк.',
        'Alternating row background shading.',
        'bool'
      ),
      p(
        'hover',
        'boolean',
        'true',
        'Подсветка строки при наведении.',
        'Highlights a row on pointer hover.',
        'bool'
      ),
      p(
        'compact',
        'boolean',
        'false',
        'Плотный режим TGUI для больших таблиц.',
        'Dense TGUI mode for large data tables.',
        'bool'
      ),
      p(
        'selectable',
        'boolean',
        'false',
        'Выделение активной строки по клику.',
        'Enables active row selection on click.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onSelectRow',
        '(row: T) => void',
        'Клик по строке таблицы.',
        'Fired when clicking a table row.',
        'Action<T>? OnRowSelect'
      ),
    ],
  },
  text: {
    properties: [
      p(
        'variant',
        "'default' | 'lead' | 'meta' | 'muted' | 'emphasis' | 'primary' | 'secondary' | 'success' | 'warning' | 'danger'",
        "'default'",
        'Семантический цвет и стиль текста.',
        'Semantic text color and emphasis style.',
        'SwkTextVariant'
      ),
      p(
        'size',
        "'small' | 'default' | 'large'",
        "'default'",
        'Размер шрифта.',
        'Font size scale.',
        'SwkControlSize'
      ),
      p(
        'mono',
        'boolean',
        'false',
        'Моноширинное начертание для телеметрии.',
        'Monospace typeface for telemetry readouts.',
        'bool'
      ),
      p(
        'uppercase',
        'boolean',
        'false',
        'Верхний регистр с трекингом.',
        'Uppercase transform with letter tracking.',
        'bool'
      ),
      p(
        'truncate',
        'boolean',
        'false',
        'Обрезка длинной строки с многоточием.',
        'Truncates overflowing single-line text with an ellipsis.',
        'bool'
      ),
    ],
  },

  // === FEEDBACK & STATUS ===
  alert: {
    properties: [
      p(
        'variant',
        "'default' | 'primary' | 'success' | 'warning' | 'danger'",
        "'default'",
        'Семантический тип уведомления из палитры SS14.',
        'Semantic alert tone from the SS14 palette.',
        'SwkStatusVariant'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок сообщения.',
        'Alert heading.',
        'string?'
      ),
      p(
        'icon',
        'SwkIconName?',
        'auto',
        'Иконка Material Symbols Sharp.',
        'Material Symbols Sharp status icon.',
        'string?'
      ),
      p(
        'closable',
        'boolean',
        'false',
        'Добавляет кнопку закрытия Close.',
        'Renders a Close dismiss button.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onClose',
        '() => void',
        'Событие закрытия баннера.',
        'Fired when dismissing the alert banner.',
        'Action? OnClose'
      ),
    ],
  },
  notification: {
    properties: [
      p(
        'items',
        'NotificationItem[]',
        '[]',
        'Очередь активных уведомлений (id, title, message, variant).',
        'Queue of active notifications (id, title, message, variant).',
        'List<SwkNotification>'
      ),
      p(
        'position',
        "'inline' | 'top-right' | 'top-left' | 'bottom-right' | 'bottom-center'",
        "'inline'",
        'Якорь позиционирования стека тостов.',
        'Viewport anchor for the toast notification stack.',
        'SwkNotifyPosition'
      ),
    ],
    events: [
      ev(
        'onDismiss',
        '(id: string) => void',
        'Закрытие конкретного уведомления.',
        'Dismisses a specific notification item.',
        'Action<string>? OnDismiss'
      ),
    ],
  },
  placeholder: {
    properties: [
      p(
        'icon',
        'SwkIconName',
        "'layers'",
        'Иконка пустого состояния.',
        'Empty-state illustration icon.',
        'string'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок заглушки.',
        'Placeholder heading.',
        'string?'
      ),
      p(
        'description',
        'string?',
        'undefined',
        'Пояснительный текст.',
        'Supporting explanation text.',
        'string?'
      ),
      p(
        'action',
        'ReactNode?',
        'undefined',
        'Кнопка первичного действия.',
        'Primary call-to-action control.',
        'RenderFragment? Action'
      ),
    ],
  },
  progress: {
    properties: [
      p(
        'value',
        'number',
        '0',
        'Текущее значение шкалы.',
        'Current progress bar value.',
        'float'
      ),
      p(
        'max',
        'number',
        '100',
        'Максимальное значение.',
        'Maximum progress value.',
        'float'
      ),
      p(
        'variant',
        "'default' | 'primary' | 'success' | 'warning' | 'danger'",
        "'primary'",
        'Семантический цвет индикатора.',
        'Semantic indicator fill color.',
        'SwkStatusVariant'
      ),
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Высота полосы (7 / 11 / 16px).',
        'Track height (7 / 11 / 16px).',
        'SwkControlSize'
      ),
      p(
        'shape',
        "'chamfer' | 'square'",
        "'chamfer'",
        'Скошенные края SS14 или прямоугольный трек.',
        'SS14 chamfered ends or rectangular track.',
        'SwkShape'
      ),
      p(
        'showValue',
        'boolean',
        'false',
        'Выводит процент в моноширинном формате.',
        'Displays the percentage readout in monospace digits.',
        'bool'
      ),
    ],
  },
  spinner: {
    properties: [
      p(
        'size',
        "'small' | 'medium' | 'large'",
        "'medium'",
        'Диаметр индикатора (16 / 24 / 34px).',
        'Spinner diameter (16 / 24 / 34px).',
        'SwkControlSize'
      ),
      p(
        'label',
        'string?',
        'undefined',
        'Текстовый статус рядом со спиннером.',
        'Optional status label beside the spinner.',
        'string?'
      ),
    ],
  },

  // === OVERLAYS & POPUPS ===
  drop: {
    properties: [
      p(
        'trigger',
        'ReactNode',
        'required',
        'Элемент-триггер, открывающий контейнер.',
        'Trigger element that opens the floating container.',
        'RenderFragment Trigger'
      ),
      p(
        'mode',
        "'click, hover' | 'click' | 'hover'",
        "'click, hover'",
        'Режим открытия (клик фиксирует, hover использует мост и delayHide).',
        'Opening mode (click pins open; hover uses a bridge and delayHide).',
        'SwkDropMode'
      ),
      p(
        'position',
        { ru: 'SwkDropPosition (12 точек)', en: 'SwkDropPosition (12 anchors)' },
        "'bottom-left'",
        'Сторона и выравнивание относительно триггера.',
        'Placement side and alignment relative to the trigger.',
        'SwkDropPosition'
      ),
      p(
        'width',
        "'default' | 'medium' | 'large'",
        "'default'",
        'Минимальная ширина всплывающего блока (240 / 310 / 420px).',
        'Minimum floating panel width (240 / 310 / 420px).',
        'SwkDropWidth'
      ),
      p(
        'offset',
        'number',
        '6',
        'Зазор между триггером и панелью в пикселях.',
        'Gap between trigger and floating panel in pixels.',
        'float'
      ),
      p(
        'animation',
        "'fade' | 'slide-top' | 'scale-up'",
        "'fade'",
        'Анимация появления контейнера.',
        'Container entrance animation.',
        'SwkDropAnimation'
      ),
      p(
        'delayHide',
        'number',
        '380',
        'Задержка скрытия (мс) в hover-режиме.',
        'Hide delay in milliseconds for hover mode.',
        'int'
      ),
    ],
  },
  dropbar: {
    properties: [
      p(
        'open',
        'boolean',
        'false',
        'Управляет видимостью полноширинной панели.',
        'Controls visibility of the full-width panel.',
        'bool'
      ),
      p(
        'direction',
        "'top' | 'bottom' | 'left' | 'right'",
        "'top'",
        'Сторона раскрытия и акцентной кромки.',
        'Slide direction and accented edge side.',
        'SwkDirection'
      ),
      p(
        'size',
        "'default' | 'large'",
        "'default'",
        'Стандартные или увеличенные внутренние отступы.',
        'Standard or expanded internal padding.',
        'SwkControlSize'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок шапки dropbar.',
        'Dropbar header title.',
        'string?'
      ),
    ],
    events: [
      ev(
        'onClose',
        '() => void',
        'Закрытие по кнопке Close или клавише Esc.',
        'Fired on Close button click or Esc key.',
        'Action? OnClose'
      ),
    ],
  },
  dropdown: {
    properties: [
      p(
        'trigger',
        'ReactNode',
        'required',
        'Кнопка или элемент открытия меню.',
        'Button or element opening the menu.',
        'RenderFragment Trigger'
      ),
      p(
        'items',
        'DropdownItem[]',
        '[]',
        'Пункты меню, заголовки, разделители, горячие клавиши и danger-действия.',
        'Menu items, headers, dividers, shortcuts, and danger actions.',
        'List<SwkMenuItem>'
      ),
      p(
        'columns',
        'DropdownColumn[]?',
        'undefined',
        'Многоколоночная сетка разделов (UIkit uk-drop-grid).',
        'Multi-column section layout (UIkit uk-drop-grid).',
        'List<SwkMenuColumn>?'
      ),
      p(
        'mode',
        "'click' | 'hover' | 'click, hover'",
        "'click'",
        'Режим раскрытия (с hover-мостом и фиксацией клика).',
        'Opening mode with hover bridge and click pinning.',
        'SwkDropMode'
      ),
      p(
        'position',
        { ru: 'SwkDropPosition (12 точек)', en: 'SwkDropPosition (12 anchors)' },
        "'bottom-left'",
        'Позиция меню относительно триггера.',
        'Menu placement relative to the trigger.',
        'SwkDropPosition'
      ),
      p(
        'size',
        "'default' | 'large'",
        "'default'",
        'Стандартная или увеличенная плотность отступов.',
        'Standard or spacious item padding density.',
        'SwkControlSize'
      ),
      p(
        'animation',
        "'fade' | 'slide-top' | 'scale-up'",
        "'fade'",
        'Анимация открытия меню.',
        'Menu opening animation.',
        'SwkDropAnimation'
      ),
    ],
    events: [
      ev(
        'onSelect',
        '(id: string) => void',
        'Выбор пункта меню.',
        'Fired when selecting a menu item.',
        'Action<string>? OnSelect'
      ),
    ],
  },
  lightbox: {
    properties: [
      p(
        'slides',
        'LightboxSlide[]',
        '[]',
        'Коллекция слайдов (title, caption, accent, icon).',
        'Slide collection (title, caption, accent, icon).',
        'List<SwkLightboxSlide>'
      ),
      p(
        'openIndex',
        'number | null',
        'null',
        'Индекс открытого слайда (null закрывает просмотр).',
        'Index of the active slide (null closes the viewer).',
        'int?'
      ),
    ],
    events: [
      ev(
        'onChangeIndex',
        '(index: number | null) => void',
        'Перелистывание стрелками или закрытие по Esc/фону.',
        'Navigates via arrows or closes via Esc/backdrop.',
        'Action<int?>? OnIndexChange'
      ),
    ],
  },
  modal: {
    properties: [
      p(
        'open',
        'boolean',
        'false',
        'Управляет открытием диалога.',
        'Controls whether the dialog is open.',
        'bool'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок окна.',
        'Dialog window title.',
        'string?'
      ),
      p(
        'size',
        "'default' | 'large' | 'full'",
        "'default'",
        'Ширина модального окна (500 / 760 / 100%).',
        'Modal width preset (500 / 760 / 100%).',
        'SwkModalSize'
      ),
      p(
        'centered',
        'boolean',
        'true',
        'Вертикальное центрирование в окне просмотра.',
        'Vertically centers the dialog in the viewport.',
        'bool'
      ),
      p(
        'footer',
        'ReactNode?',
        'undefined',
        'Зона кнопок подтверждения и отмены.',
        'Footer slot for confirmation and cancel buttons.',
        'RenderFragment? Footer'
      ),
    ],
    events: [
      ev(
        'onClose',
        '() => void',
        'Закрытие по кнопке, фону или клавише Esc.',
        'Fired on Close button, backdrop click, or Esc key.',
        'Action? OnClose'
      ),
    ],
  },
  offcanvas: {
    properties: [
      p(
        'open',
        'boolean',
        'false',
        'Открытие выдвижной панели.',
        'Controls whether the side drawer is open.',
        'bool'
      ),
      p(
        'side',
        "'left' | 'right'",
        "'right'",
        'Сторона экрана для выдвижения.',
        'Screen edge from which the drawer slides out.',
        'SwkSide'
      ),
      p(
        'mode',
        "'slide' | 'overlay'",
        "'slide'",
        'Режим отображения панели поверх интерфейса.',
        'Drawer display mode above the page content.',
        'SwkOffcanvasMode'
      ),
      p(
        'title',
        'string?',
        'undefined',
        'Заголовок шапки панели.',
        'Drawer header title.',
        'string?'
      ),
    ],
    events: [
      ev(
        'onClose',
        '() => void',
        'Закрытие панели по фону, Close или Esc.',
        'Fired on backdrop click, Close button, or Esc key.',
        'Action? OnClose'
      ),
    ],
  },
  overlay: {
    properties: [
      p(
        'variant',
        "'default' | 'primary' | 'dark'",
        "'dark'",
        'Цвет и плотность подложки.',
        'Overlay surface tint and opacity.',
        'SwkOverlayVariant'
      ),
      p(
        'position',
        "'bottom' | 'top' | 'center' | 'cover'",
        "'bottom'",
        'Область покрытия внутри контейнера.',
        'Region covered inside the parent container.',
        'SwkOverlayPosition'
      ),
    ],
  },
  tooltip: {
    properties: [
      p(
        'content',
        'string',
        'required',
        'Текст всплывающей подсказки.',
        'Tooltip text content.',
        'string'
      ),
      p(
        'position',
        "'top' | 'top-left' | 'top-right' | 'bottom' | 'bottom-left' | 'bottom-right' | 'left' | 'right'",
        "'top'",
        'Все 8 позиций UIkit с автоматическим удержанием в границах окна.',
        'All 8 UIkit placements with automatic viewport collision clamping.',
        'SwkTooltipPosition'
      ),
      p(
        'delay',
        'number',
        '0',
        'Задержка перед показом подсказки в миллисекундах.',
        'Show delay in milliseconds.',
        'int'
      ),
      p(
        'variant',
        "'default' | 'primary' | 'danger'",
        "'default'",
        'Цветовое выделение подсказки.',
        'Tooltip color accent variant.',
        'SwkTooltipVariant'
      ),
    ],
  },

  // === MEDIA & GRAPHICS ===
  background: {
    properties: [
      p(
        'variant',
        "'default' | 'muted' | 'primary' | 'secondary' | 'grid'",
        "'grid'",
        'Фоновая заливка или техническая сетка чертежа.',
        'Surface fill or technical blueprint grid pattern.',
        'SwkBackgroundVariant'
      ),
    ],
  },
  cover: {
    properties: [
      p(
        'height',
        'number',
        '180',
        'Высота медиа-контейнера в пикселях.',
        'Media container height in pixels.',
        'float'
      ),
      p(
        'overlay',
        'ReactNode?',
        'undefined',
        'Контент, накладываемый поверх медиа.',
        'Content layered on top of the media.',
        'RenderFragment? Overlay'
      ),
    ],
  },
  icon: {
    properties: [
      p(
        'name',
        'SwkIconName',
        'required',
        'Имя рубленой иконки Google Material Symbols Sharp.',
        'Name of a sharp Google Material Symbols Sharp icon.',
        'string'
      ),
      p(
        'size',
        'number',
        '16',
        'Размер иконки в пикселях.',
        'Icon size in pixels.',
        'float'
      ),
      p(
        'filled',
        'boolean',
        'false',
        'Переключает контурный (0) и залитый (1) глиф Material Sharp.',
        'Toggles between outlined (0) and filled (1) Material Sharp glyphs.',
        'bool'
      ),
      p(
        'weight',
        '300 | 400 | 500 | 600',
        '400',
        'Толщина штриха иконки.',
        'Icon stroke weight.',
        'int'
      ),
    ],
  },
  image: {
    properties: [
      p(
        'src',
        'string?',
        'undefined',
        'URL изображения (при ошибке рендерится fallback-рамка).',
        'Image source URL (renders a fallback frame on error).',
        'string?'
      ),
      p(
        'alt',
        'string',
        'required',
        'Альтернативное описание и подпись fallback.',
        'Alternative text and fallback frame label.',
        'string'
      ),
      p(
        'aspect',
        "'16-9' | '4-3' | '1-1'",
        "'16-9'",
        'Пропорции рамки изображения.',
        'Image frame aspect ratio.',
        'SwkAspectRatio'
      ),
      p(
        'fit',
        "'cover' | 'contain'",
        "'cover'",
        'Режим масштабирования изображения.',
        'Image object-fit scaling mode.',
        'SwkObjectFit'
      ),
      p(
        'caption',
        'string?',
        'undefined',
        'Подпись под изображением.',
        'Caption displayed below the image.',
        'string?'
      ),
    ],
  },
  marker: {
    properties: [
      p(
        'xPercent',
        'number',
        'required',
        'Координата X в процентах (0-100).',
        'Horizontal X coordinate in percent (0-100).',
        'float'
      ),
      p(
        'yPercent',
        'number',
        'required',
        'Координата Y в процентах (0-100).',
        'Vertical Y coordinate in percent (0-100).',
        'float'
      ),
      p(
        'label',
        'string',
        'required',
        'Подпись точки на карте.',
        'Map pin tooltip or label.',
        'string'
      ),
      p(
        'active',
        'boolean',
        'false',
        'Выделяет активную точку цветом Highlight.',
        'Emphasizes the active marker using the Highlight token.',
        'bool'
      ),
    ],
    events: [
      ev(
        'onClick',
        '() => void',
        'Клик по маркеру на схеме.',
        'Fired when clicking a schematic marker.',
        'Action? OnSelect'
      ),
    ],
  },
  slider: {
    properties: [
      p(
        'items',
        'SliderCard[]',
        '[]',
        'Карточки горизонтальной карусели.',
        'Cards rendered inside the horizontal carousel.',
        'List<SwkSliderCard>'
      ),
    ],
  },
  slideshow: {
    properties: [
      p(
        'slides',
        'SlideshowSlide[]',
        '[]',
        'Слайды с заголовком, описанием, иконкой и тоном.',
        'Slides with title, description, icon, and surface tone.',
        'List<SwkSlideshowSlide>'
      ),
      p(
        'autoplay',
        'boolean',
        'false',
        'Автоматическое перелистывание каждые 3.2 сек.',
        'Automatically advances slides every 3.2 seconds.',
        'bool'
      ),
    ],
  },
  svg: {
    properties: [
      p(
        'viewBox',
        'string',
        "'0 0 24 24'",
        'Координатная сетка SVG.',
        'SVG viewBox coordinate space.',
        'string'
      ),
      p(
        'width',
        'number',
        '24',
        'Ширина вектора в px.',
        'Vector width in pixels.',
        'float'
      ),
      p(
        'height',
        'number',
        '24',
        'Высота вектора в px.',
        'Vector height in pixels.',
        'float'
      ),
      p(
        'color',
        'string',
        "'currentColor'",
        'Цвет обводки, наследуемый от токенов.',
        'Stroke/fill color inherited from design tokens.',
        'Color'
      ),
    ],
  },
  video: {
    properties: [
      p(
        'src',
        'string?',
        'undefined',
        'Источник MP4/WebM (без src работает интерактивная HUD-камера).',
        'MP4/WebM media source (renders an interactive HUD feed when omitted).',
        'string?'
      ),
      p(
        'title',
        'string',
        "'CAM-04 · ENGINEERING DECK'",
        'Подпись камеры в верхнем HUD.',
        'Camera title in the top HUD strip.',
        'string'
      ),
      p(
        'autoplayMode',
        "'always' | 'inview' | 'hover' | 'manual'",
        "'always'",
        'Режим автовоспроизведения UIkit (всегда, в зоне видимости, по наведению, вручную).',
        'UIkit autoplay strategy (always, in-view, on hover, or manual).',
        'SwkVideoAutoplay'
      ),
      p(
        'restartOnPause',
        'boolean',
        'false',
        'Сбрасывает позицию воспроизведения в 00:00 при паузе.',
        'Resets playback position to 00:00 when paused.',
        'bool'
      ),
      p(
        'muted',
        'boolean',
        'true',
        'Начальное состояние звука.',
        'Initial muted audio state.',
        'bool'
      ),
    ],
  },

  // === UTILITIES & MOTION ===
  animation: {
    properties: [
      p(
        'type',
        "'spring-pop' | 'fade' | 'scale-up' | 'scale-down' | 'slide-top' | 'slide-bottom' | 'slide-left' | 'slide-right' | 'shake'",
        "'spring-pop'",
        'Пресет анимации на базе пружин Material Design 3 Expressive (разделение Spatial/Effects).',
        'Animation preset built on Material Design 3 Expressive springs (Spatial/Effects split).',
        'SwkAnimationType'
      ),
      p(
        'speed',
        "'fast' | 'default' | 'slow'",
        "'default'",
        'Скорость пружины M3 Expressive (fast 350/150ms, default 500/200ms, slow 650/300ms).',
        'M3 Expressive spring speed (fast 350/150ms, default 500/200ms, slow 650/300ms).',
        'SwkMotionSpeed'
      ),
      p(
        'playKey',
        'number',
        '0',
        'Счётчик для повторного перезапуска анимации.',
        'Counter key incremented to replay the animation.',
        'int'
      ),
    ],
    tokens: [
      {
        token: '--swk-motion-spatial-{fast|default|slow}-{curve|duration}',
        purpose: {
          ru: 'Spatial-пружины M3 Expressive (damping 0.6/0.8, overshoot на transform)',
          en: 'M3 Expressive Spatial springs (damping 0.6/0.8, overshoot on transform)',
        },
      },
      {
        token: '--swk-motion-effects-{fast|default|slow}-{curve|duration}',
        purpose: {
          ru: 'Effects-пружины M3 Expressive (damping 1.0, без overshoot на opacity/color)',
          en: 'M3 Expressive Effects springs (damping 1.0, no overshoot on opacity/color)',
        },
      },
    ],
  },
  inverse: {
    properties: [
      p(
        'mode',
        "'light' | 'dark'",
        "'light'",
        'Целевая контрастная тема вложенной области.',
        'Target inverted contrast theme for the nested region.',
        'SwkThemeMode'
      ),
    ],
  },
  parallax: {
    properties: [
      p(
        'title',
        'string',
        "'SECTOR 07 · ORBITAL ARRAY'",
        'Заголовок параллакс-сцены.',
        'Parallax scene heading.',
        'string'
      ),
      p(
        'subtitle',
        'string',
        "'Scroll this container...'",
        'Подзаголовок сцены.',
        'Parallax scene subtitle.',
        'string'
      ),
    ],
  },
  print: {
    properties: [
      p(
        'mode',
        "'screen-only' | 'print-only'",
        "'screen-only'",
        'Показывает блок только на экране или только при печати.',
        'Displays content only on screen or only in print output.',
        'SwkPrintMode'
      ),
      p(
        'simulatePrint',
        'boolean',
        'false',
        'Локальная симуляция режима @media print в браузере.',
        'Locally simulates @media print visibility inside the browser.',
        'bool'
      ),
    ],
  },
  scroll: {
    properties: [
      p(
        'targetId',
        'string',
        'required',
        'ID якорного элемента для плавного скролла.',
        'Target anchor element ID for smooth scrolling.',
        'string'
      ),
      p(
        'label',
        'string',
        'required',
        'Текст кнопки перехода.',
        'Label text for the scroll trigger button.',
        'string'
      ),
    ],
  },
  scrollspy: {
    properties: [
      p(
        'sections',
        '{ id: string; title: string; body: string }[]',
        '[]',
        'Отслеживаемые секции с индикацией через IntersectionObserver.',
        'Observed sections tracked via IntersectionObserver.',
        'List<SwkSpySection>'
      ),
    ],
  },
  transition: {
    properties: [
      p(
        'effect',
        "'fade' | 'scale-up' | 'slide-bottom' | 'slide-top'",
        "'slide-bottom'",
        'Эффект появления оверлея при наведении.',
        'Overlay reveal transition triggered on hover.',
        'SwkTransitionEffect'
      ),
      p(
        'overlay',
        'ReactNode',
        'required',
        'Слой контента, раскрываемый по hover.',
        'Overlay content revealed on pointer hover.',
        'RenderFragment Overlay'
      ),
    ],
  },
  utility: {
    properties: [
      p(
        'bordered',
        'boolean',
        'true',
        'Тонкая 1px граница --swk-border-default.',
        'Adds a crisp 1px --swk-border-default outline.',
        'bool'
      ),
      p(
        'elevated',
        'boolean',
        'false',
        'Поверхность elevated и внешняя тень.',
        'Applies the elevated surface and outer shadow.',
        'bool'
      ),
      p(
        'scrollable',
        'boolean',
        'false',
        'Ограничение высоты с вертикальной прокруткой.',
        'Constrains height with vertical scrolling.',
        'bool'
      ),
    ],
  },
  visibility: {
    properties: [
      p(
        'mode',
        "'visible' | 'hidden' | 'hover-reveal'",
        "'visible'",
        'Управление отображением или проявлением по наведению.',
        'Controls visibility state or reveals content on hover.',
        'SwkVisibilityMode'
      ),
    ],
  },
};

const DEFAULT_STATES: LocalizedStateSpec[] = [
  {
    name: 'default',
    trigger: { ru: 'Базовое отображение', en: 'Default display' },
    cssHook: '.swk-*',
    description: {
      ru: 'Спокойное состояние с 1px контуром SS14.',
      en: 'Resting state with a crisp 1px SS14 outline.',
    },
  },
  {
    name: 'hover',
    trigger: { ru: 'Наведение курсора', en: 'Pointer hover' },
    cssHook: ':hover',
    description: {
      ru: 'Мягкая подсветка границы и поверхности.',
      en: 'Subtle highlight on the border and surface.',
    },
  },
  {
    name: 'focus',
    trigger: { ru: 'Фокус ввода', en: 'Input focus' },
    cssHook: ':focus-visible',
    description: {
      ru: 'Тонкая рамка --swk-focus-border и мягкий ореол --swk-focus-halo.',
      en: 'Thin --swk-focus-border outline and soft --swk-focus-halo glow.',
    },
  },
  {
    name: 'active',
    trigger: { ru: 'Выбрано / нажато', en: 'Selected / pressed' },
    cssHook: '.is-active / :active',
    description: {
      ru: 'Подчёркнутое активное состояние.',
      en: 'Emphasized active state.',
    },
  },
];

const DEFAULT_PROPS: LocalizedPropSpec[] = [
  p(
    'children',
    'ReactNode',
    '-',
    'Вложенное содержимое компонента.',
    'Nested content rendered inside the component.',
    'RenderFragment? ChildContent'
  ),
  p(
    'className',
    'string?',
    'undefined',
    'Дополнительные SCSS-классы модификации.',
    'Additional SCSS modifier classes.',
    'string? Class'
  ),
];

function resolveProps(props: LocalizedPropSpec[], locale: SwkLocale): PropSpec[] {
  return props.map((prop) => ({
    ...prop,
    type: pickLocaleText(prop.type, locale),
    description: pickLocaleText(prop.description, locale),
  }));
}

function resolveEvents(events: LocalizedEventSpec[], locale: SwkLocale): EventSpec[] {
  return events.map((event) => ({
    ...event,
    description: pickLocaleText(event.description, locale),
  }));
}

function resolveStates(states: LocalizedStateSpec[], locale: SwkLocale): StateSpec[] {
  return states.map((state) => ({
    ...state,
    trigger: pickLocaleText(state.trigger, locale),
    description: pickLocaleText(state.description, locale),
  }));
}

function resolveVariants(variants: LocalizedVariantSpec[], locale: SwkLocale): VariantSpec[] {
  return variants.map((variant) => ({
    ...variant,
    intent: pickLocaleText(variant.intent, locale),
    description: pickLocaleText(variant.description, locale),
  }));
}

function resolveTokens(tokens: LocalizedTokenUsageSpec[], locale: SwkLocale): TokenUsageSpec[] {
  return tokens.map((token) => ({
    ...token,
    purpose: pickLocaleText(token.purpose, locale),
  }));
}

export function getComponentSpec(id: string, locale: SwkLocale = 'ru'): ComponentSpec {
  if (id === 'button') return getButtonSpec(locale);

  const t = (ru: string, en: string): string => pickLocaleText({ ru, en }, locale);
  const catalogItem = COMPONENT_CATALOG.find((c) => c.id === id) ?? COMPONENT_CATALOG[0];
  const override = COMPONENT_META_OVERRIDES[id];
  const pascal = toPascal(catalogItem.id);
  const razorName = `Swk${pascal}`;

  const defaultEvents: LocalizedEventSpec[] = [
    ev(
      'interaction',
      'component-specific callback',
      'Событие пользовательского взаимодействия передаётся через чистый колбэк без привязки к DOM.',
      'User interaction event delivered through a plain callback decoupled from browser DOM APIs.',
      'Action? OnChange / OnClick'
    ),
  ];

  const defaultVariants: LocalizedVariantSpec[] = [
    {
      name: 'default',
      intent: { ru: 'Базовый стиль SS14', en: 'Base SS14 style' },
      description: {
        ru: 'Стандартная поверхность --swk-bg-surface с 1px рамкой.',
        en: 'Standard --swk-bg-surface background with a 1px border.',
      },
    },
    {
      name: 'primary',
      intent: { ru: 'Акцент SS14 Navy', en: 'SS14 Navy accent' },
      description: {
        ru: 'Выделение ключевого блока или элемента.',
        en: 'Highlights a key block or element.',
      },
    },
    {
      name: 'secondary',
      intent: { ru: 'Вторичный SS14 Cyan-Slate', en: 'Secondary SS14 Cyan-Slate' },
      description: {
        ru: 'Дополнительный акцентный тон.',
        en: 'Complementary accent tone.',
      },
    },
  ];

  const defaultLayoutRules: SwkLocalizedText[] = [
    {
      ru: 'Компоновка построена на Flexbox (совместимо с Yoga в S&box Panel).',
      en: 'Layout is built on Flexbox (compatible with Yoga in S&box Panel).',
    },
    {
      ru: 'Все отступы, цвета и рамки берутся исключительно из токенов --swk-*.',
      en: 'All spacing, colors, and borders come exclusively from --swk-* tokens.',
    },
    {
      ru: 'Не используется box-shadow: inset и CSS-wide ключевые слова в transition/box-shadow.',
      en: 'Avoids box-shadow: inset and CSS-wide keywords in transition/box-shadow.',
    },
  ];

  const defaultTokens: LocalizedTokenUsageSpec[] = [
    {
      token: '--swk-bg-surface / --swk-bg-elevated',
      purpose: { ru: 'Поверхности компонента', en: 'Component surfaces' },
    },
    {
      token: '--swk-border-default / --swk-border-strong',
      purpose: { ru: 'Тонкие 1px границы', en: 'Crisp 1px borders' },
    },
    {
      token: '--swk-focus-border / --swk-focus-halo',
      purpose: { ru: 'Аккуратный контур фокуса', en: 'Refined focus outline' },
    },
    {
      token: '--swk-text-primary / --swk-text-secondary',
      purpose: { ru: 'Типографика', en: 'Typography' },
    },
  ];

  return {
    id: catalogItem.id,
    name: catalogItem.name,
    category: catalogItem.category,
    status: 'stable',
    purpose: getCatalogSummary(catalogItem, locale),
    uikitReference: catalogItem.uikitUrl,
    references: {
      tgui: t(
        'Высокая плотность, чёткий 1px контур и компактная типографика TGUI',
        'High density, crisp 1px border, and compact TGUI typography'
      ),
      ss14: t(
        'Цветовая палитра SS14 Nanotrasen и семантические статусы Palettes.cs',
        'SS14 Nanotrasen color palette and semantic statuses from Palettes.cs'
      ),
      uikit: catalogItem.uikitUrl,
    },
    properties: resolveProps(override?.properties ?? DEFAULT_PROPS, locale),
    events: resolveEvents(override?.events ?? defaultEvents, locale),
    states: resolveStates(override?.states ?? DEFAULT_STATES, locale),
    variants: resolveVariants(override?.variants ?? defaultVariants, locale),
    sizes: [
      {
        name: 'small',
        height: '24-26px',
        paddingX: '8-10px',
        fontSize: '12px',
        iconSize: '15px',
        description: t('Плотный терминальный масштаб.', 'Compact terminal scale.'),
      },
      {
        name: 'medium',
        height: '30-34px',
        paddingX: '12-14px',
        fontSize: '13px',
        iconSize: '16px',
        description: t('Стандартный рабочий масштаб.', 'Standard working scale.'),
      },
      {
        name: 'large',
        height: '38-42px',
        paddingX: '16-20px',
        fontSize: '14px',
        iconSize: '18px',
        description: t('Крупный акцентный масштаб.', 'Large prominent scale.'),
      },
    ],
    layoutRules: (override?.layoutRules ?? defaultLayoutRules).map((rule) =>
      pickLocaleText(rule, locale)
    ),
    tokens: resolveTokens(override?.tokens ?? defaultTokens, locale),
    usageExamples: [],
    sbox: {
      razorClassName: razorName,
      basePanel: 'Panel (Sandbox.UI Razor Component)',
      stylesheetFile: `${razorName}.razor.scss`,
      layoutNotes: [
        t(
          `Контейнер .swk-${catalogItem.id} опирается на display: flex и токен-отступы, что переносится в S&box Yoga без переписывания раскладки.`,
          `The .swk-${catalogItem.id} container relies on display: flex and token spacing, porting to S&box Yoga without rewriting the layout.`
        ),
      ],
      stylingNotes: [
        t(
          'Используются только совместимые с S&box свойства (border, background-color, flex, gap, transform, transition, внешние box-shadow, border-shape: polygon).',
          'Uses only S&box-compatible properties (border, background-color, flex, gap, transform, transition, outer box-shadow, border-shape: polygon).'
        ),
        t(
          'Состояния выражены через :hover/:active/:focus и явные классы .is-active / .is-disabled.',
          'States are expressed via :hover/:active/:focus and explicit .is-active / .is-disabled classes.'
        ),
      ],
      compatibilityNotes: [
        t(
          'Совместим со ScreenPanel и WorldPanel; логика состояния отделена от браузерных DOM API.',
          'Compatible with ScreenPanel and WorldPanel; state logic is decoupled from browser DOM APIs.'
        ),
      ],
      pseudocodeRazor: `@namespace SpaceWebKit.UI
@inherits Panel

<root class="swk-${catalogItem.id}">
    @ChildContent
</root>

@code {
    public RenderFragment? ChildContent { get; set; }
}`,
    },
  };
}
