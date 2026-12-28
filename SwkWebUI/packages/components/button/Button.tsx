import type { MouseEvent } from 'react';
import { Icon } from '../icons';
import type { ButtonProps } from './Button.types';

const ICON_SIZE_BY_CONTROL = {
  small: 15,
  medium: 17,
  large: 19,
} as const;

export function Button({
  children,
  variant = 'default',
  size = 'medium',
  disabled = false,
  loading = false,
  icon,
  iconPosition = 'left',
  fullWidth = false,
  selected = false,
  square = false,
  type = 'button',
  ariaLabel,
  title,
  className,
  forceState,
  onClick,
}: ButtonProps) {
  const hasLabel = children !== undefined && children !== null && children !== '';
  const isIconOnly = !hasLabel && (Boolean(icon) || loading);
  const isBlocked = disabled || loading;

  const classes = [
    'swk-btn',
    `swk-btn--${variant}`,
    `swk-btn--${size}`,
    fullWidth && 'swk-btn--full-width',
    isIconOnly && 'swk-btn--icon-only',
    square && 'swk-btn--square',
    selected && 'swk-is-selected',
    disabled && 'swk-is-disabled',
    loading && 'swk-is-loading',
    forceState === 'hover' && 'swk-is-hovered',
    forceState === 'active' && 'swk-is-active',
    forceState === 'focus' && 'swk-is-focused',
    className,
  ]
    .filter(Boolean)
    .join(' ');

  const handleClick = (event: MouseEvent<HTMLButtonElement>) => {
    if (isBlocked) {
      event.preventDefault();
      return;
    }
    onClick?.(event);
  };

  const iconSize = ICON_SIZE_BY_CONTROL[size];

  return (
    <button
      type={type}
      className={classes}
      disabled={disabled}
      aria-disabled={isBlocked || undefined}
      aria-busy={loading || undefined}
      aria-pressed={selected || undefined}
      aria-label={ariaLabel}
      title={title ?? (isIconOnly ? ariaLabel : undefined)}
      onClick={handleClick}
    >
      {loading ? (
        <span className="swk-btn__spinner" aria-hidden="true" />
      ) : (
        icon &&
        iconPosition === 'left' && (
          <Icon name={icon} size={iconSize} className="swk-btn__icon" />
        )
      )}

      {hasLabel && <span className="swk-btn__label">{children}</span>}

      {!loading && icon && iconPosition === 'right' && (
        <Icon name={icon} size={iconSize} className="swk-btn__icon swk-btn__icon--right" />
      )}
    </button>
  );
}
