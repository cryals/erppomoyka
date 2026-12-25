import { useEffect, useState } from 'react';
import { Alert, Button, ButtonGroup, Label, Progress, Range } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface PortableGeneratorState {
  title: string;
  spriteKey: string;
  anchored: boolean;
  unanchoredText: string;
  starting: boolean;
  startProgress: number;
  on: boolean;
  statusKind: 'running' | 'starting' | 'stopped';
  statusText: string;
  targetKw: number;
  maxKw: number;
  optimalKw: number;
  efficiencyText: string;
  etaText: string;
  fuelFraction: number;
  fuelLeft: number;
  canSwitchVoltage: boolean;
  currentVoltageLabel: string;
  nextVoltageLabel: string;
  clogged: boolean;
  cloggedText: string;
  networkConnected: boolean;
  networkGood: boolean;
  networkStatsText: string;
}

export function PortableGeneratorView({ data, lang }: { data: PortableGeneratorState; lang: SwkLang }) {
  const sprites = useSprites();
  const [optKw, setOptKw] = useState(data.targetKw);

  useEffect(() => {
    setOptKw(data.targetKw);
  }, [data.targetKw]);

  const spriteVer = data.spriteKey ? sprites.entities[data.spriteKey] : undefined;
  const maxKw = Math.max(1, data.maxKw);

  const applyKw = (kw: number) => {
    const clamped = Math.max(0, Math.min(maxKw, Math.round(kw)));
    setOptKw(clamped);
    sendAction('setPower', { kw: clamped });
  };

  const statusVariant =
    data.statusKind === 'running'
      ? 'success'
      : data.statusKind === 'starting'
        ? 'warning'
        : 'default';

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      {!data.anchored && (
        <Alert variant="warning">{data.unanchoredText}</Alert>
      )}
      {data.clogged && (
        <Alert variant="danger">{data.cloggedText}</Alert>
      )}

      {/* Header: Sprite + Status + Start/Stop */}
      <div className="swk-panel">
        <div className="swk-row swk-row--between" style={{ gap: 10 }}>
          <div className="swk-row" style={{ gap: 10, minWidth: 0 }}>
            <div className="swk-sprite-box" style={{ width: 52, height: 52 }}>
              {data.spriteKey && spriteVer ? (
                <img
                  className="swk-sprite-img"
                  src={entitySpriteUrl(data.spriteKey, spriteVer)}
                  alt={data.title}
                  width={46}
                  height={46}
                />
              ) : null}
            </div>
            <div className="swk-stack" style={{ gap: 4 }}>
              <div className="swk-row" style={{ gap: 6 }}>
                <Label size="small" variant={statusVariant} icon={data.on ? 'bolt' : 'power_off'}>
                  {data.statusText.replace(/:+\s*$/, '')}
                </Label>
                <Label
                  size="small"
                  variant={!data.networkConnected ? 'default' : data.networkGood ? 'success' : 'warning'}
                  icon="electrical_services"
                >
                  {data.networkStatsText}
                </Label>
              </div>
              <span className="swk-mono swk-item__sub">
                {tr(lang, 'genEfficiency')}: <strong>{data.efficiencyText}</strong> · {data.etaText}
              </span>
            </div>
          </div>

          {data.anchored && (
            data.starting ? (
              <div style={{ width: 120 }}>
                <Progress value={data.startProgress * 100} max={100} variant="warning" size="medium" />
              </div>
            ) : data.on ? (
              <Button size="small" variant="danger" icon="stop" onClick={() => sendAction('stop')}>
                {tr(lang, 'genStop')}
              </Button>
            ) : (
              <Button
                size="small"
                variant="primary"
                className="swk-btn--positive-fill"
                icon="play_arrow"
                onClick={() => sendAction('start')}
              >
                {tr(lang, 'genStart')}
              </Button>
            )
          )}
        </div>
      </div>

      {/* Target Power Output */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'genTargetPower')}</span>
          <span className="swk-mono">
            <strong>{optKw} kW</strong>
            <span className="swk-item__sub"> / {maxKw} kW</span>
          </span>
        </div>

        <Range
          min={0}
          max={maxKw}
          step={1}
          value={optKw}
          onChange={applyKw}
          formatValue={(v) => `${Math.round(v)} kW`}
        />

        <ButtonGroup fullWidth>
          <Button size="small" disabled={optKw <= 0} onClick={() => applyKw(0)}>
            0 kW
          </Button>
          <Button size="small" disabled={optKw <= 0} onClick={() => applyKw(optKw - 5)}>
            -5
          </Button>
          <Button size="small" selected={optKw === data.optimalKw} onClick={() => applyKw(data.optimalKw)}>
            {tr(lang, 'genOptimal')} ({data.optimalKw} kW)
          </Button>
          <Button size="small" disabled={optKw >= maxKw} onClick={() => applyKw(optKw + 5)}>
            +5
          </Button>
          <Button size="small" disabled={optKw >= maxKw} onClick={() => applyKw(maxKw)}>
            MAX
          </Button>
        </ButtonGroup>
      </div>

      {/* Fuel + Output Voltage */}
      <div className="swk-grid-2">
        <div className="swk-panel" style={{ gap: 6 }}>
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'genFuel')}</span>
            <span className="swk-mono">
              <strong>{data.fuelLeft}</strong> {tr(lang, 'genSheets')}
            </span>
          </div>
          <Progress
            value={data.fuelFraction * 100}
            max={100}
            variant={data.fuelLeft > 0 ? 'primary' : 'warning'}
            size="small"
          />
          <Button
            size="small"
            fullWidth
            icon="eject"
            disabled={data.fuelLeft <= 0}
            onClick={() => sendAction('ejectFuel')}
          >
            {tr(lang, 'chemEjectBeaker')}
          </Button>
        </div>

        <div className="swk-panel" style={{ gap: 6, justifyContent: 'space-between' }}>
          <span className="swk-panel__title">{tr(lang, 'genOutputVoltage')}</span>
          {data.canSwitchVoltage ? (
            <>
              <span className="swk-mono swk-item__sub">{data.currentVoltageLabel}</span>
              <Button
                size="small"
                fullWidth
                icon="swap_horiz"
                disabled={data.on}
                onClick={() => sendAction('switchOutput')}
              >
                {data.nextVoltageLabel}
              </Button>
            </>
          ) : (
            <span className="swk-item__sub">{data.networkStatsText}</span>
          )}
        </div>
      </div>
    </div>
  );
}
