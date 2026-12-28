import type { CSSProperties } from 'react';
import { resolveMaterialSymbol, type SwkIconName } from './iconRegistry';

export interface IconProps {
  name: SwkIconName;
  size?: number;
  filled?: boolean;
  weight?: 300 | 400 | 500 | 600;
  color?: string;
  className?: string;
  style?: CSSProperties;
  ariaLabel?: string;
}

export function Icon({
  name,
  size = 16,
  filled = false,
  weight = 400,
  color,
  className,
  style,
  ariaLabel,
}: IconProps) {
  const glyph = resolveMaterialSymbol(name);

  return (
    <span
      className={['material-symbols-sharp', 'swk-icon', className]
        .filter(Boolean)
        .join(' ')}
      aria-hidden={ariaLabel ? undefined : true}
      aria-label={ariaLabel}
      role={ariaLabel ? 'img' : undefined}
      style={{
        fontSize: `${size}px`,
        width: `${size}px`,
        height: `${size}px`,
        lineHeight: 1,
        color,
        fontVariationSettings: `'FILL' ${filled ? 1 : 0}, 'wght' ${weight}, 'GRAD' 0, 'opsz' ${Math.max(20, size)}`,
        ...style,
      }}
    >
      {glyph}
    </span>
  );
}

// Backward-compatible alias
export { Icon as SwkIcon };
export type { IconProps as SwkIconProps };
