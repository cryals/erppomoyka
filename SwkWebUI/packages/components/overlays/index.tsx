import {
  useEffect,
  useId,
  useLayoutEffect,
  useRef,
  useState,
  type ReactNode,
} from 'react';
import { createPortal } from 'react-dom';
import { Close } from '../actions';
import { Icon, type SwkIconName } from '../icons';
import { getStaggerStyle, useNavigationDirection, usePresence } from '../motion';
import { Slidenav } from '../navigation';

// 1. Modal (M3E Spatial Default enter + snappy non-blocking exit)
export interface ModalProps {
  open: boolean;
  title?: string;
  size?: 'default' | 'large' | 'full';
  centered?: boolean;
  onClose: () => void;
  footer?: ReactNode;
  children: ReactNode;
  className?: string;
}

export function Modal({
  open,
  title,
  size = 'default',
  centered = true,
  onClose,
  footer,
  children,
  className,
}: ModalProps) {
  const presence = usePresence(open, 'default');

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  if (!presence.mounted) return null;

  const modalNode = (
    <div
      className={[
        'swk-modal-backdrop',
        !centered && 'swk-modal-backdrop--top',
        presence.isExiting && 'swk-is-exiting',
      ]
        .filter(Boolean)
        .join(' ')}
      role="dialog"
      aria-modal="true"
      onClick={presence.isExiting ? undefined : onClose}
    >
      <div
        className={[
          'swk-modal',
          `swk-modal--${size}`,
          presence.isExiting && 'swk-is-exiting',
          className,
        ]
          .filter(Boolean)
          .join(' ')}
        onClick={(e) => e.stopPropagation()}
      >
        <header className="swk-modal__header">
          <h3 className="swk-modal__title">{title}</h3>
          <Close onClick={onClose} />
        </header>
        <div className="swk-modal__body">{children}</div>
        {footer && <footer className="swk-modal__footer">{footer}</footer>}
      </div>
    </div>
  );

  return typeof document !== 'undefined' ? createPortal(modalNode, document.body) : modalNode;
}

// 2. Offcanvas (M3E Spatial Slow edge drawer enter + crisp exit)
export interface OffcanvasProps {
  open: boolean;
  side?: 'left' | 'right';
  mode?: 'slide' | 'overlay';
  title?: string;
  onClose: () => void;
  children: ReactNode;
  className?: string;
}

export function Offcanvas({
  open,
  side = 'right',
  mode = 'slide',
  title,
  onClose,
  children,
  className,
}: OffcanvasProps) {
  const presence = usePresence(open, 'slow');

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  if (!presence.mounted) return null;

  const offcanvasNode = (
    <div
      className={['swk-offcanvas-backdrop', presence.isExiting && 'swk-is-exiting']
        .filter(Boolean)
        .join(' ')}
      onClick={presence.isExiting ? undefined : onClose}
    >
      <aside
        className={[
          'swk-offcanvas',
          `swk-offcanvas--${side}`,
          `swk-offcanvas--${mode}`,
          presence.isExiting && 'swk-is-exiting',
          className,
        ]
          .filter(Boolean)
          .join(' ')}
        role="dialog"
        aria-modal="true"
        onClick={(e) => e.stopPropagation()}
      >
        <header className="swk-offcanvas__header">
          <h3 className="swk-offcanvas__title">{title}</h3>
          <Close onClick={onClose} />
        </header>
        <div className="swk-offcanvas__body">{children}</div>
      </aside>
    </div>
  );

  return typeof document !== 'undefined'
    ? createPortal(offcanvasNode, document.body)
    : offcanvasNode;
}

// Shared UIkit 12-point drop position union
export type SwkDropPosition =
  | 'bottom-left'
  | 'bottom-center'
  | 'bottom-right'
  | 'top-left'
  | 'top-center'
  | 'top-right'
  | 'left-top'
  | 'left-center'
  | 'left-bottom'
  | 'right-top'
  | 'right-center'
  | 'right-bottom';

function getDropAxis(pos: SwkDropPosition): 'down' | 'up' | 'left' | 'right' {
  if (pos.startsWith('top-')) return 'up';
  if (pos.startsWith('left-')) return 'left';
  if (pos.startsWith('right-')) return 'right';
  return 'down';
}

