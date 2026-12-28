import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Label, Progress, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface SpaceHeaterOption {
  id: number;
  key: string;
  label: string;
}

export interface SpaceHeaterState {
  title: string;
  enabled: boolean;
  mode: number;
  powerLevel: number;
  targetTemp: number;
  minTemp: number;
  maxTemp: number;
  t0c: number;
  step: number;
  modes: SpaceHeaterOption[];
  powerLevels: SpaceHeaterOption[];
}

export function SpaceHeaterView({ data, lang }: { data: SpaceHeaterState; lang: SwkLang }) {
  const [optOn, setOptOn] = useState(data.enabled);
  const [optMode, setOptMode] = useState(data.mode);
  const [optPower, setOptPower] = useState(data.powerLevel);

  useEffect(() => {
    setOptOn(data.enabled);
  }, [data.enabled]);

  useEffect(() => {
    setOptMode(data.mode);
  }, [data.mode]);

  useEffect(() => {
    setOptPower(data.powerLevel);
  }, [data.powerLevel]);

  const celsius = Math.round((data.targetTemp - data.t0c) * 10) / 10;
  const minC = Math.round(data.minTemp - data.t0c);
  const maxC = Math.round(data.maxTemp - data.t0c);
  const canInc = data.targetTemp + data.step <= data.maxTemp + 0.01;
  const canDec = data.targetTemp - data.step >= data.minTemp - 0.01;

  const modeIcon = (key: string) => {
    if (key.includes('heat')) return 'local_fire_department';
    if (key.includes('cool')) return 'ac_unit';
    return 'thermostat_auto';
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'atmosPower')}</span>
            <Label size="small" variant={optOn ? 'success' : 'default'}>
              {optOn ? tr(lang, 'batOn') : tr(lang, 'batOff')}
            </Label>
          </div>
          <Button
            size="small"
            variant={optOn ? 'primary' : 'danger'}
            selected={optOn}
            icon="power_settings_new"
            onClick={() => {
              setOptOn((v) => !v);
              sendAction('toggle');
            }}
          >
            {optOn ? tr(lang, 'batOn') : tr(lang, 'batOff')}
          </Button>
        </div>

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <span className="swk-panel__title">{tr(lang, 'heaterMode')}</span>
          <ButtonGroup>
            {data.modes.map((m) => (
              <Button
                key={m.id}
                size="small"
                icon={modeIcon(m.key)}
                variant={optMode === m.id ? 'primary' : 'default'}
                selected={optMode === m.id}
                onClick={() => {
                  setOptMode(m.id);
                  sendAction('setMode', { mode: m.id });
                }}
              >
                {m.label}
              </Button>
            ))}
          </ButtonGroup>
        </div>
      </Section>

      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'heaterThermostat')}</span>
          <span className="swk-mono swk-item__sub">
            {minC} °C .. {maxC} °C
          </span>
        </div>

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <Button
            size="small"
            icon="remove"
            disabled={!canDec}
            onClick={() => sendAction('deltaTemp', { delta: -data.step })}
          >
            -{data.step}°
          </Button>

          <div className="swk-stack" style={{ alignItems: 'center', gap: 1 }}>
            <span className="swk-mono swk-bat__big">{celsius} °C</span>
            <span className="swk-mono swk-item__sub">{data.targetTemp.toFixed(1)} K</span>
          </div>

          <Button
            size="small"
            icon="add"
            disabled={!canInc}
            onClick={() => sendAction('deltaTemp', { delta: data.step })}
          >
            +{data.step}°
          </Button>
        </div>

        <Progress
          value={Math.max(0, data.targetTemp - data.minTemp)}
          max={Math.max(1, data.maxTemp - data.minTemp)}
          variant={celsius > 30 ? 'warning' : celsius < 10 ? 'primary' : 'success'}
          size="small"
        />
      </Section>

      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{tr(lang, 'heaterPowerLevel')}</span>
        <ButtonGroup fullWidth>
          {data.powerLevels.map((p) => (
            <Button
              key={p.id}
              size="small"
              variant={optPower === p.id ? 'primary' : 'default'}
              selected={optPower === p.id}
              onClick={() => {
                setOptPower(p.id);
                sendAction('setPowerLevel', { powerLevel: p.id });
              }}
            >
              {p.label}
            </Button>
          ))}
        </ButtonGroup>
      </Section>
    </div>
  );
}
