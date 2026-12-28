import type { MouseEvent, ReactNode } from 'react';
import type { SwkIconName } from '../icons';

export type SwkButtonVariant =
  | 'primary'
  | 'secondary'
  | 'default'
  | 'danger'
  | 'ghost'
  | 'link';

export type SwkControlSize = 'small' | 'medium' | 'large';
export type SwkIconPosition = 'left' | 'right';
export type SwkForcedButtonState = 'default' | 'hover' | 'active' | 'focus';

export interface ButtonProps {
  children?: ReactNode;
  variant?: SwkButtonVariant;
  size?: SwkControlSize;
  disabled?: boolean;
  loading?: boolean;
  icon?: SwkIconName;
  iconPosition?: SwkIconPosition;
  fullWidth?: boolean;
  selected?: boolean;
  square?: boolean;
  type?: 'button' | 'submit' | 'reset';
  ariaLabel?: string;
  title?: string;
  className?: string;
  forceState?: SwkForcedButtonState;
  onClick?: (event: MouseEvent<HTMLButtonElement>) => void;
}

export interface ButtonGroupProps {
  children: ReactNode;
  orientation?: 'horizontal' | 'vertical';
  fullWidth?: boolean;
  className?: string;
}
