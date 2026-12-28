import {
  useEffect,
  useId,
  useRef,
  useState,
  type KeyboardEvent as ReactKeyboardEvent,
  type ReactNode,
} from 'react';
import { Icon, type SwkIconName } from '../icons';
import {
  getStaggerStyle,
  useCollapsible,
  useNavigationDirection,
  usePresence,
  useSlidingIndicator,
} from '../motion';

// 1. Breadcrumb
export interface BreadcrumbItem {
  id: string;
  label: string;
  icon?: SwkIconName;
  disabled?: boolean;
}

export interface BreadcrumbProps {
  items: BreadcrumbItem[];
  separator?: 'chevron' | 'slash';
  onSelect?: (id: string) => void;
  className?: string;
}

export function Breadcrumb({
  items,
  separator = 'chevron',
  onSelect,
  className,
}: BreadcrumbProps) {
  return (
    <nav aria-label="Breadcrumb" className={['swk-breadcrumb', className].filter(Boolean).join(' ')}>
      {items.map((item, idx) => {
        const isLast = idx === items.length - 1;
        return (
          <span key={item.id} className="swk-breadcrumb__item">
            {isLast || item.disabled ? (
              <span
                className={isLast ? 'is-current' : 'is-disabled'}
                aria-current={isLast ? 'page' : undefined}
              >
                {item.icon && <Icon name={item.icon} size={14} />}
                <span>{item.label}</span>
              </span>
            ) : (
              <button
                type="button"
                className="swk-breadcrumb__link"
                onClick={() => onSelect?.(item.id)}
              >
                {item.icon && <Icon name={item.icon} size={14} />}
                <span>{item.label}</span>
              </button>
            )}
            {!isLast &&
              (separator === 'slash' ? (
                <span className="swk-breadcrumb__sep" aria-hidden="true">/</span>
              ) : (
                <Icon name="chevron_right" size={14} className="swk-breadcrumb__sep" />
              ))}
          </span>
        );
      })}
    </nav>
  );
}