// 3. Dropdown (UIkit parity + M3E origin-aware spatial enter/exit + staggered item cascade)
export interface DropdownItem {
  id: string;
  label?: string;
  description?: string;
  shortcut?: string;
  icon?: SwkIconName;
  active?: boolean;
  danger?: boolean;
  disabled?: boolean;
  type?: 'item' | 'header' | 'divider';
}

export interface DropdownProps {
  trigger: ReactNode;
  items?: DropdownItem[];
  columns?: { title?: string; items: DropdownItem[] }[];
  align?: 'left' | 'right';
  position?: SwkDropPosition;
  mode?: 'click' | 'hover' | 'click, hover';
  size?: 'default' | 'large';
  animation?: 'fade' | 'slide-top' | 'scale-up';
  delayHide?: number;
  onSelect?: (id: string) => void;
  className?: string;
}

export function Dropdown({
  trigger,
  items = [],
  columns,
  align = 'left',
  position,
  mode = 'click',
  size = 'default',
  animation = 'fade',
  delayHide = 380,
  onSelect,
  className,
}: DropdownProps) {
  const [open, setOpen] = useState(false);
  const [pinned, setPinned] = useState(false);
  const presence = usePresence(open, 'fast');
  const rootRef = useRef<HTMLDivElement>(null);
  const hideTimer = useRef<number | null>(null);

  const allowHover = mode.includes('hover');
  const allowClick = mode.includes('click');
  const resolvedPos: SwkDropPosition = position ?? (align === 'right' ? 'bottom-right' : 'bottom-left');
  const dropAxis = getDropAxis(resolvedPos);

  const clearHide = () => {
    if (hideTimer.current !== null) {
      window.clearTimeout(hideTimer.current);
      hideTimer.current = null;
    }
  };

  useEffect(() => () => clearHide(), []);

  useEffect(() => {
    if (!open) return;
    const onDocClick = (e: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        clearHide();
        setOpen(false);
        setPinned(false);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        clearHide();
        setOpen(false);
        setPinned(false);
      }
    };
    document.addEventListener('mousedown', onDocClick);
    window.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocClick);
      window.removeEventListener('keydown', onKey);
    };
  }, [open]);

  const handleMouseEnter = () => {
    if (!allowHover) return;
    clearHide();
    setOpen(true);
  };

  const handleMouseLeave = () => {
    if (!allowHover || pinned) return;
    clearHide();
    hideTimer.current = window.setTimeout(() => setOpen(false), delayHide);
  };

  const handleClick = () => {
    if (!allowClick) return;
    clearHide();
    if (open && pinned) {
      setOpen(false);
      setPinned(false);
    } else {
      setOpen(true);
      setPinned(true);
    }
  };

  let staggerCounter = 0;

  const renderList = (list: DropdownItem[]) => (
    <div className="swk-dropdown__list">
      {list.map((item) => {
        if (item.type === 'divider') {
          return <div key={item.id} className="swk-dropdown__divider" role="separator" />;
        }
        if (item.type === 'header') {
          return (
            <div key={item.id} className="swk-dropdown__header">
              {item.label}
            </div>
          );
        }
        const itemIdx = staggerCounter++;
        return (
          <button
            key={item.id}
            type="button"
            role="menuitem"
            disabled={item.disabled}
            style={getStaggerStyle(itemIdx)}
            className={[
              'swk-dropdown__item',
              item.active && 'is-active',
              item.danger && 'is-danger',
            ]
              .filter(Boolean)
              .join(' ')}
            onClick={() => {
              onSelect?.(item.id);
              clearHide();
              setOpen(false);
              setPinned(false);
            }}
          >
            {item.icon && <Icon name={item.icon} size={15} className="swk-dropdown__icon" />}
            <span className="swk-dropdown__item-main">
              <span>{item.label}</span>
              {item.description && <span className="swk-dropdown__desc">{item.description}</span>}
            </span>
            {item.shortcut && <kbd className="swk-dropdown__kbd">{item.shortcut}</kbd>}
          </button>
        );
      })}
    </div>
  );

  return (
    <div
      ref={rootRef}
      className={['swk-dropdown', open && 'is-open', className].filter(Boolean).join(' ')}
      onMouseEnter={handleMouseEnter}
      onMouseLeave={handleMouseLeave}
    >
      <div className="swk-dropdown__trigger" onClick={handleClick}>
        {trigger}
      </div>
      {presence.mounted && (
        <div
          className={[
            'swk-drop-anchor',
            `swk-drop-pos--${resolvedPos}`,
            presence.isExiting && 'swk-is-exiting',
          ]
            .filter(Boolean)
            .join(' ')}
          onMouseEnter={presence.isExiting ? undefined : clearHide}
        >
          <div
            className={[
              'swk-dropdown__menu',
              `swk-dropdown__menu--${size}`,
              `swk-drop-origin--${resolvedPos}`,
              `swk-drop-axis--${dropAxis}`,
              `swk-drop-anim--${animation}`,
              columns && columns.length > 1 && 'swk-dropdown__menu--grid',
              presence.isExiting && 'swk-is-exiting',
            ]
              .filter(Boolean)
              .join(' ')}
            role="menu"
          >
            {columns && columns.length > 0 ? (
              <div
                className="swk-dropdown__columns"
                style={{ gridTemplateColumns: `repeat(${columns.length}, minmax(150px, 1fr))` }}
              >
                {columns.map((col, idx) => (
                  <div key={col.title ?? idx} className="swk-dropdown__col">
                    {col.title && <div className="swk-dropdown__header">{col.title}</div>}
                    {renderList(col.items)}
                  </div>
                ))}
              </div>
            ) : (
              renderList(items)
            )}
          </div>
        </div>
      )}
    </div>
  );
}

