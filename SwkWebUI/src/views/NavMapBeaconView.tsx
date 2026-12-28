import { useState } from 'react';
import { Button, Input, Range, Section } from '@swk/components';
import { sendAction } from '../bridge';

export interface NavMapBeaconState {
  text: string;
  enabled: boolean;
  color: string;
  limit: number;
  label: string;
  visible: string;
  hidden: string;
  apply: string;
}

export function NavMapBeaconView({ data }: { data: NavMapBeaconState }) {
  const [saved, setSaved] = useState({ text: data.text, enabled: data.enabled, color: data.color.toLowerCase() });
  const [draft, setDraft] = useState(saved);
  const { text, enabled, color } = draft;
  const changed = text !== saved.text || enabled !== saved.enabled || color !== saved.color;

  return (
    <form className="swk-stack" onSubmit={(event) => {
      event.preventDefault();
      if (!changed) return;
      sendAction('apply', draft);
      setSaved(draft);
    }}>
      <div className="swk-row">
        <span className="swk-nowrap">{data.label}</span>
        <div className="swk-grow">
          <Input value={text} onChange={(value) => setDraft({ ...draft, text: value.slice(0, data.limit) })} />
        </div>
        <Button selected={enabled} onClick={() => setDraft({ ...draft, enabled: !enabled })}>
          {enabled ? data.visible : data.hidden}
        </Button>
      </div>
      <RgbChannels color={color} onChange={(color) => setDraft({ ...draft, color })} />
      <div className="swk-row">
        <span className="swk-swatch" style={{ backgroundColor: color }} />
        <span className="swk-mono swk-grow">{color.toUpperCase()}</span>
        <Button type="submit" variant="primary" disabled={!changed}>{data.apply}</Button>
      </div>
    </form>
  );
}

export function RgbChannels({ color, onChange }: { color: string; onChange: (value: string) => void }) {
  return (
    <Section size="xsmall" className="swk-panel">
      {['R', 'G', 'B'].map((channel, index) => {
        const start = 1 + index * 2;
        return (
          <div className="swk-row" key={channel}>
            <span className="swk-mono">{channel}</span>
            <Range
              className="swk-grow"
              variant={index === 0 ? 'danger' : index === 1 ? 'positive' : 'primary'}
              value={parseInt(color.slice(start, start + 2), 16)}
              max={255}
              onChange={(value) => onChange(color.slice(0, start) + value.toString(16).padStart(2, '0') + color.slice(start + 2))}
            />
          </div>
        );
      })}
    </Section>
  );
}
