import { useEffect, useRef, useState } from 'react';
import { Button, ButtonGroup, Input } from '@swk/components';
import { sendAction } from '../bridge';

export interface FieldState {
  value: string;
  limit: number;
  label: string | null;
  submit: string | null;
  reset: string | null;
  cancel?: string;
  clear: string | null;
  placeholder: string | null;
  maximum?: number;
  kind: 'Text' | 'Boolean' | 'Number' | 'Percent';
}

export function FieldView({ data }: { data: FieldState }) {
  const [text, setText] = useState(data.value);
  const initial = useRef(data.value);
  const form = useRef<HTMLFormElement>(null);

  useEffect(() => {
    const input = form.current?.querySelector('input');
    input?.focus();
    input?.select();
  }, []);

  useEffect(() => {
    if (data.submit || document.activeElement !== form.current?.querySelector('input')) {
      setText(data.value);
    }
  }, [data.value, !!data.submit]);

  const change = (value: string) => {
    if (value.length > data.limit) return;
    setText(value);
    if (!data.submit) sendAction('value', { value });
  };

  const numeric = data.kind === 'Number' || data.kind === 'Percent';
  const normalized = text.trim().replace(',', '.');
  const number = Number(normalized);
  const valid = data.maximum !== undefined
    ? /^\+?\d+$/.test(normalized) && number >= 1 && number <= data.maximum
    : !numeric || (
        /^[+-]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?$/i.test(normalized)
        && Number.isFinite(Math.fround(number))
        && (data.kind !== 'Percent' || (number >= 0 && number <= 100))
      );

  return (
    <form
      ref={form}
      className="swk-stack"
      onSubmit={(event) => {
        event.preventDefault();
        if (data.submit && valid && (!data.cancel || text.trim())) sendAction('value', { value: numeric ? normalized : text });
      }}
    >
      {data.kind === 'Boolean' ? (
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{data.label}</span>
          <Button selected={text === 'true'} onClick={() => change(text === 'true' ? 'false' : 'true')}>
            {text}
          </Button>
        </div>
      ) : (
        <label className="swk-stack">
          {data.label && <span className="swk-panel__title">{data.label}</span>}
          <Input
            value={text}
            placeholder={data.placeholder ?? undefined}
            state={text && !valid ? 'danger' : 'default'}
            onChange={change}
          />
        </label>
      )}
      {data.submit && data.cancel ? (
        <ButtonGroup fullWidth>
          <Button variant="primary" type="submit" disabled={!valid || !text.trim()}>{data.submit}</Button>
          <Button onClick={() => sendAction('cancel')}>{data.cancel}</Button>
        </ButtonGroup>
      ) : data.submit && (
        <Button fullWidth variant="primary" type="submit" disabled={!valid}>{data.submit}</Button>
      )}
      {data.reset && data.clear && (
        <ButtonGroup fullWidth>
          <Button disabled={text === initial.current} onClick={() => change(initial.current)}>{data.reset}</Button>
          <Button variant="danger" disabled={!text} onClick={() => change('')}>{data.clear}</Button>
        </ButtonGroup>
      )}
    </form>
  );
}