// 4. Drop (general positioned floating container with M3E origin-aware spatial enter/exit)
export interface DropProps {
  trigger: ReactNode;
  mode?: 'click' | 'hover' | 'click, hover';
  position?: SwkDropPosition;
  width?: 'default' | 'medium' | 'large';
  offset?: number;
  animation?: 'fade' | 'slide-top' | 'scale-up';
  delayHide?: number;
  children: ReactNode;
  className?: string;
}

export function Drop({
  trigger,
  mode = 'click, hover',
  position = 'bottom-left',
  width = 'default',
  offset = 6,
  animation = 'fade',
  delayHide = 380,
  children,
  className,
}: DropProps) {
  const [open, setOpen] = useState(false);
  const [pinned, setPinned] = useState(false);
  const presence = usePresence(open, 'fast');
  const rootRef = useRef<HTMLDivElement>(null);
  const hideTimer = useRef<number | null>(null);

  const allowHover = mode.includes('hover');
  const allowClick = mode.includes('click');
  const dropAxis = getDropAxis(position);

  const clearHide = () => {
    if (hideTimer.current !== null) {
      window.clearTimeout(hideTimer.current);
      hideTimer.current = null;
    }
  };

  useEffect(() => () => clearHide(), []);

  useEffect(() => {
    if (!open) return;
    const onDocDown = (e: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        clearHide();
        setOpen(false);
        setPinned(false);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        clearHide();
        setOpen(false);
        setPinned(false);
      }
    };
    document.addEventListener('mousedown', onDocDown);
    window.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocDown);
      window.removeEventListener('keydown', onKey);
    };
  }, [open]);

  return (
    <div
      ref={rootRef}
      className={['swk-drop', open && 'is-open', className].filter(Boolean).join(' ')}
      onMouseEnter={() => {
        if (!allowHover) return;
        clearHide();
        setOpen(true);
      }}
      onMouseLeave={() => {
        if (!allowHover || pinned) return;
        clearHide();
        hideTimer.current = window.setTimeout(() => setOpen(false), delayHide);
      }}
    >
      <div
        className="swk-drop__trigger"
        onClick={() => {
          if (!allowClick) return;
          clearHide();
          if (open && pinned) {
            setOpen(false);
            setPinned(false);
          } else {
            setOpen(true);
            setPinned(true);
          }
        }}
      >
        {trigger}
      </div>
      {presence.mounted && (
        <div
          className={[
            'swk-drop-anchor',
            `swk-drop-pos--${position}`,
            presence.isExiting && 'swk-is-exiting',
          ]
            .filter(Boolean)
            .join(' ')}
          style={{ ['--_drop-offset' as string]: `${offset}px` }}
          onMouseEnter={presence.isExiting ? undefined : clearHide}
        >
          <div
            className={[
              'swk-drop__panel',
              `swk-drop__panel--w-${width}`,
              `swk-drop-origin--${position}`,
              `swk-drop-axis--${dropAxis}`,
              `swk-drop-anim--${animation}`,
              presence.isExiting && 'swk-is-exiting',
            ]
              .filter(Boolean)
              .join(' ')}
          >
            {children}
          </div>
        </div>
      )}
    </div>
  );
}

