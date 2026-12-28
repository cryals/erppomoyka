import { useState, type MouseEvent, type ReactNode } from 'react';
import { Icon } from '../icons';
import { useCollapsible } from '../motion';

// 1. Close
export interface CloseProps {
  size?: 'small' | 'medium' | 'large';
  disabled?: boolean;
  ariaLabel?: string;
  className?: string;
  onClick?: (event: MouseEvent<HTMLButtonElement>) => void;
}

export function Close({
  size = 'medium',
  disabled = false,
  ariaLabel = 'Close',
  className,
  onClick,
}: CloseProps) {
  const iconSize = size === 'small' ? 14 : size === 'large' ? 20 : 16;
  return (
    <button
      type="button"
      className={['swk-close', `swk-close--${size}`, className].filter(Boolean).join(' ')}
      disabled={disabled}
      aria-label={ariaLabel}
      onClick={onClick}
    >
      <Icon name="close" size={iconSize} />
    </button>
  );
}

// 2. Link
export interface LinkProps {
  href?: string;
  variant?: 'default' | 'muted' | 'heading' | 'text' | 'reset';
  external?: boolean;
  children: ReactNode;
  className?: string;
  onClick?: (event: MouseEvent<HTMLAnchorElement>) => void;
}

export function Link({
  href = '#',
  variant = 'default',
  external = false,
  children,
  className,
  onClick,
}: LinkProps) {
  return (
    <a
      href={href}
      target={external ? '_blank' : undefined}
      rel={external ? 'noreferrer' : undefined}
      className={['swk-link', `swk-link--${variant}`, className].filter(Boolean).join(' ')}
      onClick={onClick}
    >
      <span>{children}</span>
      {external && <Icon name="open_in_new" size={13} className="swk-link__ext-icon" />}
    </a>
  );
}

// 3. Toggle (M3E Yoga-compatible smooth expand & collapse disclosure)
export interface ToggleProps {
  defaultOpen?: boolean;
  open?: boolean;
  mode?: 'click' | 'hover';
  onOpenChange?: (open: boolean) => void;
  trigger: (props: { open: boolean; toggle: () => void }) => ReactNode;
  children: ReactNode;
  className?: string;
}

export function Toggle({
  defaultOpen = false,
  open: controlledOpen,
  mode = 'click',
  onOpenChange,
  trigger,
  children,
  className,
}: ToggleProps) {
  const [internalOpen, setInternalOpen] = useState(defaultOpen);
  const isOpen = controlledOpen ?? internalOpen;
  const collapse = useCollapsible(isOpen);

  const setOpen = (next: boolean) => {
    if (controlledOpen === undefined) setInternalOpen(next);
    onOpenChange?.(next);
  };

  const toggle = () => setOpen(!isOpen);

  return (
    <div
      className={['swk-toggle', isOpen && 'is-open', className].filter(Boolean).join(' ')}
      onMouseEnter={mode === 'hover' ? () => setOpen(true) : undefined}
      onMouseLeave={mode === 'hover' ? () => setOpen(false) : undefined}
    >
      <div className="swk-toggle__trigger">{trigger({ open: isOpen, toggle })}</div>
      {collapse.mounted && (
        <div
          ref={collapse.containerRef}
          style={collapse.style}
          className={[
            'swk-toggle__collapse',
            collapse.isOpen && 'is-open',
            collapse.isExiting && 'swk-is-exiting',
          ]
            .filter(Boolean)
            .join(' ')}
        >
          <div className="swk-toggle__content">{children}</div>
        </div>
      )}
    </div>
  );
}

// 4. Totop
export interface TotopProps {
  label?: string;
  targetSelector?: string;
  className?: string;
  onClick?: () => void;
}

export function Totop({ label, targetSelector, className, onClick }: TotopProps) {
  const handleClick = () => {
    if (onClick) {
      onClick();
      return;
    }
    if (targetSelector) {
      const el = document.querySelector(targetSelector);
      el?.scrollTo({ top: 0, behavior: 'smooth' });
      return;
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
  };

  return (
    <button
      type="button"
      className={['swk-totop', className].filter(Boolean).join(' ')}
      aria-label={label ?? 'Scroll to top'}
      onClick={handleClick}
    >
      <Icon name="arrow_upward" size={16} className="swk-totop__icon" />
      {label && <span>{label}</span>}
    </button>
  );
}
