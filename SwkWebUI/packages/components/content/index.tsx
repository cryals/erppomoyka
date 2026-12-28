import type { ReactNode } from 'react';
import { Icon, type SwkIconName } from '../icons';

// 1. Base (scoped baseline typography container)
export interface BaseProps {
  children: ReactNode;
  className?: string;
}

export function Base({ children, className }: BaseProps) {
  return <div className={['swk-base', className].filter(Boolean).join(' ')}>{children}</div>;
}

// 2. Heading
export interface HeadingProps {
  as?: 'h1' | 'h2' | 'h3' | 'h4' | 'h5' | 'h6';
  size?: 'small' | 'medium' | 'large' | 'xlarge';
  modifier?: 'none' | 'divider' | 'bullet' | 'line';
  align?: 'left' | 'center' | 'right';
  children: ReactNode;
  className?: string;
}

export function Heading({
  as: Tag = 'h2',
  size = 'medium',
  modifier = 'none',
  align = 'left',
  children,
  className,
}: HeadingProps) {
  return (
    <Tag
      className={[
        'swk-heading',
        `swk-heading--${size}`,
        modifier !== 'none' && `swk-heading--${modifier}`,
        `swk-text--align-${align}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <span>{children}</span>
    </Tag>
  );
}

// 3. Text
export interface TextProps {
  as?: 'p' | 'span' | 'div';
  variant?: 'default' | 'lead' | 'meta' | 'muted' | 'emphasis' | 'primary' | 'secondary' | 'success' | 'warning' | 'danger';
  size?: 'small' | 'default' | 'large';
  weight?: 'regular' | 'medium' | 'semibold' | 'bold';
  align?: 'left' | 'center' | 'right';
  mono?: boolean;
  uppercase?: boolean;
  truncate?: boolean;
  children: ReactNode;
  className?: string;
}

export function Text({
  as: Tag = 'p',
  variant = 'default',
  size = 'default',
  weight,
  align,
  mono = false,
  uppercase = false,
  truncate = false,
  children,
  className,
}: TextProps) {
  return (
    <Tag
      className={[
        'swk-text',
        `swk-text--${variant}`,
        size !== 'default' && `swk-text--size-${size}`,
        weight && `swk-text--weight-${weight}`,
        align && `swk-text--align-${align}`,
        mono && 'swk-text--mono',
        uppercase && 'swk-text--uppercase',
        truncate && 'swk-text--truncate',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {children}
    </Tag>
  );
}

// 4. Article
export interface ArticleProps {
  title: string;
  meta?: string;
  lead?: string;
  children: ReactNode;
  footer?: ReactNode;
  className?: string;
}

export function Article({ title, meta, lead, children, footer, className }: ArticleProps) {
  return (
    <article className={['swk-article', className].filter(Boolean).join(' ')}>
      <h2 className="swk-article__title">{title}</h2>
      {meta && <p className="swk-article__meta">{meta}</p>}
      {lead && <p className="swk-article__lead">{lead}</p>}
      <div className="swk-article__body">{children}</div>
      {footer && <footer className="swk-article__footer">{footer}</footer>}
    </article>
  );
}

// 5. Comment
export interface CommentProps {
  author: string;
  meta?: string;
  avatarIcon?: SwkIconName;
  primary?: boolean;
  actions?: ReactNode;
  children: ReactNode;
  replies?: ReactNode;
  className?: string;
}

export function Comment({
  author,
  meta,
  avatarIcon = 'person',
  primary = false,
  actions,
  children,
  replies,
  className,
}: CommentProps) {
  return (
    <div className={['swk-comment-wrap', className].filter(Boolean).join(' ')}>
      <article className={['swk-comment', primary && 'swk-comment--primary'].filter(Boolean).join(' ')}>
        <header className="swk-comment__header">
          <div className="swk-comment__avatar">
            <Icon name={avatarIcon} size={18} />
          </div>
          <div className="swk-comment__info">
            <div className="swk-comment__author">{author}</div>
            {meta && <div className="swk-comment__meta">{meta}</div>}
          </div>
          {actions && <div className="swk-comment__actions">{actions}</div>}
        </header>
        <div className="swk-comment__body">{children}</div>
      </article>
      {replies && <div className="swk-comment__replies">{replies}</div>}
    </div>
  );
}

// 6. DescriptionList
export interface DescriptionListItem {
  term: string;
  description: ReactNode;
}

export interface DescriptionListProps {
  items: DescriptionListItem[];
  divider?: boolean;
  horizontal?: boolean;
  className?: string;
}

export function DescriptionList({
  items,
  divider = true,
  horizontal = false,
  className,
}: DescriptionListProps) {
  return (
    <dl
      className={[
        'swk-dl',
        divider && 'swk-dl--divider',
        horizontal && 'swk-dl--horizontal',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item, idx) => (
        <div key={idx} className="swk-dl__row">
          <dt className="swk-dl__term">{item.term}</dt>
          <dd className="swk-dl__desc">{item.description}</dd>
        </div>
      ))}
    </dl>
  );
}

// 7. List
export interface ListProps {
  items: ReactNode[];
  marker?: 'none' | 'disc' | 'square' | 'decimal' | 'hyphen';
  divider?: boolean;
  striped?: boolean;
  size?: 'collapse' | 'default' | 'large';
  tone?: 'default' | 'muted' | 'primary' | 'secondary';
  className?: string;
}

export function List({
  items,
  marker = 'disc',
  divider = false,
  striped = false,
  size = 'default',
  tone = 'default',
  className,
}: ListProps) {
  const Tag = marker === 'decimal' ? 'ol' : 'ul';
  return (
    <Tag
      className={[
        'swk-list',
        `swk-list--marker-${marker}`,
        `swk-list--size-${size}`,
        `swk-list--tone-${tone}`,
        divider && 'swk-list--divider',
        striped && 'swk-list--striped',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {items.map((item, idx) => (
        <li key={idx} className="swk-list__item">
          {item}
        </li>
      ))}
    </Tag>
  );
}

// 8. Leader
export interface LeaderProps {
  label: ReactNode;
  value: ReactNode;
  fill?: string;
  className?: string;
}

export function Leader({ label, value, className }: LeaderProps) {
  return (
    <div className={['swk-leader', className].filter(Boolean).join(' ')}>
      <span className="swk-leader__label">{label}</span>
      <span className="swk-leader__dots" aria-hidden="true" />
      <span className="swk-leader__value">{value}</span>
    </div>
  );
}

// 9. Divider
export interface DividerProps {
  variant?: 'default' | 'small' | 'icon' | 'vertical';
  icon?: SwkIconName;
  label?: string;
  className?: string;
}

export function Divider({
  variant = 'default',
  icon = 'bolt',
  label,
  className,
}: DividerProps) {
  if (variant === 'vertical') {
    return <span className={['swk-divider-vertical', className].filter(Boolean).join(' ')} role="separator" />;
  }

  if (variant === 'icon' || label) {
    return (
      <div className={['swk-divider-labeled', className].filter(Boolean).join(' ')} role="separator">
        <span className="swk-divider-labeled__line" />
        <span className="swk-divider-labeled__content">
          {variant === 'icon' && <Icon name={icon} size={15} />}
          {label && <span>{label}</span>}
        </span>
        <span className="swk-divider-labeled__line" />
      </div>
    );
  }

  return (
    <hr
      className={[
        'swk-divider',
        variant === 'small' && 'swk-divider--small',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    />
  );
}
