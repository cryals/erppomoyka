import { useState, type PointerEvent } from 'react';
import { Button, Input } from '@swk/components';
import { sendAction } from '../bridge';

export interface InkState {
  color: string;
  reference: string;
  current: string;
  revert: string;
  plane: string;
  hue: string;
  hex: string;
}

function hsv(hex: string) {
  const [r, g, b] = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255);
  const v = Math.max(r, g, b);
  const delta = v - Math.min(r, g, b);
  const sector = !delta ? 0 : v === r ? (g - b) / delta : v === g ? 2 + (b - r) / delta : 4 + (r - g) / delta;
  return { h: ((sector + 6) % 6) * 60, s: v ? delta / v : 0, v };
}

function rgb({ h, s, v }: ReturnType<typeof hsv>) {
  return '#' + [5, 3, 1].map(n => {
    const k = (n + h / 60) % 6;
    const value = v * (1 - s * Math.max(0, Math.min(1, k, 4 - k)));
    return Math.round(value * 255).toString(16).padStart(2, '0');
  }).join('').toUpperCase();
}

export function InkPicker({ ink }: { ink: InkState }) {
  const [tone, setTone] = useState(() => hsv(ink.color));
  const [draft, setDraft] = useState<string>();
  const [previous, setPrevious] = useState(ink.color);
  if (previous !== ink.color) {
    setPrevious(ink.color);
    if (rgb(tone) !== ink.color) setTone(hsv(ink.color));
    setDraft(undefined);
  }
  const hex = rgb(tone);
  const apply = (value: string) => {
    setDraft(undefined);
    if (!/^#?[\da-f]{6}$/i.test(value)) return;
    const color = ('#' + value.replace('#', '')).toUpperCase();
    setTone(hsv(color));
    sendAction('ink', { color });
  };
  function drag(hue: boolean) {
    const sample = (event: PointerEvent<HTMLDivElement>, done: boolean) => {
      const rect = event.currentTarget.getBoundingClientRect();
      const x = Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width));
      const y = Math.min(1, Math.max(0, (event.clientY - rect.top) / rect.height));
      const next = hue ? { ...tone, h: x * 360 } : { ...tone, s: x, v: 1 - y };
      setTone(next);
      if (done) sendAction('ink', { color: rgb(next) });
    };
    return {
      onPointerDown: (event: PointerEvent<HTMLDivElement>) => {
        event.currentTarget.setPointerCapture(event.pointerId);
        sample(event, false);
      },
      onPointerMove: (event: PointerEvent<HTMLDivElement>) => {
        if (event.currentTarget.hasPointerCapture(event.pointerId)) sample(event, false);
      },
      onPointerUp: (event: PointerEvent<HTMLDivElement>) => sample(event, true),
      onPointerCancel: () => setTone(hsv(ink.color)),
    };
  }
  const cursor = { position: 'absolute' as const, transform: 'translate(-50%, -50%)',
    border: '2px solid white', outline: '1px solid black', pointerEvents: 'none' as const };
  return (
    <div className="swk-stack">
      <div {...drag(false)} title={ink.plane} style={{ position: 'relative', height: 110, cursor: 'crosshair',
        touchAction: 'none', background: 'linear-gradient(transparent, black), linear-gradient(to right, white, hsl(' + tone.h + ' 100% 50%))' }}>
        <span style={{ ...cursor, top: (1 - tone.v) * 100 + '%', left: tone.s * 100 + '%', width: 9, height: 9 }} />
      </div>
      <div {...drag(true)} title={ink.hue} style={{ position: 'relative', height: 16, cursor: 'ew-resize', touchAction: 'none',
        background: 'linear-gradient(to right,red,yellow,lime,cyan,blue,magenta,red)' }}>
        <span style={{ ...cursor, top: '50%', left: tone.h / 3.6 + '%', width: 5, height: 18 }} />
      </div>
      <div className="swk-row">
        <span title={ink.current} style={{ width: 24, height: 24, background: hex }} />
        <div className="swk-grow" title={ink.hex} onBlur={() => draft != null && apply(draft)}
          onKeyDown={event => { if (event.key === 'Enter' && draft != null) apply(draft); }}>
          <Input size="small" value={draft ?? hex} onChange={setDraft} />
        </div>
        <Button size="small" title={ink.revert} onClick={() => apply(ink.reference)}>
          <span style={{ width: 20, height: 14, display: 'block', background: ink.reference }} />
        </Button>
      </div>
    </div>
  );
}
