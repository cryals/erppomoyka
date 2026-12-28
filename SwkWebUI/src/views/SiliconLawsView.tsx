import { useEffect, useState, type CSSProperties, type ReactNode } from 'react';
import './SiliconLawsView.scss';
import { Button, ButtonGroup, Select } from '@swk/components';
import { sendAction } from '../bridge';

interface LawToken {
  tag?: string;
  closing?: boolean;
  text?: string;
  color?: string;
  length?: number;
  rate?: number;
  chars?: string;
}

function Scramble({ chars, length, rate }: Required<Pick<LawToken, 'chars' | 'length' | 'rate'>>) {
  const [offset, setOffset] = useState(0);
  useEffect(() => {
    if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const timer = window.setInterval(() => setOffset(n => n + 1), rate);
    return () => window.clearInterval(timer);
  }, [rate]);
  return <>{Array.from({ length }, (_, i) => chars[(offset * 13 + i * 7) % chars.length]).join('')}</>;
}

function lawText(tokens: LawToken[]) {
  const output: ReactNode[] = [];
  const styles: CSSProperties[] = [{}];
  tokens.forEach(({ tag, closing, text, color, length, chars, rate }, i) => {
    const current = styles[styles.length - 1];
    if (!tag) {
      output.push(<span key={i} style={current}>{text}</span>);
    } else if (tag === 'bullet') {
      if (!closing) output.push(<span key={i} style={current}>• </span>);
    } else if (tag === 'scramble') {
      if (!closing && length && chars && rate) {
        output.push(<span key={i} style={current}><Scramble length={length} chars={chars} rate={rate} /></span>);
      }
    } else if (closing) {
      if (styles.length > 1) styles.pop();
    } else {
      const next = { ...current };
      if (tag === 'bold' || tag === 'bolditalic' || tag === 'head') next.fontWeight = 'bold';
      if (tag === 'italic' || tag === 'bolditalic') next.fontStyle = 'italic';
      if (tag === 'head') next.fontSize = '1.2em';
      if (tag === 'mono') next.fontFamily = 'monospace';
      if (tag === 'color' && color && /^(?:#[a-f\d]{3,8}|[a-z]+)$/i.test(color)) next.color = color;
      styles.push(next);
    }
  });
  return output;
}

export interface SiliconLawsState {
  revision: number;
  laws: { header: LawToken[]; text: LawToken[]; selected: boolean }[];
  channels: { name: string }[];
  channel: number;
  cooldown: boolean;
  version: string;
  footer: string;
  all: string;
  none: string;
  announce: string;
}

export function SiliconLawsView({ data }: { data: SiliconLawsState }) {
  const act = (action: string, index = -1) => sendAction(action, { index, revision: data.revision });
  return (
    <div className="swk-stack" style={{ height: '100%', minHeight: 0 }}>
      <ButtonGroup fullWidth>
        <Button onClick={() => act('all')}>{data.all}</Button>
        <Button onClick={() => act('none')}>{data.none}</Button>
      </ButtonGroup>
      <div className="swk-stack swk-panel--scroll swk-grow">
        {data.laws.map((law, index) => (
          <Button key={index} selected={law.selected} fullWidth onClick={() => act('toggle', index)}
            className="swk-v-laws__item">
            <span style={{ display: 'block', whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', textAlign: 'left', lineHeight: 1.4 }}>
              <strong>{lawText(law.header)}</strong><br />{lawText(law.text)}
            </span>
          </Button>
        ))}
      </div>
      <div className="swk-row">
        <Select disabled={data.cooldown} value={String(data.channel)}
          options={data.channels.map(({ name }, i) => ({ value: String(i), label: name }))}
          onChange={value => act('channel', Number(value))} />
        <Button disabled={data.cooldown || !data.laws.some(law => law.selected)} variant="primary"
          onClick={() => act('announce')}>{data.announce}</Button>
      </div>
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.footer}</span>
        <span>{data.version}</span>
      </div>
    </div>
  );
}
