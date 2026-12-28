import { useLayoutEffect, useRef, type PointerEvent } from 'react';
import { assetUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import type { WireEntry } from './WiresView';

const segments = 18;
const middle = segments / 2;
const spacing = 8;
const height = segments * spacing;
const clamp = (x: number, limit: number) => Math.max(-limit, Math.min(limit, x));

interface Grip {
  pointer: number;
  index: number;
  startX: number;
  startY: number;
  moved: boolean;
  x: number;
  y: number;
}

// Fixed contacts, flexible insulation. Splitting the middle link exposes two independent tips.
function createCable(bend: number, cut: boolean) {
  const points = Array.from({ length: segments + 1 }, (_, i) => {
    const y = spacing * i;
    const x = bend * Math.sin(Math.PI * i / segments);
    return { x, y, oldX: x, oldY: y };
  });
  let grip: Grip | null = null;
  let frame = 0;
  let last = 0;
  let accumulated = 0;
  let remaining = 0;
  let path: SVGPathElement;
  let copper: SVGPathElement;

  function step() {
    const held = grip?.moved ? grip.index : -1;
    for (let i = 1; i < segments; i++) {
      const p = points[i];
      const { x, y } = p;
      if (grip && held === i) {
        p.x = clamp(grip.x, 62);
        p.y = Math.max(4, Math.min(height - 4, grip.y));
      } else {
        const half = i < middle ? 1 : -1;
        const t = i / segments;
        const restX = cut ? half * bend * Math.sin(Math.PI * t) : bend * Math.sin(Math.PI * t);
        const restY = i * spacing - (cut ? half * 10 * Math.sin(Math.PI * t) : 0);
        p.x += clamp((x - p.oldX) * 0.94, 6) + (restX - x) * 0.038;
        p.y += clamp((y - p.oldY) * 0.94, 6) + (restY - y) * 0.055 + 0.075;
      }
      // Spread the pull along the insulation, without transferring force across a cut.
      if (grip && held >= 0 && held !== i && (!cut || (i < middle) === (held < middle))) {
        const weight = Math.max(0, 1 - Math.abs(i - held) / 4) ** 2;
        p.x += (clamp(grip.x, 62) - p.x) * weight * 0.53;
      }
      p.oldX = x;
      p.oldY = y;
    }

    // Alternate sweep direction to avoid bias towards either terminal.
    for (let pass = 0; pass < 6; pass++) {
      for (let i = 1; i < segments; i++) {
        if (i === held || (cut && (i === middle || i === middle - 1))) continue;
        const p = points[i];
        p.x += (points[i - 1].x + points[i + 1].x - 2 * p.x) * 0.09;
        p.y += (points[i - 1].y + points[i + 1].y - 2 * p.y) * 0.09;
      }
      for (let n = 0; n < segments; n++) {
        const i = pass % 2 ? segments - 1 - n : n;
        if (cut && i === middle - 1) continue;
        const a = points[i], b = points[i + 1];
        const dx = b.x - a.x, dy = b.y - a.y;
        const length = Math.hypot(dx, dy) || 0.001;
        const wa = i === 0 ? 0 : i === held ? 0.06 : 1;
        const wb = i + 1 === segments ? 0 : i + 1 === held ? 0.06 : 1;
        const rest = cut ? spacing - 1.15 : spacing;
        const correction = (length - rest) * (length > rest ? 0.9 : 0.035) / (length * (wa + wb));
        a.x += dx * wa * correction;
        a.y += dy * wa * correction;
        b.x -= dx * wb * correction;
        b.y -= dy * wb * correction;
      }
    }
  }

  function draw() {
    const coords = points.map(p => p.x.toFixed(2) + ' ' + p.y.toFixed(2));
    const curve = (start: number, end: number) => {
      let d = 'M' + coords[start];
      for (let i = start + 1; i < end; i++) {
        const a = points[i], b = points[i + 1];
        d += ' Q' + coords[i] + ' ' + ((a.x + b.x) / 2).toFixed(2) + ' ' + ((a.y + b.y) / 2).toFixed(2);
      }
      return d + ' L' + coords[end];
    };
    path.setAttribute('d', cut ? curve(0, middle - 1) + curve(middle, segments) : curve(0, segments));
    copper.setAttribute('d', cut ? 'M' + coords[middle - 1] + ' m0 3 l0 6 M' + coords[middle] + ' m0 -3 l0 -6' : '');
  }

  function animate(now: number) {
    frame = 0;
    accumulated += Math.min(50, now - last);
    last = now;
    while (accumulated >= 1000 / 120) {
      step();
      accumulated -= 1000 / 120;
      remaining--;
    }
    draw();
    if (remaining > 0) frame = requestAnimationFrame(animate);
  }

  function wake() {
    remaining = 135;
    if (frame) return;
    last = performance.now();
    frame = requestAnimationFrame(animate);
  }

  return {
    mount(line: SVGPathElement, tips: SVGPathElement) {
      path = line;
      copper = tips;
      for (let i = 0; i < 140; i++) step();
      draw();
      return () => {
        cancelAnimationFrame(frame);
        frame = 0;
        grip = null;
      };
    },
    update(next: boolean) {
      if (cut === next) return;
      cut = next;
      grip = null;
      if (document.documentElement.dataset.swkMotion === 'off') {
        for (let i = 0; i < 140; i++) step();
        draw();
        return;
      }
      points[middle - 1].oldY += cut ? 6 : -4;
      points[middle].oldY -= cut ? 6 : -4;
      wake();
    },
    down(e: PointerEvent<SVGSVGElement>) {
      if (grip || e.button !== 0 || !e.isPrimary) return;
      const rect = e.currentTarget.getBoundingClientRect();
      const y = (e.clientY - rect.top) * height / rect.height;
      const index = cut ? (y < (points[middle - 1].y + points[middle].y) / 2 ? middle - 1 : middle)
        : Math.max(1, Math.min(segments - 1, Math.round(y / spacing)));
      e.currentTarget.setPointerCapture(e.pointerId);
      grip = { pointer: e.pointerId, index, startX: e.clientX, startY: e.clientY, moved: false, x: 0, y };
    },
    move(e: PointerEvent<SVGSVGElement>) {
      if (!grip || e.pointerId !== grip.pointer) return;
      if (Math.hypot(e.clientX - grip.startX, e.clientY - grip.startY) < 5 && !grip.moved) return;
      const rect = e.currentTarget.getBoundingClientRect();
      grip.moved = true;
      grip.x = (e.clientX - rect.left) * 40 / rect.width - 20;
      grip.y = (e.clientY - rect.top) * height / rect.height;
      wake();
    },
    release(e: PointerEvent<SVGSVGElement>, cancelled = false) {
      if (!grip || e.pointerId !== grip.pointer) return false;
      const { moved, index, x, y } = grip;
      grip = null;
      if (moved) wake();
      const mate = points[index === middle ? middle - 1 : middle];
      return !cancelled && (!moved || (cut && Math.hypot(mate.x - x, mate.y - y) < 16));
    },
  };
}

export function WireCable({ wire, lang, bend }: { wire: WireEntry; lang: SwkLang; bend: number }) {
  const line = useRef<SVGPathElement>(null);
  const copper = useRef<SVGPathElement>(null);
  const simulation = useRef<ReturnType<typeof createCable> | null>(null);
  if (!simulation.current) simulation.current = createCable(bend, wire.isCut);
  const cable = simulation.current;
  useLayoutEffect(() => cable.mount(line.current!, copper.current!), [cable]);
  useLayoutEffect(() => cable.update(wire.isCut), [cable, wire.isCut]);

  const name = wire.colorName + ' (' + wire.letterName + ')';
  const action = tr(lang, wire.isCut ? 'wiresMend' : 'wiresCut') + ' · ' + name;
  const pulse = tr(lang, 'wiresPulse') + ' · ' + name;
  const activate = () => sendAction(wire.isCut ? 'mend' : 'cut', { id: wire.id });
  const contact = (
    <button className="swk-v-wire__pin" type="button" aria-label={pulse} title={pulse}
      onClick={() => sendAction('pulse', { id: wire.id })}>
      <span style={{ maskImage: 'url(' + assetUrl('/Textures/Interface/WireHacking/contact.svg.96dpi.png') + ')' }} />
    </button>
  );
  const id = 'cable-' + wire.id;
  return (
    <div className="swk-v-wire" title={name}>
      {contact}
      <svg viewBox="-20 0 40 144" preserveAspectRatio="none" className="swk-v-wire__lead"
        role="button" tabIndex={0} aria-label={action}
        onPointerDown={cable.down} onPointerMove={cable.move}
        onPointerUp={e => { cable.move(e); if (cable.release(e)) activate(); }}
        onLostPointerCapture={e => cable.release(e, true)} onPointerCancel={e => cable.release(e, true)}
        onKeyDown={e => {
          if (e.key !== 'Enter' && e.key !== ' ') return;
          e.preventDefault();
          if (!e.repeat) activate();
        }}>
        <title>{action}</title>
        <defs><path ref={line} id={id} /></defs>
        <g fill="none" strokeLinecap="round" strokeLinejoin="round">
          <use href={'#' + id} stroke="#09090c" strokeWidth="13" transform="translate(1 1)" />
          <use href={'#' + id} stroke="#777783" strokeWidth="10" />
          <use href={'#' + id} stroke={wire.colorHex} strokeWidth="9" />
          <use href={'#' + id} stroke="#000" opacity=".34" strokeWidth="2.6" transform="translate(2.9 0)" />
          <use href={'#' + id} stroke="#fff" opacity=".38" strokeWidth="1.6" transform="translate(-2.2 0)" />
          <path ref={copper} stroke="#ffb16b" strokeWidth="3.5" />
        </g>
      </svg>
      {contact}
      <span className="swk-v-wire__glyph">{wire.letter}</span>
    </div>
  );
}
