import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Range } from '@swk/components';
import { assetUrl, sendAction } from '../bridge';
import { InkPicker, type InkState } from './InkPicker';

type Option = { id: number; label: string; icon: string; disabled: boolean };

export interface PaintState {
  enabled: boolean;
  status: string;
  signature?: string;
  picker: boolean;
  ink: InkState;
  color: string;
  tool: number;
  style: number;
  tools: Option[];
  styles: Option[];
  size: number;
  min: number;
  max: number;
  limit: number;
  labels: Record<string, string>;
}

function Options({ data, action }: { data: PaintState; action: 'tool' | 'style' }) {
  const options = action === 'tool' ? data.tools : data.styles;
  return (
    <ButtonGroup fullWidth>
      {options.map(({ id, label, icon, disabled }, index) => (
        <Button key={id} size="small" selected={data[action] === id} disabled={disabled}
          title={label} onClick={() => sendAction(action, { index })}>
          <img width={17} height={17} alt={label} src={assetUrl(icon)} style={{ verticalAlign: 'middle' }} />
        </Button>
      ))}
    </ButtonGroup>
  );
}

export function PaintView({ data }: { data: PaintState }) {
  const [title, setTitle] = useState('');
  const [armed, setArmed] = useState(false);
  const [size, setSize] = useState<number>();
  const { labels } = data;
  useEffect(() => {
    if (!armed) return;
    const timeout = window.setTimeout(() => setArmed(false), 3500);
    return () => window.clearTimeout(timeout);
  }, [armed]);
  const commit = () => {
    if (size == null) return;
    sendAction('size', { size });
    setSize(undefined);
  };
  if (data.signature) return <strong style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{data.signature}</strong>;
  const valid = title.length <= data.limit && !/[\x00-\x1f\x7f-\x9f]/.test(title);
  return (
    <div className="swk-stack" onKeyDown={event => {
      if (event.ctrlKey && event.key.toLowerCase() === 'z' && !(event.target instanceof HTMLInputElement)) {
        event.preventDefault();
        sendAction('undo');
      }
    }}>
      {data.status && <span className="swk-item__sub">{data.status}</span>}
      <span className="swk-panel__title">{labels.tools}</span>
      <Options data={data} action="tool" />
      <span className="swk-panel__title">{labels.brush}</span>
      <div className="swk-row">
        <div className="swk-grow"><Options data={data} action="style" /></div>
        <Button size="small" disabled={!data.enabled} title={labels.undo} onClick={() => sendAction('undo')}>
          <img width={17} height={17} alt={labels.undo} src={assetUrl('/Textures/_Arcane/Interface/Paint/undo.svg.192dpi.png')} />
        </Button>
      </div>
      <div className="swk-row" onPointerUp={commit} onPointerCancel={() => setSize(undefined)} onKeyUp={commit} onBlur={commit}>
        <span className="swk-panel__title">{labels.size}</span>
        <Range className="swk-grow" value={size ?? data.size} min={data.min} max={data.max} unit="px"
          disabled={!data.enabled || data.min === data.max} onChange={setSize} />
      </div>
      <div className="swk-row">
        <span className="swk-panel__title">{labels.color}</span>
        {data.enabled && <span className="swk-grow" style={{ background: data.color, height: 15 }} />}
      </div>
      {data.enabled && data.picker && <InkPicker ink={data.ink} />}
      <span className="swk-panel__title">{labels.finish}</span>
      <Input value={title} state={valid ? 'default' : 'danger'} placeholder={labels['title-placeholder']}
        onChange={value => { setTitle(value); setArmed(false); }} />
      <Button fullWidth disabled={!data.enabled || !valid} variant={armed ? 'danger' : 'primary'} onClick={() => {
        if (armed) sendAction('finish', { title });
        setArmed(!armed);
      }}>{armed ? labels['finish-confirm'] : labels['finish-button']}</Button>
    </div>
  );
}
