import { useEffect, useRef, useState } from 'react';
import { Button, ButtonGroup, Input, Label } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface SolarControlState {
  title: string;
  seq: number;
  outputPower: number;
  sunAngleDeg: number;
  panelRotationDeg: number;
  panelVelocityDegPerMin: number;
}

function normDeg(deg: number): number {
  const m = ((deg % 360) + 360) % 360;
  return Math.round(m * 10) / 10;
}

function formatWatts(w: number): string {
  if (w >= 1_000_000) return `${(w / 1_000_000).toFixed(2)} MW`;
  if (w >= 1_000) return `${(w / 1_000).toFixed(1)} kW`;
  return `${Math.round(w)} W`;
}

export function SolarControlView({ data, lang }: { data: SolarControlState; lang: SwkLang }) {
  const [rotText, setRotText] = useState(data.panelRotationDeg.toFixed(1));
  const [velText, setVelText] = useState(data.panelVelocityDegPerMin.toFixed(1));
  const [liveDeg, setLiveDeg] = useState(data.panelRotationDeg);
  const rotFocusedRef = useRef(false);
  const velFocusedRef = useRef(false);
  const anchorRef = useRef({ deg: data.panelRotationDeg, vel: data.panelVelocityDegPerMin, ts: performance.now() });

  useEffect(() => {
    anchorRef.current = {
      deg: data.panelRotationDeg,
      vel: data.panelVelocityDegPerMin,
      ts: performance.now(),
    };
    setLiveDeg(data.panelRotationDeg);
    if (!rotFocusedRef.current) setRotText(data.panelRotationDeg.toFixed(1));
    if (!velFocusedRef.current) setVelText(data.panelVelocityDegPerMin.toFixed(1));
  }, [data.seq, data.panelRotationDeg, data.panelVelocityDegPerMin]);

  // Smooth client-side panel rotation prediction (mirrors SS14 SolarControlNotARadar)
  useEffect(() => {
    if (Math.abs(data.panelVelocityDegPerMin) < 0.001) return;
    let raf = 0;
    const tick = () => {
      const elapsedSec = (performance.now() - anchorRef.current.ts) / 1000;
      const deg = anchorRef.current.deg + (anchorRef.current.vel / 60) * elapsedSec;
      setLiveDeg(deg);
      raf = requestAnimationFrame(tick);
    };
    raf = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(raf);
  }, [data.seq, data.panelVelocityDegPerMin]);

  const commitRotation = () => {
    const parsed = Number.parseFloat(rotText.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      sendAction('setRotation', { deg: parsed });
    } else {
      setRotText(data.panelRotationDeg.toFixed(1));
    }
  };

  const commitVelocity = () => {
    const parsed = Number.parseFloat(velText.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      sendAction('setVelocity', { degPerMin: parsed });
    } else {
      setVelText(data.panelVelocityDegPerMin.toFixed(1));
    }
  };

  // Match SS14 SolarControlNotARadar geometry:
  // rotMul = (1, -1), rotOfs = -90deg -> rad = (deg - 90) * PI/180; x = cos(rad), y = -sin(rad)
  const R = 104;
  const cx = 120;
  const cy = 120;
  const toVec = (deg: number) => {
    const rad = ((deg - 90) * Math.PI) / 180;
    return { x: Math.cos(rad) * R, y: -Math.sin(rad) * R };
  };

  const panelVec = toVec(liveDeg);
  const ortho = { x: panelVec.y, y: -panelVec.x };
  const sunVec = toVec(data.sunAngleDeg);

  return (
    <div className="swk-solar">
      <div className="swk-solar__controls">
        <div className="swk-panel" style={{ gap: 6 }}>
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'solarOutput')}</span>
            <Label size="small" variant={data.outputPower > 0 ? 'success' : 'warning'} icon="wb_sunny">
              {formatWatts(data.outputPower)}
            </Label>
          </div>
          <div className="swk-row swk-row--between">
            <span className="swk-item__sub">{tr(lang, 'solarSunAngle')}</span>
            <span className="swk-mono" style={{ fontWeight: 600 }}>
              {normDeg(data.sunAngleDeg).toFixed(1)}°
            </span>
          </div>
          <div className="swk-row swk-row--between">
            <span className="swk-item__sub">{tr(lang, 'solarPanelAngle')}</span>
            <span className="swk-mono" style={{ fontWeight: 600 }}>
              {normDeg(liveDeg).toFixed(1)}°
            </span>
          </div>
        </div>

        <div className="swk-panel" style={{ gap: 8 }}>
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'solarPanelAngle')} (°)</span>
            <Button
              size="small"
              variant="primary"
              icon="my_location"
              onClick={() => sendAction('alignSun')}
            >
              {tr(lang, 'solarAlignSun')}
            </Button>
          </div>

          <form
            className="swk-row"
            style={{ gap: 6 }}
            onSubmit={(e) => {
              e.preventDefault();
              commitRotation();
            }}
            onFocus={() => { rotFocusedRef.current = true; }}
            onBlur={() => { rotFocusedRef.current = false; }}
          >
            <div className="swk-grow">
              <Input
                size="small"
                type="number"
                value={rotText}
                onChange={(raw) => setRotText(raw)}
              />
            </div>
            <Button size="small" onClick={commitRotation}>{tr(lang, 'adminApply')}</Button>
          </form>

          <ButtonGroup fullWidth>
            {[0, 90, 180, 270].map((d) => (
              <Button key={d} size="small" onClick={() => sendAction('setRotation', { deg: d })}>
                {d}°
              </Button>
            ))}
          </ButtonGroup>
        </div>

        <div className="swk-panel" style={{ gap: 8 }}>
          <span className="swk-panel__title">{tr(lang, 'solarVelocity')} (°/m)</span>
          <form
            className="swk-row"
            style={{ gap: 6 }}
            onSubmit={(e) => {
              e.preventDefault();
              commitVelocity();
            }}
            onFocus={() => { velFocusedRef.current = true; }}
            onBlur={() => { velFocusedRef.current = false; }}
          >
            <div className="swk-grow">
              <Input
                size="small"
                type="number"
                value={velText}
                onChange={(raw) => setVelText(raw)}
              />
            </div>
            <Button size="small" onClick={commitVelocity}>{tr(lang, 'adminApply')}</Button>
          </form>
          <ButtonGroup fullWidth>
            {[-60, -15, 0, 15, 60].map((v) => (
              <Button
                key={v}
                size="small"
                selected={Math.abs(data.panelVelocityDegPerMin - v) < 0.2}
                onClick={() => sendAction('setVelocity', { degPerMin: v })}
              >
                {v > 0 ? `+${v}` : v}
              </Button>
            ))}
          </ButtonGroup>
        </div>
      </div>

      {/* Solar Azimuth Radar Display */}
      <div className="swk-panel swk-solar__radar-wrap">
        <span className="swk-panel__title">{tr(lang, 'solarRadar')}</span>
        <svg className="swk-solar__radar" viewBox="0 0 240 240" width="240" height="240">
          <circle cx={cx} cy={cy} r={R + 2} fill="#0a0d14" stroke="var(--swk-border-default)" strokeWidth="1.5" />
          {[0.25, 0.5, 0.75].map((f) => (
            <circle key={f} cx={cx} cy={cy} r={R * f} fill="none" stroke="rgba(130,150,190,0.16)" strokeWidth="1" />
          ))}
          {[0, 45, 90, 135].map((a) => {
            const rad = (a * Math.PI) / 180;
            const dx = Math.cos(rad) * R;
            const dy = Math.sin(rad) * R;
            return (
              <line
                key={a}
                x1={cx - dx}
                y1={cy - dy}
                x2={cx + dx}
                y2={cy + dy}
                stroke="rgba(130,150,190,0.14)"
                strokeWidth="1"
              />
            );
          })}
          {/* Sun ray (yellow) */}
          <line
            x1={cx}
            y1={cy}
            x2={cx + sunVec.x}
            y2={cy + sunVec.y}
            stroke="#f5c842"
            strokeWidth="2.5"
            strokeLinecap="round"
          />
          <circle cx={cx + sunVec.x * 0.92} cy={cy + sunVec.y * 0.92} r="5" fill="#f5c842" />

          {/* Panel surface line (white) */}
          <line
            x1={cx - ortho.x * 0.78}
            y1={cy - ortho.y * 0.78}
            x2={cx + ortho.x * 0.78}
            y2={cy + ortho.y * 0.78}
            stroke="#e8edf8"
            strokeWidth="3.5"
            strokeLinecap="round"
          />
          {/* Panel facing normal vector */}
          <line
            x1={cx + panelVec.x * 0.15}
            y1={cy + panelVec.y * 0.15}
            x2={cx + panelVec.x * 0.78}
            y2={cy + panelVec.y * 0.78}
            stroke="#7ca6ff"
            strokeWidth="2"
            strokeDasharray="4 3"
          />
          <circle cx={cx} cy={cy} r="3.5" fill="#e8edf8" />
        </svg>
        <div className="swk-row" style={{ gap: 14, justifyContent: 'center' }}>
          <span className="swk-item__sub">
            <span className="swk-solar__dot" style={{ background: '#f5c842' }} /> {tr(lang, 'solarSun')}
          </span>
          <span className="swk-item__sub">
            <span className="swk-solar__dot" style={{ background: '#e8edf8' }} /> {tr(lang, 'solarPanels')}
          </span>
        </div>
      </div>
    </div>
  );
}
