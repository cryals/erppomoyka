import { useState } from 'react';
import { Button, ButtonGroup, Input, Label, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface GasTankState {
  pressure: string;
  output: number;
  maximum: number;
  connected: boolean;
  available: boolean;
  status: string;
  label: string;
  toggle: string;
}

export function GasTankView({ data, lang }: { data: GasTankState; lang: SwkLang }) {
  const [draft, setDraft] = useState<string | null>(null);
  const text = draft ?? String(data.output);
  const normalized = text.trim().replace(',', '.');
  const value = Number(normalized);
  const valid = /^(?:\d+\.?\d*|\.\d+)$/.test(normalized) && value <= data.maximum;
  const apply = (next: number) => {
    setDraft(null);
    if (next !== data.output) sendAction('pressure', { value: next });
  };

  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <strong className="swk-mono">{data.pressure}</strong>
        <div className="swk-row swk-row--between">
          <Label variant={data.connected ? 'success' : 'danger'}>
            {data.status.replace(/\[color=(green|red)\]|\[\/color\]/gi, '')}
          </Label>
          <Button size="small" selected={data.connected} disabled={!data.available}
            onClick={() => sendAction('toggle')}>{data.toggle}</Button>
        </div>
      </Section>
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{data.label}</span>
        <form className="swk-row" onSubmit={(event) => {
          event.preventDefault();
          if (valid) apply(value);
        }}>
          <div className="swk-v-tank__value">
            <Input value={text} onChange={setDraft} state={valid ? 'default' : 'danger'} />
          </div>
          <ButtonGroup>
            <Button icon="remove" ariaLabel="−" disabled={!valid || value <= 0}
              onClick={() => apply(Math.max(0, value - 1))} />
            <Button icon="add" ariaLabel="+" disabled={!valid || value >= data.maximum}
              onClick={() => apply(Math.min(data.maximum, value + 1))} />
          </ButtonGroup>
          <Button size="small" type="submit" variant="primary" disabled={!valid}>{tr(lang, 'adminApply')}</Button>
        </form>
      </Section>
    </div>
  );
}
