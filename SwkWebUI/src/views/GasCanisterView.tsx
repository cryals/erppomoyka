import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Label, Progress, Range, Section, Text } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface GasCanisterState {
  canisterLabel: string;
  canisterPressure: number;
  canisterPressureText: string;
  portConnected: boolean;
  portStatusText: string;
  canisterSpriteKey?: string;
  hasTank: boolean;
  tankLabel: string;
  tankPressure: number;
  tankPressureText: string;
  tankSpriteKey?: string;
  minReleasePressure: number;
  maxReleasePressure: number;
  defaultReleasePressure: number;
  releasePressure: number;
  valveOpen: boolean;
  safetyPressure: number;
  overpressure: number;
  safetyValveOpen: boolean;
}

function PressureGauge({
  pressure,
  safetyPressure,
  overpressure,
  text,
}: {
  pressure: number;
  safetyPressure: number;
  overpressure: number;
  text: string;
}) {
  const maxScale = Math.max(overpressure || 2000, safetyPressure * 1.25 || 1500, pressure * 1.1, 1000);
  const ratio = Math.min(1, Math.max(0, pressure / maxScale));
  const r = 42;
  const arcLen = Math.PI * r; // semicircle
  const filled = arcLen * ratio;
  const stroke =
    overpressure > 0 && pressure >= overpressure * 0.9
      ? 'var(--swk-danger)'
      : safetyPressure > 0 && pressure >= safetyPressure * 0.85
        ? 'var(--swk-warning)'
        : 'var(--swk-positive)';

  return (
    <div className="swk-can__gauge">
      <svg viewBox="0 0 110 66" width={110} height={66} aria-hidden="true">
        <path
          d="M 13 56 A 42 42 0 0 1 97 56"
          fill="none"
          stroke="var(--swk-border-default)"
          strokeWidth={8}
          strokeLinecap="butt"
        />
        <path
          d="M 13 56 A 42 42 0 0 1 97 56"
          fill="none"
          stroke={stroke}
          strokeWidth={8}
          strokeDasharray={`${filled} ${arcLen}`}
          strokeLinecap="butt"
        />
      </svg>
      <div className="swk-can__gauge-val swk-mono">{text}</div>
    </div>
  );
}

