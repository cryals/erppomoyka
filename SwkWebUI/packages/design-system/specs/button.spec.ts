import { pickLocaleText, type SwkLocale } from '../tokens/locale';
import type { ComponentSpec } from './types';

export function getButtonSpec(locale: SwkLocale = 'ru'): ComponentSpec {
  const t = (ru: string, en: string): string => pickLocaleText({ ru, en }, locale);

  return {
    id: 'button',
    name: 'Button',
    category: 'actions',
    status: 'stable',
    purpose: t(
      'Базовый интерактивный элемент SPACE-WEB-KIT в стиле SS14 + TGUI: плотные пропорции, тонкая 1px обводка по всему периметру (включая 45° фаски SS14), рубленые иконки Google Material Symbols Sharp и переработанный аккуратный фокус.',
      'Core SPACE-WEB-KIT interactive control in the SS14 + TGUI style: dense proportions, a crisp 1px outline around the entire perimeter (including 45° SS14 chamfers), Google Material Symbols Sharp icons, and a refined focus ring.'
    ),
    uikitReference: 'https://getuikit.com/docs/button',
    references: {
      tgui: t(
        'TGstation TGUI (компактные высоты 24/30/38px, быстрый 70ms отклик, selected/fluid/icon)',
        'TGstation TGUI (compact 24/30/38px heights, fast 70ms response, selected/fluid/icon)'
      ),
      ss14: t(
        'Space Station 14 (палитра NanotrasenStylesheet, 45° фаски button.svg, стыковка групп OpenRight/OpenBoth/OpenLeft)',
        'Space Station 14 (NanotrasenStylesheet palette, 45° button.svg chamfers, OpenRight/OpenBoth/OpenLeft group joining)'
      ),
      uikit: t(
        'https://getuikit.com/docs/button (варианты, размеры, fullWidth, button-group, иконки)',
        'https://getuikit.com/docs/button (variants, sizes, fullWidth, button-group, icons)'
      ),
    },
    properties: [
      {
        name: 'variant',
        type: "'primary' | 'secondary' | 'default' | 'danger' | 'ghost' | 'link'",
        defaultValue: "'default'",
        description: t(
          'Семантический вариант оформления из палитры SS14.',
          'Semantic visual style from the SS14 palette.'
        ),
        sboxParamType: 'SwkButtonVariant',
      },
      {
        name: 'size',
        type: "'small' | 'medium' | 'large'",
        defaultValue: "'medium'",
        description: t(
          'Размер контрола (24px / 30px / 38px) и масштаб иконки.',
          'Control size (24px / 30px / 38px) and icon scale.'
        ),
        sboxParamType: 'SwkControlSize',
      },
      {
        name: 'disabled',
        type: 'boolean',
        defaultValue: 'false',
        description: t(
          'Блокирует взаимодействие и переводит контрол в приглушённое состояние.',
          'Disables interaction and switches the control to a muted state.'
        ),
        sboxParamType: 'bool',
      },
      {
        name: 'loading',
        type: 'boolean',
        defaultValue: 'false',
        description: t(
          'Отображает спиннер и временно блокирует повторный клик.',
          'Displays a spinner and temporarily blocks repeated clicks.'
        ),
        sboxParamType: 'bool',
      },
      {
        name: 'icon',
        type: 'SwkIconName | undefined',
        defaultValue: 'undefined',
        description: t(
          'Имя рубленой иконки Google Material Symbols Sharp.',
          'Name of a sharp Google Material Symbols Sharp icon.'
        ),
        sboxParamType: 'string?',
      },
      {
        name: 'iconPosition',
        type: "'left' | 'right'",
        defaultValue: "'left'",
        description: t(
          'Положение иконки относительно подписи.',
          'Icon placement relative to the label.'
        ),
        sboxParamType: 'SwkIconPosition',
      },
      {
        name: 'fullWidth',
        type: 'boolean',
        defaultValue: 'false',
        description: t(
          'Растягивает кнопку на 100% ширины контейнера.',
          'Stretches the button to 100% of the container width.'
        ),
        sboxParamType: 'bool',
      },
      {
        name: 'selected',
        type: 'boolean',
        defaultValue: 'false',
        description: t(
          'Фиксирует активное состояние (SS14 Positive Green).',
          'Locks the active toggled state (SS14 Positive Green).'
        ),
        sboxParamType: 'bool',
      },
      {
        name: 'square',
        type: 'boolean',
        defaultValue: 'false',
        description: t(
          'Отключает 45° фаски для конкретной кнопки (строгие 2px углы TGUI).',
          'Disables 45° chamfers for this button (strict 2px TGUI corners).'
        ),
        sboxParamType: 'bool',
      },
    ],
    events: [
      {
        name: 'click',
        payload: '(event: MouseEvent) => void',
        description: t(
          'Вызывается при активации, если disabled === false и loading === false.',
          'Fired on activation when disabled === false and loading === false.'
        ),
        sboxCallback: 'Action? OnClick',
      },
    ],
    states: [
      {
        name: 'default',
        trigger: t('Покой', 'Resting'),
        cssHook: '.swk-btn',
        description: t('Базовый вид с тонкой 1px обводкой.', 'Default appearance with a crisp 1px outline.'),
      },
      {
        name: 'hover',
        trigger: t('Наведение', 'Hover'),
        cssHook: ':hover / .swk-is-hovered',
        description: t('Подсветка заливки и 1px контура.', 'Highlights both surface fill and 1px outline.'),
      },
      {
        name: 'active',
        trigger: t('Нажатие', 'Pressed'),
        cssHook: ':active / .swk-is-active',
        description: t('Затемнение поверхности и сдвиг 1px.', 'Darkens the surface and shifts by 1px.'),
      },
      {
        name: 'focus',
        trigger: t('Клавиатурный фокус', 'Keyboard focus'),
        cssHook: ':focus-visible / .swk-is-focused',
        description: t(
          'Подсветка тонкой рамки --swk-focus-border + мягкий плотный ореол без грубой отступающей рамки.',
          'Highlights the thin --swk-focus-border edge with a soft tight halo and no bulky offset ring.'
        ),
      },
      {
        name: 'disabled',
        trigger: 'disabled = true',
        cssHook: ':disabled / .swk-is-disabled',
        description: t('Приглушённая палитра, клик заблокирован.', 'Muted palette with click interaction blocked.'),
      },
      {
        name: 'loading',
        trigger: 'loading = true',
        cssHook: '.swk-is-loading',
        description: t('Встроенный спиннер, повторный клик заблокирован.', 'Inline spinner active while repeated clicks are blocked.'),
      },
      {
        name: 'selected',
        trigger: 'selected = true',
        cssHook: '.swk-is-selected',
        description: t('Выбранный toggle-режим в SS14 Green.', 'Selected toggle state styled in SS14 Green.'),
      },
    ],
    variants: [
      {
        name: 'primary',
        intent: t('Главное действие (SS14 Navy)', 'Primary action (SS14 Navy)'),
        description: t('Основная операция панели или формы.', 'Main operation of a panel or form.'),
      },
      {
        name: 'secondary',
        intent: t('Вторичное действие (SS14 Cyan-Slate)', 'Secondary action (SS14 Cyan-Slate)'),
        description: t('Альтернативное заметное действие.', 'Alternative prominent action.'),
      },
      {
        name: 'default',
        intent: t('Стандартное действие (SS14 Slate)', 'Standard action (SS14 Slate)'),
        description: t('Рабочая кнопка для инструментов и консолей.', 'Everyday control for tools and consoles.'),
      },
      {
        name: 'danger',
        intent: t('Опасное действие (SS14 Red)', 'Destructive action (SS14 Red)'),
        description: t('Удаление, сброс, аварийная блокировка.', 'Deletion, reset, or emergency lockdown.'),
      },
      {
        name: 'ghost',
        intent: t('Низкоприоритетное действие', 'Low-emphasis action'),
        description: t('Прозрачная в покое, тонкая 1px рамка при наведении.', 'Transparent at rest with a thin 1px border on hover.'),
      },
      {
        name: 'link',
        intent: t('Текстовая ссылка', 'Text link'),
        description: t('Без подложки, с подчёркиванием при наведении и фокусе.', 'No surface fill, underlined on hover and focus.'),
      },
    ],
    sizes: [
      {
        name: 'small',
        height: '24px',
        paddingX: '9px',
        fontSize: '11px',
        iconSize: '15px',
        description: t('Компактные таблицы, тулбары, плотные терминалы.', 'Compact tables, toolbars, and dense terminals.'),
      },
      {
        name: 'medium',
        height: '30px',
        paddingX: '13px',
        fontSize: '13px',
        iconSize: '17px',
        description: t('Базовый размер по умолчанию.', 'Default standard control size.'),
      },
      {
        name: 'large',
        height: '38px',
        paddingX: '18px',
        fontSize: '14px',
        iconSize: '19px',
        description: t('Крупные диалоги и главные действия.', 'Large dialogs and primary call-to-action buttons.'),
      },
    ],
    layoutRules: [
      t(
        'Внутренняя компоновка строго на Flexbox (inline-flex, align-items: center, justify-content: center).',
        'Internal layout strictly uses Flexbox (inline-flex, align-items: center, justify-content: center).'
      ),
      t(
        'Точная 1px обводка по всему 6-гранному периметру включая 45° фаски (в браузере - 2-слойный polygon; в S&box - нативный border-shape: polygon + border: 1px solid).',
        'Exact 1px outline around the full 6-sided perimeter including 45° chamfers (two-layer polygon in the browser; native border-shape: polygon + border: 1px solid in S&box).'
      ),
      t(
        'ButtonGroup использует стыковку SS14 OpenRight / OpenBoth / OpenLeft с единой 1px перегородкой.',
        'ButtonGroup uses SS14 OpenRight / OpenBoth / OpenLeft joining with a single shared 1px seam.'
      ),
    ],
    tokens: [
      {
        token: '--swk-primary / --swk-primary-border',
        purpose: t('Заливка и тонкий 1px контур primary', 'Primary surface fill and crisp 1px outline'),
      },
      {
        token: '--swk-secondary / --swk-secondary-border',
        purpose: t('Заливка и контур secondary', 'Secondary surface fill and outline'),
      },
      {
        token: '--swk-default-bg / --swk-default-border',
        purpose: t('Поверхность и контур default', 'Default surface and border'),
      },
      {
        token: '--swk-danger / --swk-danger-border',
        purpose: t('Опасное действие danger', 'Destructive danger action'),
      },
      {
        token: '--swk-positive / --swk-positive-border',
        purpose: t('Активное состояние selected', 'Active selected state'),
      },
      {
        token: '--swk-focus-border / --swk-focus-halo',
        purpose: t('Подсветка рамки и мягкий ореол фокуса', 'Focus border highlight and soft halo'),
      },
    ],
    usageExamples: [
      {
        title: t('Варианты оформления', 'Variants'),
        code: `<Button variant="primary">Launch</Button>
<Button variant="secondary">Configure</Button>
<Button variant="default">Inspect</Button>
<Button variant="danger">Purge</Button>
<Button variant="ghost">Cancel</Button>
<Button variant="link">Logs</Button>`,
      },
      {
        title: t('Иконки Material Symbols Sharp и загрузка', 'Material Symbols Sharp Icons & Loading'),
        code: `<Button variant="primary" icon="power_settings_new">Activate Reactor</Button>
<Button variant="default" icon="arrow_forward" iconPosition="right">Next Sector</Button>
<Button variant="default" icon="settings" ariaLabel="Settings" />
<Button variant="primary" loading>Synchronizing...</Button>`,
      },
      {
        title: t('Сцепленная группа ButtonGroup (SS14)', 'SS14 Joined ButtonGroup'),
        code: `<ButtonGroup>
  <Button variant="default" icon="shield">Safe</Button>
  <Button variant="default" icon="bolt" selected>Override</Button>
  <Button variant="danger" icon="warning">Lockdown</Button>
</ButtonGroup>`,
      },
    ],
    sbox: {
      razorClassName: 'SwkButton',
      basePanel: 'Panel (Sandbox.UI Razor Component)',
      stylesheetFile: 'SwkButton.razor.scss',
      layoutNotes: [
        t(
          'Flexbox-раскладка переносится 1:1 в Yoga-движок S&box Panel.',
          'Flexbox layout maps 1:1 to the S&box Panel Yoga engine.'
        ),
        t(
          'Иконки Material Symbols Sharp подключаются как .ttf/.woff2 шрифт или SVG/texture-атлас в ресурсах проекта.',
          'Material Symbols Sharp icons are loaded as a .ttf/.woff2 font or SVG/texture atlas in project resources.'
        ),
      ],
      stylingNotes: [
        t(
          'В S&box двухслойный clip-path упрощается до нативного border-shape: polygon(...) + border: 1px solid var(--_btn-border).',
          'In S&box, the two-layer clip-path simplifies to native border-shape: polygon(...) + border: 1px solid var(--_btn-border).'
        ),
        t(
          'Фокус использует :focus с border-color: var(--swk-focus-border) и filter: drop-shadow(0 0 3px var(--swk-focus-halo)).',
          'Focus uses :focus with border-color: var(--swk-focus-border) and filter: drop-shadow(0 0 3px var(--swk-focus-halo)).'
        ),
        t(
          'Нигде не используется box-shadow: inset.',
          'Never uses box-shadow: inset.'
        ),
      ],
      compatibilityNotes: [
        t(
          'Работает одинаково в ScreenPanel (HUD/меню) и WorldPanel (терминалы в 3D-мире).',
          'Works identically in ScreenPanel (HUD/menus) and WorldPanel (in-world 3D terminals).'
        ),
      ],
      pseudocodeRazor: `@namespace SpaceWebKit.UI
@inherits Panel

<root class="@BuildClasses()" onclick="@HandleClick">
    @if (Loading)
    {
        <span class="swk-btn__spinner" />
    }
    else if (!string.IsNullOrEmpty(Icon) && IconPosition == SwkIconPosition.Left)
    {
        <SwkIcon Name="@Icon" class="swk-btn__icon" />
    }

    @if (ChildContent is not null)
    {
        <span class="swk-btn__label">@ChildContent</span>
    }

    @if (!Loading && !string.IsNullOrEmpty(Icon) && IconPosition == SwkIconPosition.Right)
    {
        <SwkIcon Name="@Icon" class="swk-btn__icon" />
    }
</root>`,
    },
  };
}

export const BUTTON_SPEC: ComponentSpec = getButtonSpec('ru');