// Internal Yoga-compatible collapsible submenu for Nav
function NavSubmenu({
  open,
  items,
  activeId,
  onSelect,
}: {
  open: boolean;
  items: { id: string; label: string; icon?: SwkIconName; disabled?: boolean }[];
  activeId?: string;
  onSelect?: (id: string) => void;
}) {
  const collapse = useCollapsible(open);
  if (!collapse.mounted) return null;

  return (
    <div
      ref={collapse.containerRef}
      style={collapse.style}
      className={['swk-nav__sub-collapse', collapse.isExiting && 'swk-is-exiting']
        .filter(Boolean)
        .join(' ')}
    >
      <ul className="swk-nav__sub">
        {items.map((sub, idx) => (
          <li key={sub.id} style={getStaggerStyle(idx)} className="swk-nav__sub-item">
            <button
              type="button"
              disabled={sub.disabled}
              className={['swk-nav__sub-btn', activeId === sub.id && 'is-active']
                .filter(Boolean)
                .join(' ')}
              onClick={() => onSelect?.(sub.id)}
            >
              {sub.icon && <Icon name={sub.icon} size={14} />}
              <span>{sub.label}</span>
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

// 2. Nav (UIkit Default / Primary / Secondary + Subtitle + Divider + Center + M3E Accordion Submenus)
export interface NavItem {
  id: string;
  label?: string;
  subtitle?: string;
  icon?: SwkIconName;
  badge?: string | number;
  type?: 'item' | 'header' | 'divider';
  disabled?: boolean;
  children?: { id: string; label: string; icon?: SwkIconName; disabled?: boolean }[];
}

export interface NavProps {
  items: NavItem[];
  activeId?: string;
  variant?: 'default' | 'primary' | 'secondary';
  size?: 'default' | 'medium' | 'large';
  divider?: boolean;
  center?: boolean;
  multiple?: boolean;
  parentIcon?: boolean;
  onSelect?: (id: string) => void;
  className?: string;
}

export function Nav({
  items,
  activeId,
  variant = 'default',
  size = 'default',
  divider = false,
  center = false,
  multiple = true,
  parentIcon = true,
  onSelect,
  className,
}: NavProps) {
  const [expanded, setExpanded] = useState<string[]>(() => {
    const firstParent = items.find((i) => i.children?.length);
    return firstParent ? [firstParent.id] : [];
  });

  const toggleGroup = (id: string) => {
    setExpanded((prev) => {
      const isOpen = prev.includes(id);
      if (multiple) {
        return isOpen ? prev.filter((x) => x !== id) : [...prev, id];
      }
      return isOpen ? [] : [id];
    });
  };

  return (
    <ul
      className={[
        'swk-nav',
        `swk-nav--${variant}`,
        size !== 'default' && `swk-nav--${size}`,
        divider && 'swk-nav--divider',
        center && 'swk-nav--center',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item) => {
        if (item.type === 'divider') {
          return <li key={item.id} className="swk-nav__divider" role="separator" />;
        }
        if (item.type === 'header') {
          return (
            <li key={item.id} className="swk-nav__header">
              {item.label}
            </li>
          );
        }
        const hasChildren = Boolean(item.children?.length);
        const isOpen = expanded.includes(item.id);
        return (
          <li key={item.id} className={hasChildren ? 'is-parent' : undefined}>
            <button
              type="button"
              disabled={item.disabled}
              aria-expanded={hasChildren ? isOpen : undefined}
              className={['swk-nav__btn', activeId === item.id && 'is-active']
                .filter(Boolean)
                .join(' ')}
              onClick={() => (hasChildren ? toggleGroup(item.id) : onSelect?.(item.id))}
            >
              <span className="swk-nav__btn-left">
                {item.icon && <Icon name={item.icon} size={15} />}
                <span className="swk-nav__label-col">
                  <span>{item.label}</span>
                  {item.subtitle && <span className="swk-nav__subtitle">{item.subtitle}</span>}
                </span>
              </span>
              <span className="swk-nav__btn-right">
                {item.badge !== undefined && <span className="swk-nav__badge">{item.badge}</span>}
                {hasChildren && parentIcon && (
                  <Icon
                    name="expand_more"
                    size={15}
                    className={['swk-nav__chevron', isOpen && 'is-open'].filter(Boolean).join(' ')}
                  />
                )}
              </span>
            </button>
            {hasChildren && (
              <NavSubmenu
                open={isOpen}
                items={item.children!}
                activeId={activeId}
                onSelect={onSelect}
              />
            )}
          </li>
        );
      })}
    </ul>
  );
}

// Internal Navbar Dropdown with M3E enter/exit presence + item stagger
function NavbarDropdownPanel({
  open,
  items,
  onSelect,
}: {
  open: boolean;
  items: { id: string; label: string; icon?: SwkIconName; danger?: boolean }[];
  onSelect: (id: string) => void;
}) {
  const presence = usePresence(open, 'fast');
  if (!presence.mounted) return null;

  return (
    <div
      className={['swk-navbar__dropdown', presence.isExiting && 'swk-is-exiting']
        .filter(Boolean)
        .join(' ')}
      role="menu"
    >
      {items.map((sub, idx) => (
        <button
          key={sub.id}
          type="button"
          role="menuitem"
          style={getStaggerStyle(idx)}
          className={['swk-navbar__drop-item', sub.danger && 'is-danger']
            .filter(Boolean)
            .join(' ')}
          onClick={() => onSelect(sub.id)}
        >
          {sub.icon && <Icon name={sub.icon} size={15} />}
          <span>{sub.label}</span>
        </button>
      ))}
    </div>
  );
}

// 3. Navbar (Brand, Subtitle, Centered Brand, M3E Dropdown Menus)
export interface NavbarItem {
  id: string;
  label: string;
  subtitle?: string;
  icon?: SwkIconName;
  disabled?: boolean;
  dropdownItems?: { id: string; label: string; icon?: SwkIconName; danger?: boolean }[];
}

export interface NavbarProps {
  brand?: string;
  items: NavbarItem[];
  activeId?: string;
  variant?: 'default' | 'transparent' | 'primary';
  centeredBrand?: boolean;
  rightSlot?: ReactNode;
  onSelect?: (id: string) => void;
  className?: string;
}

export function Navbar({
  brand = 'NT-OS',
  items,
  activeId,
  variant = 'default',
  centeredBrand = false,
  rightSlot,
  onSelect,
  className,
}: NavbarProps) {
  const [openDropdown, setOpenDropdown] = useState<string | null>(null);
  const rootRef = useRef<HTMLElement>(null);

  useEffect(() => {
    if (!openDropdown) return;
    const onDocDown = (e: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        setOpenDropdown(null);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpenDropdown(null);
    };
    document.addEventListener('mousedown', onDocDown);
    window.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocDown);
      window.removeEventListener('keydown', onKey);
    };
  }, [openDropdown]);

  return (
    <header
      ref={rootRef}
      className={[
        'swk-navbar',
        `swk-navbar--${variant}`,
        centeredBrand && 'swk-navbar--centered-brand',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <div className="swk-navbar__left">
        {!centeredBrand && <span className="swk-navbar__brand">{brand}</span>}
        <nav className="swk-navbar__nav">
          {items.map((item) => {
            const hasDrop = Boolean(item.dropdownItems?.length);
            const isOpen = openDropdown === item.id;
            return (
              <div key={item.id} className="swk-navbar__slot">
                <button
                  type="button"
                  disabled={item.disabled}
                  aria-expanded={hasDrop ? isOpen : undefined}
                  className={[
                    'swk-navbar__item',
                    (activeId === item.id || isOpen) && 'is-active',
                  ]
                    .filter(Boolean)
                    .join(' ')}
                  onClick={() => {
                    if (hasDrop) {
                      setOpenDropdown(isOpen ? null : item.id);
                    } else {
                      setOpenDropdown(null);
                      onSelect?.(item.id);
                    }
                  }}
                >
                  {item.icon && <Icon name={item.icon} size={15} />}
                  <span className="swk-navbar__item-text">
                    <span>{item.label}</span>
                    {item.subtitle && <span className="swk-navbar__subtitle">{item.subtitle}</span>}
                  </span>
                  {hasDrop && (
                    <Icon
                      name="expand_more"
                      size={14}
                      className={['swk-navbar__caret', isOpen && 'is-open'].filter(Boolean).join(' ')}
                    />
                  )}
                </button>
                {hasDrop && (
                  <NavbarDropdownPanel
                    open={isOpen}
                    items={item.dropdownItems!}
                    onSelect={(subId) => {
                      onSelect?.(subId);
                      setOpenDropdown(null);
                    }}
                  />
                )}
              </div>
            );
          })}
        </nav>
      </div>
      {centeredBrand && <span className="swk-navbar__brand swk-navbar__brand--center">{brand}</span>}
      {rightSlot && <div className="swk-navbar__right">{rightSlot}</div>}
    </header>
  );
}

// 4. Subnav (Default, Divider, Pill with SS14 Chamfer / Square variability + M3E spring morph)
export interface SubnavProps {
  items: { id: string; label: string; icon?: SwkIconName; disabled?: boolean }[];
  activeId: string;
  variant?: 'default' | 'divider' | 'pill';
  shape?: 'chamfer' | 'square';
  align?: 'left' | 'center' | 'right';
  onSelect: (id: string) => void;
  className?: string;
}

export function Subnav({
  items,
  activeId,
  variant = 'default',
  shape = 'chamfer',
  align = 'left',
  onSelect,
  className,
}: SubnavProps) {
  return (
    <ul
      className={[
        'swk-subnav',
        `swk-subnav--${variant}`,
        `swk-subnav--shape-${shape}`,
        `swk-subnav--align-${align}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item) => (
        <li key={item.id}>
          <button
            type="button"
            disabled={item.disabled}
            className={['swk-subnav__btn', activeId === item.id && 'is-active']
              .filter(Boolean)
              .join(' ')}
            onClick={() => onSelect(item.id)}
          >
            {item.icon && <Icon name={item.icon} size={14} />}
            <span>{item.label}</span>
          </button>
        </li>
      ))}
    </ul>
  );
}

// 5. Tab (Top / Bottom / Left / Right + M3E Sliding Spring Indicator + Directional Panel Transition)
export interface TabItem {
  id: string;
  label: string;
  icon?: SwkIconName;
  badge?: string | number;
  disabled?: boolean;
  content?: ReactNode;
}

export interface TabProps {
  items: TabItem[];
  activeId?: string;
  defaultActiveId?: string;
  position?: 'top' | 'bottom' | 'left' | 'right';
  align?: 'left' | 'center' | 'right' | 'justify';
  variant?: 'underline' | 'chamfer';
  onChange?: (id: string) => void;
  className?: string;
}

export function Tab({
  items,
  activeId: controlled,
  defaultActiveId,
  position = 'top',
  align = 'left',
  variant = 'underline',
  onChange,
  className,
}: TabProps) {
  const [internal, setInternal] = useState(defaultActiveId ?? items[0]?.id ?? '');
  const current = controlled ?? internal;
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const listRef = useRef<HTMLDivElement>(null);

  const activeIdx = Math.max(
    0,
    items.findIndex((i) => i.id === current)
  );
  const { direction, stepKey } = useNavigationDirection(activeIdx);
  const indicator = useSlidingIndicator(listRef, current, '.swk-tab.is-active', [
    position,
    align,
    variant,
    items.length,
  ]);

  const select = (id: string) => {
    if (controlled === undefined) setInternal(id);
    onChange?.(id);
  };

  const handleKeyDown = (e: ReactKeyboardEvent<HTMLButtonElement>, idx: number) => {
    const isVert = position === 'left' || position === 'right';
    const nextKey = isVert ? 'ArrowDown' : 'ArrowRight';
    const prevKey = isVert ? 'ArrowUp' : 'ArrowLeft';
    const enabled = items.map((it, i) => ({ it, i })).filter(({ it }) => !it.disabled);
    if (!enabled.length) return;
    const posInEnabled = enabled.findIndex((x) => x.i === idx);

    let targetIdx: number | null = null;
    if (e.key === nextKey) targetIdx = enabled[(posInEnabled + 1) % enabled.length].i;
    else if (e.key === prevKey)
      targetIdx = enabled[(posInEnabled - 1 + enabled.length) % enabled.length].i;
    else if (e.key === 'Home') targetIdx = enabled[0].i;
    else if (e.key === 'End') targetIdx = enabled[enabled.length - 1].i;

    if (targetIdx !== null) {
      e.preventDefault();
      tabRefs.current[targetIdx]?.focus();
      select(items[targetIdx].id);
    }
  };

  const activeItem = items.find((i) => i.id === current);

  return (
    <div
      className={[
        'swk-tab-wrap',
        `swk-tab-wrap--${position}`,
        `swk-tab-wrap--${variant}`,
        indicator.ready && variant === 'underline' && 'has-sliding-indicator',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <div
        ref={listRef}
        className={['swk-tab-list', `swk-tab-list--align-${align}`].join(' ')}
        role="tablist"
        aria-orientation={position === 'left' || position === 'right' ? 'vertical' : 'horizontal'}
      >
        {variant === 'underline' && (
          <span
            className={[
              'swk-tab-indicator',
              `swk-tab-indicator--${position}`,
              indicator.animated && 'is-animated',
            ]
              .filter(Boolean)
              .join(' ')}
            style={indicator.style}
            aria-hidden="true"
          />
        )}
        {items.map((item, idx) => (
          <button
            key={item.id}
            ref={(el) => {
              tabRefs.current[idx] = el;
            }}
            type="button"
            role="tab"
            aria-selected={current === item.id}
            disabled={item.disabled}
            className={['swk-tab', current === item.id && 'is-active'].filter(Boolean).join(' ')}
            onClick={() => select(item.id)}
            onKeyDown={(e) => handleKeyDown(e, idx)}
          >
            {item.icon && <Icon name={item.icon} size={15} />}
            <span>{item.label}</span>
            {item.badge !== undefined && <span className="swk-tab__badge">{item.badge}</span>}
          </button>
        ))}
      </div>
      {activeItem?.content && (
        <div className="swk-tab-panel" role="tabpanel">
          <div
            key={`${current}-${stepKey}`}
            className={[
              'swk-tab-panel__inner',
              direction !== 'none' && `swk-tab-panel__inner--${direction}`,
            ]
              .filter(Boolean)
              .join(' ')}
          >
            {activeItem.content}
          </div>
        </div>
      )}
    </div>
  );
}

// 6. Switcher (Directional M3E stage transition)
export interface SwitcherPanel {
  id: string;
  label: string;
  icon?: SwkIconName;
  content: ReactNode;
}

export interface SwitcherProps {
  panels: SwitcherPanel[];
  activeId?: string;
  triggerStyle?: 'pill' | 'subnav' | 'tab';
  onChange?: (id: string) => void;
  className?: string;
}

export function Switcher({
  panels,
  activeId: controlled,
  triggerStyle = 'pill',
  onChange,
  className,
}: SwitcherProps) {
  const [internal, setInternal] = useState(panels[0]?.id ?? '');
  const current = controlled ?? internal;
  const activeIdx = Math.max(
    0,
    panels.findIndex((p) => p.id === current)
  );
  const { direction, stepKey } = useNavigationDirection(activeIdx);

  const select = (id: string) => {
    if (controlled === undefined) setInternal(id);
    onChange?.(id);
  };

  const activePanel = panels.find((p) => p.id === current);

  return (
    <div className={['swk-switcher', className].filter(Boolean).join(' ')}>
      {triggerStyle === 'tab' ? (
        <Tab
          items={panels.map((p) => ({ id: p.id, label: p.label, icon: p.icon }))}
          activeId={current}
          onChange={select}
        />
      ) : (
        <Subnav
          variant={triggerStyle === 'pill' ? 'pill' : 'divider'}
          items={panels.map((p) => ({ id: p.id, label: p.label, icon: p.icon }))}
          activeId={current}
          onSelect={select}
        />
      )}
      <div className="swk-switcher__stage">
        <div
          key={`${current}-${stepKey}`}
          className={[
            'swk-switcher__stage-inner',
            direction !== 'none' && `swk-switcher__stage-inner--${direction}`,
          ]
            .filter(Boolean)
            .join(' ')}
        >
          {activePanel?.content}
        </div>
      </div>
    </div>
  );
}

// 7. Pagination (Default Spaced, Attached Chamfer Strip, Prev/Next bar, Alignment, Ellipsis)
export interface PaginationProps {
  current: number;
  total: number;
  variant?: 'default' | 'attached' | 'prev-next';
  shape?: 'chamfer' | 'square';
  align?: 'left' | 'center' | 'right';
  onChange: (page: number) => void;
  className?: string;
}

function buildPageList(current: number, total: number): (number | 'ellipsis')[] {
  if (total <= 7) {
    return Array.from({ length: total }, (_, i) => i + 1);
  }
  const result: (number | 'ellipsis')[] = [1];
  if (current > 3) result.push('ellipsis');
  const start = Math.max(2, current - 1);
  const end = Math.min(total - 1, current + 1);
  for (let p = start; p <= end; p++) result.push(p);
  if (current < total - 2) result.push('ellipsis');
  result.push(total);
  return result;
}

export function Pagination({
  current,
  total,
  variant = 'default',
  shape = 'chamfer',
  align = 'left',
  onChange,
  className,
}: PaginationProps) {
  if (variant === 'prev-next') {
    return (
      <nav
        aria-label="Pagination"
        className={['swk-pagination-bar', `swk-pagination--shape-${shape}`, className]
          .filter(Boolean)
          .join(' ')}
      >
        <button
          type="button"
          className="swk-pagination__btn swk-pagination__btn--wide swk-pagination__btn--prev"
          disabled={current <= 1}
          onClick={() => onChange(current - 1)}
        >
          <Icon name="chevron_left" size={16} className="swk-pagination__arrow" />
          <span>Previous</span>
        </button>
        <span className="swk-pagination__meta">
          Page {current} / {total}
        </span>
        <button
          type="button"
          className="swk-pagination__btn swk-pagination__btn--wide swk-pagination__btn--next"
          disabled={current >= total}
          onClick={() => onChange(current + 1)}
        >
          <span>Next</span>
          <Icon name="chevron_right" size={16} className="swk-pagination__arrow" />
        </button>
      </nav>
    );
  }

  const pages = buildPageList(current, total);

  return (
    <div className={['swk-pagination-wrap', `swk-pagination-wrap--${align}`].join(' ')}>
      <nav
        aria-label="Pagination"
        className={[
          'swk-pagination',
          `swk-pagination--${variant}`,
          `swk-pagination--shape-${shape}`,
          className,
        ]
          .filter(Boolean)
          .join(' ')}
      >
        <button
          type="button"
          className="swk-pagination__btn swk-pagination__btn--prev"
          disabled={current <= 1}
          aria-label="Previous page"
          onClick={() => onChange(current - 1)}
        >
          <Icon name="chevron_left" size={16} className="swk-pagination__arrow" />
        </button>
        {pages.map((p, idx) =>
          p === 'ellipsis' ? (
            <span key={`e-${idx}`} className="swk-pagination__ellipsis" aria-hidden="true">
              …
            </span>
          ) : (
            <button
              key={p}
              type="button"
              className={['swk-pagination__btn', p === current && 'is-active']
                .filter(Boolean)
                .join(' ')}
              aria-current={p === current ? 'page' : undefined}
              onClick={() => onChange(p)}
            >
              {p}
            </button>
          )
        )}
        <button
          type="button"
          className="swk-pagination__btn swk-pagination__btn--next"
          disabled={current >= total}
          aria-label="Next page"
          onClick={() => onChange(current + 1)}
        >
          <Icon name="chevron_right" size={16} className="swk-pagination__arrow" />
        </button>
      </nav>
    </div>
  );
}

// 8. Dotnav
export interface DotnavProps {
  count: number;
  activeIndex: number;
  orientation?: 'horizontal' | 'vertical';
  variant?: 'circle' | 'diamond' | 'bar';
  onChange: (index: number) => void;
  className?: string;
}

export function Dotnav({
  count,
  activeIndex,
  orientation = 'horizontal',
  variant = 'circle',
  onChange,
  className,
}: DotnavProps) {
  return (
    <div
      className={[
        'swk-dotnav',
        `swk-dotnav--${orientation}`,
        `swk-dotnav--${variant}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      role="tablist"
    >
      {Array.from({ length: count }, (_, idx) => (
        <button
          key={idx}
          type="button"
          className={['swk-dotnav__dot', idx === activeIndex && 'is-active']
            .filter(Boolean)
            .join(' ')}
          aria-label={`Item ${idx + 1}`}
          aria-selected={idx === activeIndex}
          onClick={() => onChange(idx)}
        />
      ))}
    </div>
  );
}

// 9. Iconnav (Spaced vs Attached/Joined + Chamfer vs Square + Sizes + Badge)
export interface IconnavItem {
  id: string;
  icon: SwkIconName;
  label: string;
  badge?: string | number;
  disabled?: boolean;
}

export interface IconnavProps {
  items: IconnavItem[];
  activeId?: string;
  orientation?: 'horizontal' | 'vertical';
  variant?: 'attached' | 'spaced';
  shape?: 'chamfer' | 'square';
  size?: 'small' | 'medium' | 'large';
  onSelect: (id: string) => void;
  className?: string;
}

export function Iconnav({
  items,
  activeId,
  orientation = 'horizontal',
  variant = 'attached',
  shape = 'chamfer',
  size = 'medium',
  onSelect,
  className,
}: IconnavProps) {
  const iconSize = size === 'small' ? 15 : size === 'large' ? 20 : 17;

  return (
    <div
      role="toolbar"
      aria-orientation={orientation}
      className={[
        'swk-iconnav',
        `swk-iconnav--${orientation}`,
        `swk-iconnav--${variant}`,
        `swk-iconnav--shape-${shape}`,
        `swk-iconnav--${size}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item) => (
        <button
          key={item.id}
          type="button"
          disabled={item.disabled}
          title={item.label}
          aria-label={item.label}
          aria-pressed={activeId === item.id}
          className={['swk-iconnav__btn', activeId === item.id && 'is-active']
            .filter(Boolean)
            .join(' ')}
          onClick={() => onSelect(item.id)}
        >
          <Icon name={item.icon} size={iconSize} className="swk-iconnav__icon" />
          {item.badge !== undefined && <span className="swk-iconnav__badge">{item.badge}</span>}
        </button>
      ))}
    </div>
  );
}

// 10. Thumbnav
export interface ThumbnavItem {
  id: string;
  label: string;
  color: string;
  icon?: SwkIconName;
}

export interface ThumbnavProps {
  items: ThumbnavItem[];
  activeId: string;
  orientation?: 'horizontal' | 'vertical';
  shape?: 'chamfer' | 'square';
  onSelect: (id: string) => void;
  className?: string;
}

export function Thumbnav({
  items,
  activeId,
  orientation = 'horizontal',
  shape = 'chamfer',
  onSelect,
  className,
}: ThumbnavProps) {
  return (
    <div
      className={[
        'swk-thumbnav',
        `swk-thumbnav--${orientation}`,
        `swk-thumbnav--shape-${shape}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item) => (
        <button
          key={item.id}
          type="button"
          className={['swk-thumbnav__item', activeId === item.id && 'is-active']
            .filter(Boolean)
            .join(' ')}
          style={{ ['--_thumb-bg' as string]: item.color }}
          onClick={() => onSelect(item.id)}
        >
          {item.icon && <Icon name={item.icon} size={18} />}
          <span>{item.label}</span>
        </button>
      ))}
    </div>
  );
}

// 11. Slidenav + SlidenavContainer (SS14 Bottom-Left chamfer on <, Top-Right chamfer on >)
export interface SlidenavProps {
  direction: 'prev' | 'next';
  size?: 'small' | 'default' | 'large';
  variant?: 'default' | 'primary' | 'ghost';
  shape?: 'chamfer' | 'square';
  disabled?: boolean;
  onClick?: () => void;
  className?: string;
}

export function Slidenav({
  direction,
  size = 'default',
  variant = 'default',
  shape = 'chamfer',
  disabled = false,
  onClick,
  className,
}: SlidenavProps) {
  const iconPx = size === 'large' ? 24 : size === 'small' ? 15 : 18;
  return (
    <button
      type="button"
      disabled={disabled}
      aria-label={direction === 'prev' ? 'Previous' : 'Next'}
      className={[
        'swk-slidenav',
        `swk-slidenav--${direction}`,
        `swk-slidenav--${size}`,
        `swk-slidenav--${variant}`,
        `swk-slidenav--shape-${shape}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      onClick={onClick}
    >
      <Icon
        name={direction === 'prev' ? 'chevron_left' : 'chevron_right'}
        size={iconPx}
        className="swk-slidenav__icon"
      />
    </button>
  );
}

export interface SlidenavContainerProps {
  children: ReactNode;
  joined?: boolean;
  className?: string;
}

export function SlidenavContainer({
  children,
  joined = true,
  className,
}: SlidenavContainerProps) {
  return (
    <div
      className={[
        'swk-slidenav-container',
        joined && 'swk-slidenav-container--joined',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

// Internal Dropnav Panel wrapper with M3E enter/exit presence + centering anchor
function DropnavFloatingPanel({
  open,
  panelId,
  align,
  stretch,
  wide,
  onMouseEnter,
  onKeyDown,
  children,
}: {
  open: boolean;
  panelId: string;
  align: 'left' | 'center' | 'right';
  stretch: boolean;
  wide: boolean;
  onMouseEnter: () => void;
  onKeyDown: (e: ReactKeyboardEvent<HTMLDivElement>) => void;
  children: ReactNode;
}) {
  const presence = usePresence(open, 'fast');
  if (!presence.mounted) return null;

  return (
    <div
      className={[
        'swk-dropnav__panel-anchor',
        `swk-dropnav__panel-anchor--align-${align}`,
        stretch && 'swk-dropnav__panel-anchor--stretch',
        presence.isExiting && 'swk-is-exiting',
      ]
        .filter(Boolean)
        .join(' ')}
      onMouseEnter={presence.isExiting ? undefined : onMouseEnter}
    >
      <div
        id={panelId}
        role="menu"
        className={[
          'swk-dropnav__panel',
          `swk-dropnav__panel--origin-${align}`,
          stretch && 'swk-dropnav__panel--stretch',
          wide && 'swk-dropnav__panel--wide',
          presence.isExiting && 'swk-is-exiting',
        ]
          .filter(Boolean)
          .join(' ')}
        onKeyDown={onKeyDown}
      >
        {children}
      </div>
    </div>
  );
}

// 12. Dropnav (Full UIkit Parity + M3E Enter/Exit Presence + Centered Spatial Spring + Staggered Items)
export interface DropnavItem {
  id: string;
  label?: string;
  icon?: SwkIconName;
  type?: 'item' | 'header' | 'divider';
  active?: boolean;
  danger?: boolean;
  disabled?: boolean;
  description?: string;
}

export interface DropnavMenu {
  id: string;
  label: string;
  icon?: SwkIconName;
  active?: boolean;
  disabled?: boolean;
  items?: DropnavItem[];
  columns?: { title?: string; items: DropnavItem[] }[];
}

export interface DropnavProps {
  menus: DropnavMenu[];
  mode?: 'click, hover' | 'click' | 'hover';
  variant?: 'bar' | 'subnav' | 'subnav-pill' | 'tab';
  align?: 'left' | 'center' | 'right';
  dropbar?: boolean;
  stretch?: boolean;
  parentIcon?: boolean;
  shape?: 'chamfer' | 'square';
  delayShow?: number;
  delayHide?: number;
  activeItemId?: string;
  onSelect?: (menuId: string, itemId: string) => void;
  className?: string;
}

export function Dropnav({
  menus,
  mode = 'click, hover',
  variant = 'bar',
  align = 'left',
  dropbar = false,
  stretch = false,
  parentIcon = true,
  shape = 'chamfer',
  delayShow = 0,
  delayHide = 420,
  activeItemId,
  onSelect,
  className,
}: DropnavProps) {
  const baseId = useId();
  const [openMenu, setOpenMenu] = useState<string | null>(null);
  const [pinnedByClick, setPinnedByClick] = useState(false);

  const rootRef = useRef<HTMLElement>(null);
  const triggerRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const panelItemRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const showTimerRef = useRef<number | null>(null);
  const hideTimerRef = useRef<number | null>(null);
  const lastDropbarMenuRef = useRef<DropnavMenu | undefined>(undefined);

  const allowHover = mode.includes('hover');
  const allowClick = mode.includes('click');

  const clearTimers = () => {
    if (showTimerRef.current !== null) {
      window.clearTimeout(showTimerRef.current);
      showTimerRef.current = null;
    }
    if (hideTimerRef.current !== null) {
      window.clearTimeout(hideTimerRef.current);
      hideTimerRef.current = null;
    }
  };

  useEffect(() => () => clearTimers(), []);

  useEffect(() => {
    if (!openMenu) return;
    const onDocDown = (e: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        clearTimers();
        setOpenMenu(null);
        setPinnedByClick(false);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        clearTimers();
        const idx = menus.findIndex((m) => m.id === openMenu);
        setOpenMenu(null);
        setPinnedByClick(false);
        if (idx >= 0) triggerRefs.current[idx]?.focus();
      }
    };
    document.addEventListener('mousedown', onDocDown);
    window.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocDown);
      window.removeEventListener('keydown', onKey);
    };
  }, [openMenu, menus]);

  const hasSubmenu = (m: DropnavMenu) =>
    Boolean((m.items && m.items.length > 0) || (m.columns && m.columns.length > 0));

  const openViaHover = (menuId: string) => {
    if (!allowHover) return;
    if (hideTimerRef.current !== null) {
      window.clearTimeout(hideTimerRef.current);
      hideTimerRef.current = null;
    }
    const delay = openMenu && openMenu !== menuId ? 0 : delayShow;
    if (showTimerRef.current !== null) window.clearTimeout(showTimerRef.current);
    if (delay <= 0) {
      setOpenMenu(menuId);
      setPinnedByClick(false);
    } else {
      showTimerRef.current = window.setTimeout(() => {
        setOpenMenu(menuId);
        setPinnedByClick(false);
      }, delay);
    }
  };

  const scheduleHoverHide = () => {
    if (!allowHover || pinnedByClick) return;
    if (showTimerRef.current !== null) {
      window.clearTimeout(showTimerRef.current);
      showTimerRef.current = null;
    }
    if (hideTimerRef.current !== null) window.clearTimeout(hideTimerRef.current);
    hideTimerRef.current = window.setTimeout(() => {
      setOpenMenu(null);
    }, delayHide);
  };

  const cancelHoverHide = () => {
    if (hideTimerRef.current !== null) {
      window.clearTimeout(hideTimerRef.current);
      hideTimerRef.current = null;
    }
  };

  const handleTriggerClick = (menu: DropnavMenu) => {
    clearTimers();
    if (!hasSubmenu(menu)) {
      setOpenMenu(null);
      setPinnedByClick(false);
      onSelect?.(menu.id, menu.id);
      return;
    }
    if (!allowClick) return;

    if (openMenu === menu.id && pinnedByClick) {
      setOpenMenu(null);
      setPinnedByClick(false);
    } else {
      setOpenMenu(menu.id);
      setPinnedByClick(true);
    }
  };

  const handleTriggerKeyDown = (e: ReactKeyboardEvent<HTMLButtonElement>, idx: number) => {
    if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
      e.preventDefault();
      const delta = e.key === 'ArrowRight' ? 1 : -1;
      const nextIdx = (idx + delta + menus.length) % menus.length;
      triggerRefs.current[nextIdx]?.focus();
      const target = menus[nextIdx];
      if (allowHover && hasSubmenu(target)) {
        setOpenMenu(target.id);
        setPinnedByClick(false);
      } else if (openMenu) {
        setOpenMenu(hasSubmenu(target) ? target.id : null);
      }
    } else if (e.key === 'ArrowDown' && hasSubmenu(menus[idx])) {
      e.preventDefault();
      if (openMenu !== menus[idx].id) {
        setOpenMenu(menus[idx].id);
        setPinnedByClick(true);
      }
      window.requestAnimationFrame(() => panelItemRefs.current[0]?.focus());
    }
  };

  const handlePanelKeyDown = (e: ReactKeyboardEvent<HTMLDivElement>) => {
    const items = panelItemRefs.current.filter((el): el is HTMLButtonElement => Boolean(el && !el.disabled));
    if (!items.length) return;
    const currentIdx = items.indexOf(document.activeElement as HTMLButtonElement);
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      items[(currentIdx + 1) % items.length]?.focus();
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      items[(currentIdx - 1 + items.length) % items.length]?.focus();
    }
  };

  const activeDropbarMenu = dropbar ? menus.find((m) => m.id === openMenu) : undefined;
  if (activeDropbarMenu) {
    lastDropbarMenuRef.current = activeDropbarMenu;
  }
  const dropbarPresence = usePresence(Boolean(activeDropbarMenu), 'fast');
  const shownDropbarMenu = activeDropbarMenu ?? lastDropbarMenuRef.current;

  const renderMenuItems = (menu: DropnavMenu) => {
    panelItemRefs.current = [];
    let refCursor = 0;

    const renderList = (list: DropnavItem[]) => (
      <div className="swk-dropnav__list">
        {list.map((item) => {
          if (item.type === 'divider') {
            return <div key={item.id} className="swk-dropnav__divider" role="separator" />;
          }
          if (item.type === 'header') {
            return (
              <div key={item.id} className="swk-dropnav__header">
                {item.label}
              </div>
            );
          }
          const myRefIdx = refCursor++;
          const isItemActive = item.active || activeItemId === `${menu.id}:${item.id}`;
          return (
            <button
              key={item.id}
              ref={(el) => {
                panelItemRefs.current[myRefIdx] = el;
              }}
              type="button"
              role="menuitem"
              disabled={item.disabled}
              style={getStaggerStyle(myRefIdx)}
              className={[
                'swk-dropnav__item',
                isItemActive && 'is-active',
                item.danger && 'is-danger',
              ]
                .filter(Boolean)
                .join(' ')}
              onClick={() => {
                onSelect?.(menu.id, item.id);
                clearTimers();
                setOpenMenu(null);
                setPinnedByClick(false);
              }}
            >
              {item.icon && <Icon name={item.icon} size={15} className="swk-dropnav__item-icon" />}
              <span className="swk-dropnav__item-body">
                <span className="swk-dropnav__item-label">{item.label}</span>
                {item.description && (
                  <span className="swk-dropnav__item-desc">{item.description}</span>
                )}
              </span>
            </button>
          );
        })}
      </div>
    );

    if (menu.columns && menu.columns.length > 0) {
      return (
        <div
          className="swk-dropnav__columns"
          style={{ gridTemplateColumns: `repeat(${menu.columns.length}, minmax(160px, 1fr))` }}
        >
          {menu.columns.map((col, idx) => (
            <div key={col.title ?? idx} className="swk-dropnav__column">
              {col.title && <div className="swk-dropnav__header">{col.title}</div>}
              {renderList(col.items)}
            </div>
          ))}
        </div>
      );
    }

    return renderList(menu.items ?? []);
  };

  return (
    <nav
      ref={rootRef}
      aria-label="Drop navigation"
      className={[
        'swk-dropnav-root',
        `swk-dropnav-root--${variant}`,
        `swk-dropnav-root--align-${align}`,
        `swk-dropnav-root--shape-${shape}`,
        dropbar && 'is-dropbar',
        stretch && 'is-stretch',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      onMouseLeave={scheduleHoverHide}
      onMouseEnter={cancelHoverHide}
    >
      <div className="swk-dropnav">
        {menus.map((menu, idx) => {
          const hasSub = hasSubmenu(menu);
          const isOpen = openMenu === menu.id;
          const panelId = `${baseId}-panel-${menu.id}`;
          const isPlainActive = menu.active || activeItemId === menu.id;
          return (
            <div
              key={menu.id}
              className={['swk-dropnav__slot', stretch && 'is-static'].filter(Boolean).join(' ')}
              onMouseEnter={() => {
                if (!allowHover) return;
                if (hasSub) {
                  openViaHover(menu.id);
                } else if (!pinnedByClick) {
                  setOpenMenu(null);
                }
              }}
            >
              <button
                ref={(el) => {
                  triggerRefs.current[idx] = el;
                }}
                type="button"
                disabled={menu.disabled}
                className={[
                  'swk-dropnav__trigger',
                  isOpen && 'is-open',
                  isPlainActive && 'is-active',
                ]
                  .filter(Boolean)
                  .join(' ')}
                aria-expanded={hasSub ? isOpen : undefined}
                aria-controls={hasSub ? panelId : undefined}
                aria-label={hasSub ? `${menu.label} menu` : undefined}
                onClick={() => handleTriggerClick(menu)}
                onKeyDown={(e) => handleTriggerKeyDown(e, idx)}
              >
                {menu.icon && <Icon name={menu.icon} size={15} />}
                <span>{menu.label}</span>
                {hasSub && parentIcon && (
                  <Icon
                    name="expand_more"
                    size={15}
                    className={['swk-dropnav__caret', isOpen && 'is-open'].filter(Boolean).join(' ')}
                  />
                )}
              </button>

              {!dropbar && hasSub && (
                <DropnavFloatingPanel
                  open={isOpen}
                  panelId={panelId}
                  align={align}
                  stretch={stretch}
                  wide={Boolean(menu.columns && menu.columns.length > 1)}
                  onMouseEnter={cancelHoverHide}
                  onKeyDown={handlePanelKeyDown}
                >
                  {renderMenuItems(menu)}
                </DropnavFloatingPanel>
              )}
            </div>
          );
        })}
      </div>

      {dropbar && dropbarPresence.mounted && shownDropbarMenu && (
        <div
          id={`${baseId}-panel-${shownDropbarMenu.id}`}
          role="menu"
          className={['swk-dropnav__dropbar', dropbarPresence.isExiting && 'swk-is-exiting']
            .filter(Boolean)
            .join(' ')}
          onMouseEnter={dropbarPresence.isExiting ? undefined : cancelHoverHide}
          onKeyDown={handlePanelKeyDown}
        >
          <div className="swk-dropnav__dropbar-head">
            <span>{shownDropbarMenu.label}</span>
            <span className="swk-dropnav__dropbar-mode">
              {pinnedByClick ? 'CLICK LOCKED · ESC TO CLOSE' : 'HOVER DROPBAR'}
            </span>
          </div>
          {renderMenuItems(shownDropbarMenu)}
        </div>
      )}
    </nav>
  );
}
