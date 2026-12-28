import { useEffect, useMemo, useState } from 'react';
import { Button, ButtonGroup, Input, Range, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface TransferAmountState {
  title: string;
  min: number;
  max: number;
  current: number;
}

const BASE_PRESETS = [1, 5, 10, 15, 25, 50];

export function TransferAmountView({ data, lang }: { data: TransferAmountState; lang: SwkLang }) {
  const [val, setVal] = useState(data.current);
  const [text, setText] = useState(String(data.current));

  useEffect(() => {
    setVal(data.current);
    setText(String(data.current));
  }, [data.current]);

  const presets = useMemo(() => {
    const list = BASE_PRESETS.filter((p) => p >= data.min && p < data.max);
    if (!list.includes(data.min)) list.unshift(data.min);
    list.push(data.max);
    return Array.from(new Set(list));
  }, [data.min, data.max]);

  const apply = (next: number) => {
    const clamped = Math.max(data.min, Math.min(data.max, Math.round(next)));
    setVal(clamped);
    setText(String(clamped));
    sendAction('apply', { amount: clamped });
  };

  const parsed = Number(text);
  const valid = /^[+-]?\d+$/.test(text.trim()) && Number.isSafeInteger(parsed)
    && parsed >= data.min && parsed <= data.max;

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'transferAmount')}</span>
          <span className="swk-mono">
            <strong>{val} u</strong>
            <span className="swk-item__sub">
              {' '}({data.min}–{data.max})
            </span>
          </span>
        </div>

        <Range
          min={data.min}
          max={data.max}
          step={1}
          value={val}
          onChange={(v) => {
            const rounded = Math.round(v);
            setVal(rounded);
            setText(String(rounded));
          }}
          formatValue={(v) => `${Math.round(v)} u`}
        />

        <form
          className="swk-row"
          style={{ gap: 6 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (valid) apply(parsed);
          }}
        >
          <div className="swk-grow">
            <Input
              size="small"
              type="number"
              value={text}
              onChange={(raw) => {
                setText(raw);
                const parsed = Number.parseInt(raw, 10);
                if (Number.isFinite(parsed)) {
                  setVal(Math.max(data.min, Math.min(data.max, parsed)));
                }
              }}
            />
          </div>
          <Button size="small" variant="primary" icon="check" type="submit" disabled={!valid}>
            {tr(lang, 'adminApply')}
          </Button>
        </form>

        <ButtonGroup fullWidth>
          {presets.map((p) => (
            <Button
              key={p}
              size="small"
              selected={val === p}
              onClick={() => apply(p)}
            >
              {p === data.max && p > 50 ? 'MAX' : `${p}`}
            </Button>
          ))}
        </ButtonGroup>
      </Section>
    </div>
  );
}