export function GasCanisterView({ data, lang }: { data: GasCanisterState; lang: SwkLang }) {
  const sprites = useSprites();
  const [optValve, setOptValve] = useState(data.valveOpen);
  const [optPressure, setOptPressure] = useState(data.releasePressure);
  const [inputText, setInputText] = useState(String(Math.round(data.releasePressure)));

  useEffect(() => {
    setOptValve(data.valveOpen);
  }, [data.valveOpen]);

  useEffect(() => {
    setOptPressure(data.releasePressure);
    setInputText(String(Math.round(data.releasePressure)));
  }, [data.releasePressure]);

  const canisterVer = data.canisterSpriteKey ? sprites.entities[data.canisterSpriteKey] : undefined;
  const tankVer = data.tankSpriteKey ? sprites.entities[data.tankSpriteKey] : undefined;

  const applyPressure = (val: number) => {
    const clamped = Math.max(data.minReleasePressure, Math.min(data.maxReleasePressure, val));
    const rounded = Math.round(clamped * 10) / 10;
    setOptPressure(rounded);
    setInputText(String(Math.round(rounded)));
    sendAction('setPressure', { pressure: rounded });
  };

  const toggleValve = (open: boolean) => {
    setOptValve(open);
    sendAction('setValve', { open });
  };

  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      {/* Top Canister Telemetry & Valve */}
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between" style={{ gap: 10 }}>
          <div className="swk-row" style={{ gap: 10, minWidth: 0 }}>
            <div className="swk-sprite-box" style={{ width: 52, height: 52 }}>
              {data.canisterSpriteKey && canisterVer ? (
                <img
                  className="swk-sprite-img"
                  src={entitySpriteUrl(data.canisterSpriteKey, canisterVer)}
                  alt={data.canisterLabel}
                  width={48}
                  height={48}
                />
              ) : null}
            </div>
            <div className="swk-stack" style={{ gap: 4, minWidth: 0 }}>
              <span className="swk-panel__title">{tr(lang, 'canStatus')}</span>
              <div className="swk-row swk-row--wrap" style={{ gap: 6 }}>
                <Label
                  size="small"
                  variant={data.portConnected ? 'success' : 'default'}
                  icon={data.portConnected ? 'link' : 'link_off'}
                >
                  {data.portStatusText}
                </Label>
                {data.safetyValveOpen && (
                  <Label size="small" variant="danger" icon="warning">
                    {tr(lang, 'canSafetyOpen')}
                  </Label>
                )}
              </div>
            </div>
          </div>

          <PressureGauge
            pressure={data.canisterPressure}
            safetyPressure={data.safetyPressure}
            overpressure={data.overpressure}
            text={data.canisterPressureText}
          />
        </div>
      </Section>

      {/* Release Regulator & Valve */}
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'canRegulator')}</span>
          <ButtonGroup>
            <Button
              size="small"
              variant={optValve ? (data.hasTank ? 'primary' : 'danger') : 'default'}
              selected={optValve}
              icon="lock_open"
              onClick={() => toggleValve(true)}
            >
              {tr(lang, 'canValveOpen')}
            </Button>
            <Button
              size="small"
              variant={!optValve ? 'primary' : 'default'}
              selected={!optValve}
              icon="lock"
              onClick={() => toggleValve(false)}
            >
              {tr(lang, 'canValveClosed')}
            </Button>
          </ButtonGroup>
        </div>

        <Range
          value={optPressure}
          min={data.minReleasePressure}
          max={Math.max(data.minReleasePressure + 1, data.maxReleasePressure)}
          step={1}
          unit=" kPa"
          variant={optValve ? (data.hasTank ? 'warning' : 'danger') : 'primary'}
          formatValue={(v) => `${Math.round(v)} kPa`}
          onChange={applyPressure}
        />

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div style={{ width: 112 }}>
            <Input
              size="small"
              type="number"
              value={inputText}
              onChange={(raw) => {
                setInputText(raw);
                const parsed = Number.parseFloat(raw);
                if (Number.isFinite(parsed)) {
                  const clamped = Math.max(data.minReleasePressure, Math.min(data.maxReleasePressure, parsed));
                  setOptPressure(clamped);
                  sendAction('setPressure', { pressure: clamped });
                }
              }}
            />
          </div>

          <ButtonGroup>
            <Button size="small" onClick={() => applyPressure(data.minReleasePressure)}>
              MIN
            </Button>
            <Button size="small" onClick={() => applyPressure(data.defaultReleasePressure)}>
              101 kPa
            </Button>
            <Button size="small" onClick={() => applyPressure(data.maxReleasePressure)}>
              MAX
            </Button>
          </ButtonGroup>
        </div>
      </Section>

      {/* Holding Tank */}
      <Section size="xsmall" className="swk-panel swk-grow swk-v-spread">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'canHoldingTank')}</span>
          <Button
            size="small"
            variant={optValve && data.hasTank ? 'danger' : 'default'}
            icon="upload"
            disabled={!data.hasTank}
            onClick={() => sendAction('ejectTank')}
          >
            {tr(lang, 'canEjectTank')}
          </Button>
        </div>

        {data.hasTank ? (
          <div className="swk-row" style={{ gap: 10 }}>
            <div className="swk-sprite-box" style={{ width: 46, height: 46 }}>
              {data.tankSpriteKey && tankVer ? (
                <img
                  className="swk-sprite-img"
                  src={entitySpriteUrl(data.tankSpriteKey, tankVer)}
                  alt={data.tankLabel}
                  width={42}
                  height={42}
                />
              ) : null}
            </div>
            <div className="swk-stack swk-grow" style={{ gap: 4 }}>
              <div className="swk-row swk-row--between">
                <span className="swk-item__name">{data.tankLabel}</span>
                <span className="swk-mono swk-item__sub">{data.tankPressureText}</span>
              </div>
              <Progress
                value={data.tankPressure}
                max={Math.max(1013.25, data.tankPressure * 1.15)}
                variant={data.tankPressure > 1000 ? 'warning' : 'primary'}
                size="small"
              />
            </div>
          </div>
        ) : (
          <Text as="div" variant="muted" align="center">{data.tankLabel}</Text>
        )}
      </Section>
    </div>
  );
}