// 5. Dropbar (UIkit Top/Bottom/Left/Right directions + directional M3E enter & exit)
export interface DropbarProps {
  open: boolean;
  direction?: 'top' | 'bottom' | 'left' | 'right';
  size?: 'default' | 'large';
  onClose?: () => void;
  title?: string;
  children: ReactNode;
  className?: string;
}

export function Dropbar({
  open,
  direction = 'top',
  size = 'default',
  onClose,
  title,
  children,
  className,
}: DropbarProps) {
  const presence = usePresence(open, 'default');

  useEffect(() => {
    if (!open || !onClose) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  if (!presence.mounted) return null;

  return (
    <div
      className={[
        'swk-dropbar',
        `swk-dropbar--${direction}`,
        `swk-dropbar--${size}`,
        presence.isExiting && 'swk-is-exiting',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {(title || onClose) && (
        <div className="swk-dropbar__head">
          <span className="swk-dropbar__title">{title}</span>
          {onClose && <Close size="small" onClick={onClose} />}
        </div>
      )}
      <div className="swk-dropbar__body">{children}</div>
    </div>
  );
}

// 6. Tooltip (All 8 UIkit positions + directional origin-aware M3E enter/exit + smart viewport clamping)
export type SwkTooltipPosition =
  | 'top'
  | 'top-left'
  | 'top-right'
  | 'bottom'
  | 'bottom-left'
  | 'bottom-right'
  | 'left'
  | 'right';

export interface TooltipProps {
  content: string;
  position?: SwkTooltipPosition;
  delay?: number;
  variant?: 'default' | 'primary' | 'danger';
  children: ReactNode;
  className?: string;
}

export function Tooltip({
  content,
  position = 'top',
  delay = 0,
  variant = 'default',
  children,
  className,
}: TooltipProps) {
  const tipId = useId();
  const [visible, setVisible] = useState(false);
  const [shiftX, setShiftX] = useState(0);
  const presence = usePresence(visible, 'fast');
  const timerRef = useRef<number | null>(null);
  const tipRef = useRef<HTMLSpanElement>(null);

  const show = () => {
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
    if (delay <= 0) {
      setVisible(true);
    } else {
      timerRef.current = window.setTimeout(() => setVisible(true), delay);
    }
  };

  const hide = () => {
    if (timerRef.current !== null) {
      window.clearTimeout(timerRef.current);
      timerRef.current = null;
    }
    setVisible(false);
  };

  useEffect(() => () => {
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
  }, []);

  useEffect(() => {
    if (!presence.mounted) setShiftX(0);
  }, [presence.mounted]);

  // Clamp tooltip inside viewport bounds using the unscaled outer anchor box
  useLayoutEffect(() => {
    if (!visible || !tipRef.current) return;
    const rect = tipRef.current.getBoundingClientRect();
    const minLeft = 12;
    const maxRight = window.innerWidth - 12;
    let dx = 0;
    if (rect.left < minLeft) dx = minLeft - rect.left;
    else if (rect.right > maxRight) dx = maxRight - rect.right;
    if (dx !== 0) setShiftX(Math.round(dx));
  }, [visible, position, content]);

  const tipAxis = position.startsWith('top')
    ? 'up'
    : position.startsWith('bottom')
      ? 'down'
      : position === 'left'
        ? 'left'
        : 'right';

  return (
    <span
      className={['swk-tooltip-anchor', className].filter(Boolean).join(' ')}
      aria-describedby={visible ? tipId : undefined}
      onMouseEnter={show}
      onMouseLeave={hide}
      onFocus={show}
      onBlur={hide}
    >
      {children}
      {presence.mounted && (
        <span
          ref={tipRef}
          className={['swk-tooltip-pos', `swk-tooltip-pos--${position}`].join(' ')}
          style={shiftX !== 0 ? { marginLeft: `${shiftX}px` } : undefined}
        >
          <span
            id={tipId}
            role="tooltip"
            className={[
              'swk-tooltip',
              `swk-tooltip--${variant}`,
              `swk-tooltip--origin-${position}`,
              `swk-tooltip--axis-${tipAxis}`,
              presence.isExiting && 'swk-is-exiting',
            ]
              .filter(Boolean)
              .join(' ')}
          >
            {content}
          </span>
        </span>
      )}
    </span>
  );
}

// 7. Overlay
export interface OverlayProps {
  variant?: 'default' | 'primary' | 'dark';
  position?: 'bottom' | 'top' | 'center' | 'cover';
  children: ReactNode;
  className?: string;
}

export function Overlay({
  variant = 'dark',
  position = 'bottom',
  children,
  className,
}: OverlayProps) {
  return (
    <div
      className={[
        'swk-overlay',
        `swk-overlay--${variant}`,
        `swk-overlay--${position}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

// 8. Lightbox (M3E slow spatial enter/exit + directional slide transitions between frames)
export interface LightboxSlide {
  id: string;
  title: string;
  caption: string;
  accent: string;
  icon: SwkIconName;
}

export interface LightboxProps {
  slides: LightboxSlide[];
  openIndex: number | null;
  onChangeIndex: (index: number | null) => void;
}

export function Lightbox({ slides, openIndex, onChangeIndex }: LightboxProps) {
  const isOpen = openIndex !== null;
  const presence = usePresence(isOpen, 'default');
  const lastIndexRef = useRef<number>(openIndex ?? 0);
  if (openIndex !== null) {
    lastIndexRef.current = openIndex;
  }
  const activeIndex = openIndex ?? lastIndexRef.current;
  const { direction, stepKey } = useNavigationDirection(activeIndex);

  useEffect(() => {
    if (openIndex === null) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onChangeIndex(null);
      if (e.key === 'ArrowRight') onChangeIndex((openIndex + 1) % slides.length);
      if (e.key === 'ArrowLeft') onChangeIndex((openIndex - 1 + slides.length) % slides.length);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [openIndex, slides.length, onChangeIndex]);

  if (!presence.mounted) return null;
  const current = slides[activeIndex] ?? slides[0];
  if (!current) return null;

  const lightboxNode = (
    <div
      className={['swk-lightbox-backdrop', presence.isExiting && 'swk-is-exiting']
        .filter(Boolean)
        .join(' ')}
      role="dialog"
      aria-modal="true"
      onClick={presence.isExiting ? undefined : () => onChangeIndex(null)}
    >
      <div
        className={['swk-lightbox', presence.isExiting && 'swk-is-exiting']
          .filter(Boolean)
          .join(' ')}
        onClick={(e) => e.stopPropagation()}
      >
        <header className="swk-lightbox__bar">
          <span className="swk-lightbox__counter">
            {activeIndex + 1} / {slides.length} · {current.title}
          </span>
          <Close onClick={() => onChangeIndex(null)} />
        </header>
        <div className="swk-lightbox__stage" style={{ borderColor: current.accent }}>
          <Slidenav
            direction="prev"
            size="large"
            onClick={() => onChangeIndex((activeIndex - 1 + slides.length) % slides.length)}
          />
          <div
            key={`${current.id}-${stepKey}`}
            className={[
              'swk-lightbox__visual',
              direction !== 'none' && `swk-lightbox__visual--${direction}`,
            ]
              .filter(Boolean)
              .join(' ')}
          >
            <Icon name={current.icon} size={56} color={current.accent} />
            <h3>{current.title}</h3>
            <p>{current.caption}</p>
          </div>
          <Slidenav
            direction="next"
            size="large"
            onClick={() => onChangeIndex((activeIndex + 1) % slides.length)}
          />
        </div>
      </div>
    </div>
  );

  return typeof document !== 'undefined' ? createPortal(lightboxNode, document.body) : lightboxNode;
}
