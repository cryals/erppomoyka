import {
  Children,
  cloneElement,
  isValidElement,
  type CSSProperties,
  type ReactElement,
  type ReactNode,
} from 'react';

// 1. Container
export interface ContainerProps {
  size?: 'xsmall' | 'small' | 'medium' | 'large' | 'expand';
  children: ReactNode;
  className?: string;
}

export function Container({ size = 'medium', children, className }: ContainerProps) {
  return (
    <div className={['swk-container', `swk-container--${size}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

// 2. Section
export interface SectionProps {
  variant?: 'default' | 'muted' | 'primary' | 'secondary';
  size?: 'xsmall' | 'small' | 'medium' | 'large';
  children: ReactNode;
  className?: string;
}

export function Section({
  variant = 'default',
  size = 'medium',
  children,
  className,
}: SectionProps) {
  return (
    <section
      className={['swk-section', `swk-section--${variant}`, `swk-section--${size}`, className]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </section>
  );
}

// 3. Grid (Modular columns + collapse outer-corner SS14 chamfers + gapped individual chamfers + divider + match)
export interface GridProps {
  cols?: 1 | 2 | 3 | 4;
  gap?: 'collapse' | 'small' | 'medium' | 'large';
  divider?: boolean;
  match?: boolean;
  shape?: 'chamfer' | 'square';
  children: ReactNode;
  className?: string;
}

export function Grid({
  cols = 3,
  gap = 'medium',
  divider = false,
  match = false,
  shape = 'chamfer',
  children,
  className,
}: GridProps) {
  const childArray = Children.toArray(children);
  const total = childArray.length;
  const rows = Math.max(1, Math.ceil(total / cols));
  const trIndex = Math.min(cols, total) - 1;
  const blIndex = (rows - 1) * cols;

  const renderedChildren =
    gap === 'collapse'
      ? childArray.map((child, idx) => {
          if (!isValidElement(child)) return child;
          const isTR = idx === trIndex;
          const isBL = idx === blIndex;
          const corner =
            shape === 'square'
              ? 'none'
              : isTR && isBL
                ? 'both'
                : isTR
                  ? 'tr'
                  : isBL
                    ? 'bl'
                    : 'none';

          const existingProps = child.props as Record<string, unknown>;
          return cloneElement(child as ReactElement<Record<string, unknown>>, {
            'data-swk-corner': corner,
            'data-swk-seam-left': idx % cols !== 0 ? 'true' : undefined,
            'data-swk-seam-top': idx >= cols ? 'true' : undefined,
            className: [existingProps.className as string | undefined, 'swk-grid-cell']
              .filter(Boolean)
              .join(' '),
          });
        })
      : children;

  return (
    <div
      className={[
        'swk-grid',
        `swk-grid--cols-${cols}`,
        `swk-grid--gap-${gap}`,
        `swk-grid--shape-${shape}`,
        divider && 'swk-grid--divider',
        match && 'swk-grid--match',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {renderedChildren}
    </div>
  );
}

// 4. Flex
export interface FlexProps {
  direction?: 'row' | 'column' | 'row-reverse' | 'column-reverse';
  align?: 'start' | 'center' | 'end' | 'stretch' | 'baseline';
  justify?: 'start' | 'center' | 'end' | 'between' | 'around';
  wrap?: boolean;
  gap?: '0' | 'xs' | 'sm' | 'md' | 'lg';
  children: ReactNode;
  className?: string;
  style?: CSSProperties;
}

export function Flex({
  direction = 'row',
  align = 'center',
  justify = 'start',
  wrap = false,
  gap = 'sm',
  children,
  className,
  style,
}: FlexProps) {
  return (
    <div
      className={[
        'swk-flex',
        `swk-flex--dir-${direction}`,
        `swk-flex--align-${align}`,
        `swk-flex--justify-${justify}`,
        `swk-flex--gap-${gap}`,
        wrap && 'swk-flex--wrap',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      style={style}
    >
      {children}
    </div>
  );
}

// 5. Column
export interface ColumnProps {
  count?: 2 | 3 | 4;
  divider?: boolean;
  children: ReactNode;
  className?: string;
}

export function Column({ count = 2, divider = true, children, className }: ColumnProps) {
  return (
    <div
      className={['swk-column', `swk-column--${count}`, divider && 'swk-column--divider', className]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

// 6. Card (SS14/TGUI console card with optional chamfered variant, header, media, badge, footer)
export interface CardProps {
  variant?: 'default' | 'primary' | 'secondary' | 'elevated';
  size?: 'small' | 'medium' | 'large';
  shape?: 'square' | 'chamfer';
  hover?: boolean;
  title?: string;
  badge?: ReactNode;
  headerActions?: ReactNode;
  mediaTop?: ReactNode;
  mediaBottom?: ReactNode;
  footer?: ReactNode;
  children: ReactNode;
  className?: string;
}

export function Card({
  variant = 'default',
  size = 'medium',
  shape = 'square',
  hover = false,
  title,
  badge,
  headerActions,
  mediaTop,
  mediaBottom,
  footer,
  children,
  className,
  ...rest
}: CardProps & Record<string, unknown>) {
  return (
    <div
      {...rest}
      className={[
        'swk-card',
        `swk-card--${variant}`,
        `swk-card--${size}`,
        `swk-card--shape-${shape}`,
        hover && 'swk-card--hover',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {mediaTop && <div className="swk-card__media swk-card__media--top">{mediaTop}</div>}
      {(title || badge || headerActions) && (
        <div className="swk-card__header">
          <div className="swk-card__title-wrap">
            {title && <h3 className="swk-card__title">{title}</h3>}
            {badge && <span className="swk-card__badge">{badge}</span>}
          </div>
          {headerActions && <div className="swk-card__actions">{headerActions}</div>}
        </div>
      )}
      <div className="swk-card__body">{children}</div>
      {footer && <div className="swk-card__footer">{footer}</div>}
      {mediaBottom && <div className="swk-card__media swk-card__media--bottom">{mediaBottom}</div>}
    </div>
  );
}

// 7. Tile (SS14 chamfered by default with 1px perimeter border; auto-joins inside collapsed Grid!)
export interface TileProps {
  variant?: 'default' | 'muted' | 'primary' | 'secondary';
  size?: 'small' | 'medium' | 'large';
  shape?: 'chamfer' | 'square';
  children: ReactNode;
  className?: string;
}

export function Tile({
  variant = 'default',
  size = 'medium',
  shape = 'chamfer',
  children,
  className,
  ...rest
}: TileProps & Record<string, unknown>) {
  return (
    <div
      {...rest}
      className={[
        'swk-tile',
        `swk-tile--${variant}`,
        `swk-tile--${size}`,
        `swk-tile--shape-${shape}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

// 8-18. Layout Utilities: Align, Margin, Padding, Width, Height, Position, Sticky, Visibility, Utility, Inverse, Print
export interface AlignProps {
  side?: 'left' | 'right' | 'center';
  children: ReactNode;
  className?: string;
}

export function Align({ side = 'left', children, className }: AlignProps) {
  return (
    <div className={['swk-align', `swk-align--${side}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

export interface MarginProps {
  size?: 'none' | 'xs' | 'sm' | 'md' | 'lg' | 'xl';
  side?: 'all' | 'top' | 'bottom' | 'horizontal' | 'vertical';
  children: ReactNode;
  className?: string;
}

export function Margin({ size = 'md', side = 'all', children, className }: MarginProps) {
  return (
    <div className={['swk-margin', `swk-margin--${side}-${size}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

export interface PaddingProps {
  size?: 'none' | 'xs' | 'sm' | 'md' | 'lg' | 'xl';
  children: ReactNode;
  className?: string;
}

export function Padding({ size = 'md', children, className }: PaddingProps) {
  return (
    <div className={['swk-padding', `swk-padding--${size}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

export interface WidthProps {
  fraction?: '1-1' | '1-2' | '1-3' | '2-3' | '1-4' | '3-4' | 'auto' | 'expand';
  children: ReactNode;
  className?: string;
}

export function Width({ fraction = '1-1', children, className }: WidthProps) {
  return (
    <div className={['swk-width', `swk-width--${fraction}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

export interface HeightProps {
  size?: 'small' | 'medium' | 'large' | 'full';
  scrollable?: boolean;
  children: ReactNode;
  className?: string;
}

export function Height({ size = 'small', scrollable = false, children, className }: HeightProps) {
  return (
    <div
      className={[
        'swk-height',
        `swk-height--${size}`,
        scrollable && 'swk-height--scroll',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

export type SwkPositionAnchor =
  | 'top-left'
  | 'top-center'
  | 'top-right'
  | 'center-left'
  | 'center'
  | 'center-right'
  | 'bottom-left'
  | 'bottom-center'
  | 'bottom-right'
  | 'cover';

export interface PositionProps {
  anchor?: SwkPositionAnchor;
  inset?: 'none' | 'small' | 'medium';
  children: ReactNode;
  className?: string;
}

export function Position({ anchor = 'top-right', inset = 'small', children, className }: PositionProps) {
  return (
    <div
      className={[
        'swk-position',
        `swk-position--${anchor}`,
        `swk-position--inset-${inset}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

export interface StickyProps {
  offset?: number;
  children: ReactNode;
  className?: string;
}

export function Sticky({ offset = 0, children, className }: StickyProps) {
  return (
    <div
      className={['swk-sticky', className].filter(Boolean).join(' ')}
      style={{ top: `${offset}px` }}
    >
      {children}
    </div>
  );
}

export interface VisibilityProps {
  mode?: 'visible' | 'hidden' | 'hover-reveal';
  children: ReactNode;
  className?: string;
}

export function Visibility({ mode = 'visible', children, className }: VisibilityProps) {
  return (
    <div className={['swk-visibility', `swk-visibility--${mode}`, className].filter(Boolean).join(' ')}>
      {children}
    </div>
  );
}

export interface UtilityPanelProps {
  scrollable?: boolean;
  elevated?: boolean;
  bordered?: boolean;
  children: ReactNode;
  className?: string;
}

export function UtilityPanel({
  scrollable = false,
  elevated = false,
  bordered = true,
  children,
  className,
}: UtilityPanelProps) {
  return (
    <div
      className={[
        'swk-utility-panel',
        scrollable && 'swk-utility-panel--scroll',
        elevated && 'swk-utility-panel--elevated',
        bordered && 'swk-utility-panel--bordered',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}

export interface InverseProps {
  mode?: 'light' | 'dark';
  children: ReactNode;
  className?: string;
}

export function Inverse({ mode = 'light', children, className }: InverseProps) {
  return (
    <div
      data-swk-theme={mode === 'light' ? 'light-neutral' : 'nanotrasen'}
      data-swk-mode={mode}
      className={['swk-inverse', className].filter(Boolean).join(' ')}
    >
      {children}
    </div>
  );
}

export interface PrintProps {
  mode?: 'screen-only' | 'print-only';
  simulatePrint?: boolean;
  children: ReactNode;
  className?: string;
}

export function Print({ mode = 'screen-only', simulatePrint = false, children, className }: PrintProps) {
  return (
    <div
      className={[
        'swk-print',
        `swk-print--${mode}`,
        simulatePrint && 'is-simulating-print',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </div>
  );
}
