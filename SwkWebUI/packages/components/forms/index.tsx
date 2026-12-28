import {
  useEffect,
  useRef,
  useState,
  type ChangeEvent,
  type DragEvent,
  type KeyboardEvent as ReactKeyboardEvent,
  type PointerEvent as ReactPointerEvent,
  type ReactNode,
} from 'react';
import { Button } from '../button';
import { Icon, type SwkIconName } from '../icons';
import { getStaggerStyle, usePresence } from '../motion';

// 1. FormField
export interface FormFieldProps {
  label?: string;
  hint?: string;
  error?: string;
  layout?: 'stacked' | 'horizontal';
  children: ReactNode;
  className?: string;
}

export function FormField({
  label,
  hint,
  error,
  layout = 'stacked',
  children,
  className,
}: FormFieldProps) {
  return (
    <div
      className={[
        'swk-form-field',
        `swk-form-field--${layout}`,
        error && 'has-error',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {label && <label className="swk-form-label">{label}</label>}
      <div className="swk-form-control-col">
        {children}
        {error ? (
          <span className="swk-form-msg swk-form-msg--error">{error}</span>
        ) : (
          hint && <span className="swk-form-msg">{hint}</span>
        )}
      </div>
    </div>
  );
}

// 2. Input
export interface InputProps {
  value?: string;
  defaultValue?: string;
  placeholder?: string;
  type?: 'text' | 'password' | 'email' | 'number';
  size?: 'small' | 'medium' | 'large';
  state?: 'default' | 'success' | 'danger';
  icon?: SwkIconName;
  disabled?: boolean;
  onChange?: (value: string) => void;
  className?: string;
}

export function Input({
  value,
  defaultValue,
  placeholder,
  type = 'text',
  size = 'medium',
  state = 'default',
  icon,
  disabled = false,
  onChange,
  className,
}: InputProps) {
  return (
    <div
      className={[
        'swk-input-wrap',
        `swk-input-wrap--${size}`,
        state !== 'default' && `swk-input-wrap--${state}`,
        disabled && 'is-disabled',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      {icon && <Icon name={icon} size={16} className="swk-input__icon" />}
      <input
        type={type}
        className="swk-input"
        value={value}
        defaultValue={defaultValue}
        placeholder={placeholder}
        disabled={disabled}
        onChange={(e) => onChange?.(e.target.value)}
      />
    </div>
  );
}

// 3. Textarea
export interface TextareaProps {
  value?: string;
  defaultValue?: string;
  placeholder?: string;
  rows?: number;
  state?: 'default' | 'success' | 'danger';
  disabled?: boolean;
  onChange?: (value: string) => void;
  className?: string;
}

export function Textarea({
  value,
  defaultValue,
  placeholder,
  rows = 3,
  state = 'default',
  disabled = false,
  onChange,
  className,
}: TextareaProps) {
  return (
    <textarea
      rows={rows}
      className={[
        'swk-textarea',
        state !== 'default' && `swk-textarea--${state}`,
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      value={value}
      defaultValue={defaultValue}
      placeholder={placeholder}
      disabled={disabled}
      onChange={(e) => onChange?.(e.target.value)}
    />
  );
}

// 4. Select — Custom SS14 OptionButton (M3E enter/exit presence, single rotating arrow, staggered options)
export interface SelectOption {
  value: string;
  label: string;
}

export interface SelectProps {
  options: SelectOption[];
  value?: string;
  defaultValue?: string;
  size?: 'small' | 'medium' | 'large';
  disabled?: boolean;
  onChange?: (value: string) => void;
  className?: string;
}

export function Select({
  options,
  value: controlledValue,
  defaultValue,
  size = 'medium',
  disabled = false,
  onChange,
  className,
}: SelectProps) {
  const [internal, setInternal] = useState(defaultValue ?? options[0]?.value ?? '');
  const [open, setOpen] = useState(false);
  const presence = usePresence(open, 'fast');
  const rootRef = useRef<HTMLDivElement>(null);

  const currentVal = controlledValue ?? internal;
  const activeOption = options.find((o) => o.value === currentVal) ?? options[0];

  useEffect(() => {
    if (!open) return;
    const onDocClick = (e: MouseEvent) => {
      if (rootRef.current && !rootRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    };
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onDocClick);
    window.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onDocClick);
      window.removeEventListener('keydown', onKey);
    };
  }, [open]);

  const pick = (val: string) => {
    if (controlledValue === undefined) setInternal(val);
    onChange?.(val);
    setOpen(false);
  };

  return (
    <div
      ref={rootRef}
      className={[
        'swk-select',
        `swk-select--${size}`,
        open && 'is-open',
        disabled && 'is-disabled',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <button
        type="button"
        className="swk-select__trigger"
        disabled={disabled}
        aria-haspopup="listbox"
        aria-expanded={open}
        onClick={() => !disabled && setOpen((o) => !o)}
      >
        <span className="swk-select__value">{activeOption?.label ?? ''}</span>
        <Icon name="expand_more" size={16} className="swk-select__arrow" />
      </button>

      {presence.mounted && (
        <div
          className={['swk-select__menu', presence.isExiting && 'swk-is-exiting']
            .filter(Boolean)
            .join(' ')}
          role="listbox"
        >
          {options.map((opt, idx) => (
            <button
              key={opt.value}
              type="button"
              role="option"
              aria-selected={opt.value === currentVal}
              style={getStaggerStyle(idx)}
              className={['swk-select__option', opt.value === currentVal && 'is-selected']
                .filter(Boolean)
                .join(' ')}
              onClick={() => pick(opt.value)}
            >
              <span>{opt.label}</span>
              {opt.value === currentVal && (
                <Icon name="check" size={14} className="swk-select__check" />
              )}
            </button>
          ))}
        </div>
      )}
    </div>
  );
}

// 5. Checkbox — Authentic SS14 Checkbox (Always-mounted mark for smooth bidirectional M3E spring!)
export interface CheckboxProps {
  label: string;
  checked?: boolean;
  defaultChecked?: boolean;
  disabled?: boolean;
  onChange?: (checked: boolean) => void;
}

export function Checkbox({
  label,
  checked: controlledChecked,
  defaultChecked = false,
  disabled = false,
  onChange,
}: CheckboxProps) {
  const [internal, setInternal] = useState(defaultChecked);
  const isChecked = controlledChecked ?? internal;

  const handleChange = (next: boolean) => {
    if (disabled) return;
    if (controlledChecked === undefined) setInternal(next);
    onChange?.(next);
  };

  return (
    <label
      className={[
        'swk-check',
        isChecked && 'is-checked',
        disabled && 'is-disabled',
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <input
        type="checkbox"
        className="swk-sr-input"
        checked={isChecked}
        disabled={disabled}
        onChange={(e) => handleChange(e.target.checked)}
      />
      <span className="swk-check__box" aria-hidden="true">
        <Icon name="check" size={14} weight={600} className="swk-check__mark" />
      </span>
      <span className="swk-check__label">{label}</span>
    </label>
  );
}

// 6. Radio — Custom SS14 Geometric Radio (Bidirectional M3E spring pip)
export interface RadioProps {
  name: string;
  value: string;
  label: string;
  checked?: boolean;
  disabled?: boolean;
  onChange?: (value: string) => void;
}

export function Radio({ name, value, label, checked = false, disabled = false, onChange }: RadioProps) {
  return (
    <label
      className={[
        'swk-radio',
        checked && 'is-checked',
        disabled && 'is-disabled',
      ]
        .filter(Boolean)
        .join(' ')}
    >
      <input
        type="radio"
        className="swk-sr-input"
        name={name}
        value={value}
        checked={checked}
        disabled={disabled}
        onChange={() => !disabled && onChange?.(value)}
      />
      <span className="swk-radio__box" aria-hidden="true">
        <span className="swk-radio__pip" />
      </span>
      <span className="swk-radio__label">{label}</span>
    </label>
  );
}

// 7. Range — Authentic SS14 × TGUI Draggable Bar Slider (1:1 live drag, M3E spatial spring on track click / keys)
export interface RangeProps {
  value: number;
  min?: number;
  max?: number;
  step?: number;
  unit?: string;
  variant?: 'positive' | 'primary' | 'warning' | 'danger';
  disabled?: boolean;
  formatValue?: (value: number) => string;
  onChange: (value: number) => void;
  className?: string;
}

export function Range({
  value,
  min = 0,
  max = 100,
  step = 1,
  unit = '',
  variant = 'positive',
  disabled = false,
  formatValue,
  onChange,
  className,
}: RangeProps) {
  const trackRef = useRef<HTMLDivElement>(null);
  const [dragging, setDragging] = useState(false);

  const span = Math.max(0.0001, max - min);
  const clamped = Math.min(max, Math.max(min, value));
  const pct = ((clamped - min) / span) * 100;

  const snapValue = (raw: number) => {
    const stepped = Math.round((raw - min) / step) * step + min;
    const bounded = Math.min(max, Math.max(min, stepped));
    const decimals = String(step).includes('.') ? String(step).split('.')[1].length : 0;
    return Number(bounded.toFixed(decimals));
  };

  const updateFromClientX = (clientX: number) => {
    const rect = trackRef.current?.getBoundingClientRect();
    if (!rect || rect.width <= 0) return;
    const ratio = Math.min(1, Math.max(0, (clientX - rect.left) / rect.width));
    onChange(snapValue(min + ratio * (max - min)));
  };

  const onPointerDown = (e: ReactPointerEvent<HTMLDivElement>) => {
    if (disabled) return;
    e.preventDefault();
    e.currentTarget.focus();
    e.currentTarget.setPointerCapture(e.pointerId);
    setDragging(true);
    updateFromClientX(e.clientX);
  };

  const onPointerMove = (e: ReactPointerEvent<HTMLDivElement>) => {
    if (!dragging || disabled) return;
    updateFromClientX(e.clientX);
  };

  const onPointerUp = (e: ReactPointerEvent<HTMLDivElement>) => {
    if (!dragging) return;
    setDragging(false);
    if (e.currentTarget.hasPointerCapture(e.pointerId)) {
      e.currentTarget.releasePointerCapture(e.pointerId);
    }
  };

  const onKeyDown = (e: ReactKeyboardEvent<HTMLDivElement>) => {
    if (disabled) return;
    let next: number | null = null;
    if (e.key === 'ArrowRight' || e.key === 'ArrowUp') next = clamped + step;
    else if (e.key === 'ArrowLeft' || e.key === 'ArrowDown') next = clamped - step;
    else if (e.key === 'PageUp') next = clamped + step * 10;
    else if (e.key === 'PageDown') next = clamped - step * 10;
    else if (e.key === 'Home') next = min;
    else if (e.key === 'End') next = max;

    if (next !== null) {
      e.preventDefault();
      onChange(snapValue(next));
    }
  };

  const displayValue = formatValue ? formatValue(clamped) : `${clamped}${unit}`;

  return (
    <div
      ref={trackRef}
      role="slider"
      tabIndex={disabled ? -1 : 0}
      aria-valuemin={min}
      aria-valuemax={max}
      aria-valuenow={clamped}
      aria-valuetext={displayValue}
      aria-disabled={disabled || undefined}
      className={[
        'swk-slider-input',
        `swk-slider-input--${variant}`,
        dragging && 'is-dragging',
        disabled && 'is-disabled',
        className,
      ]
        .filter(Boolean)
        .join(' ')}
      onPointerDown={onPointerDown}
      onPointerMove={onPointerMove}
      onPointerUp={onPointerUp}
      onPointerCancel={onPointerUp}
      onKeyDown={onKeyDown}
    >
      <div className="swk-slider-input__inner">
        <div
          className="swk-slider-input__fill"
          style={{ width: `${pct}%` }}
        />
        <span className="swk-slider-input__value">{displayValue}</span>
      </div>

      <div
        className="swk-slider-input__grabber"
        style={{ left: `calc(${pct}% - ${pct * 0.14}px)` }}
        aria-hidden="true"
      />
    </div>
  );
}

// 8. Search (M3E focus transition + presence-animated clear button)
export interface SearchProps {
  value?: string;
  placeholder?: string;
  variant?: 'default' | 'large' | 'navbar';
  onChange?: (value: string) => void;
  onSubmit?: (value: string) => void;
  className?: string;
}

export function Search({
  value: controlledValue,
  placeholder = 'Search station logs...',
  variant = 'default',
  onChange,
  onSubmit,
  className,
}: SearchProps) {
  const [internal, setInternal] = useState('');
  const val = controlledValue ?? internal;
  const clearPresence = usePresence(Boolean(val), 'fast');

  const update = (next: string) => {
    if (controlledValue === undefined) setInternal(next);
    onChange?.(next);
  };

  return (
    <form
      className={['swk-search', `swk-search--${variant}`, className].filter(Boolean).join(' ')}
      onSubmit={(e) => {
        e.preventDefault();
        onSubmit?.(val);
      }}
    >
      <Icon name="search" size={variant === 'large' ? 19 : 16} className="swk-search__icon" />
      <input
        type="search"
        className="swk-search__input"
        value={val}
        placeholder={placeholder}
        onChange={(e) => update(e.target.value)}
      />
      {clearPresence.mounted && (
        <button
          type="button"
          className={['swk-search__clear', clearPresence.isExiting && 'swk-is-exiting']
            .filter(Boolean)
            .join(' ')}
          aria-label="Clear search"
          onClick={() => update('')}
        >
          <Icon name="close" size={14} />
        </button>
      )}
    </form>
  );
}

// 9. Upload (M3E drag-over spring + staggered uploaded file list)
export interface UploadProps {
  accept?: string;
  multiple?: boolean;
  label?: string;
  hint?: string;
  onFilesSelected?: (files: File[]) => void;
  className?: string;
}

export function Upload({
  accept,
  multiple = true,
  label = 'Drop telemetry files here or browse',
  hint = 'JSON, LOG, PNG, CFG up to 10 MB',
  onFilesSelected,
  className,
}: UploadProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const [dragging, setDragging] = useState(false);
  const [files, setFiles] = useState<{ name: string; size: number }[]>([]);

  const handleFiles = (fileList: FileList | null) => {
    if (!fileList || fileList.length === 0) return;
    const arr = Array.from(fileList);
    setFiles(arr.map((f) => ({ name: f.name, size: f.size })));
    onFilesSelected?.(arr);
  };

  const onDrop = (e: DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    setDragging(false);
    handleFiles(e.dataTransfer.files);
  };

  const onInputChange = (e: ChangeEvent<HTMLInputElement>) => {
    handleFiles(e.target.files);
  };

  return (
    <div
      className={['swk-upload', dragging && 'is-dragging', className].filter(Boolean).join(' ')}
      onDragOver={(e) => {
        e.preventDefault();
        setDragging(true);
      }}
      onDragLeave={() => setDragging(false)}
      onDrop={onDrop}
    >
      <input
        ref={inputRef}
        type="file"
        accept={accept}
        multiple={multiple}
        hidden
        onChange={onInputChange}
      />
      <Icon name="upload" size={22} className="swk-upload__icon" />
      <div className="swk-upload__label">{label}</div>
      <div className="swk-upload__hint">{hint}</div>
      <Button variant="default" size="small" icon="folder" onClick={() => inputRef.current?.click()}>
        Select Files
      </Button>
      {files.length > 0 && (
        <ul className="swk-upload__list">
          {files.map((f, i) => (
            <li key={`${f.name}-${i}`} style={getStaggerStyle(i)}>
              <span>{f.name}</span>
              <code>{Math.max(1, Math.round(f.size / 1024))} KB</code>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
