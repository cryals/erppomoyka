import type { ButtonGroupProps } from './Button.types';

export function ButtonGroup({
  children,
  orientation = 'horizontal',
  fullWidth = false,
  className,
}: ButtonGroupProps) {
  const classes = [
    'swk-btn-group',
    `swk-btn-group--${orientation}`,
    fullWidth && 'swk-btn-group--full-width',
    className,
  ]
    .filter(Boolean)
    .join(' ');

  return (
    <div role="group" className={classes}>
      {children}
    </div>
  );
}
