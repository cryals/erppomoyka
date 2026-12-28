import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Label, Range, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface GasPumpState {
  title: string;
  mode: 'pressure' | 'volume';
  unit: string;
  enabled: boolean;
  value: number;
  maxValue: number;
  oneAtm: number;
}

export function GasPumpView({ data, lang }: { data: GasPumpState; lang: SwkLang }) {
  const [optOn, setOptOn] = useState(data.enabled);
  const [optVal, setOptVal] = useState(data.value);
  const [textVal, setTextVal] = useState(String(Math.round(data.value * 10) / 10));

  useEffect(() => {
    setOptOn(data.enabled);
  }, [data.enabled]);

  useEffect(() => {
    setOptVal(data.value);
    setTextVal(String(Math.round(data.value * 10) / 10));
  }, [data.value]);

  const isPressure = data.mode === 'pressure';
  const max = Math.max(1, data.maxValue);
  const step = isPressure ? 10 : 1;

  const applyValue = (next: number) => {
    const clamped = Math.max(0, Math.min(max, Math.round(next * 10) / 10));
    setOptVal(clamped);
    setTextVal(String(clamped));
    sendAction('setValue', { value: clamped });
  };

  const commitText = () => {
    const parsed = Number.parseFloat(textVal.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      applyValue(parsed);
    } else {
      setTextVal(String(Math.round(optVal * 10) / 10));
    }
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'atmosPower')}</span>
            <Label size="small" variant={optOn ? 'success' : 'default'} icon={optOn ? 'bolt' : 'power_off'}>
              {optOn ? tr(lang, 'batOn') : tr(lang, 'batOff')}
            </Label>
          </div>
          <Button
            size="small"
            variant={optOn ? 'primary' : 'danger'}
            selected={optOn}
            icon="power_settings_new"
            onClick={() => {
              const next = !optOn;
              setOptOn(next);
              sendAction('toggle', { enabled: next });
            }}
          >
            {optOn ? tr(lang, 'batOn') : tr(lang, 'batOff')}
          </Button>
        </div>
      </Section>

      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">
            {isPressure ? tr(lang, 'atmosOutputPressure') : tr(lang, 'atmosTransferRate')}
          </span>
          <span className="swk-mono swk-item__sub">
            {Math.round(optVal * 10) / 10} / {Math.round(max)} {data.unit}
          </span>
        </div>

        <Range
          min={0}
          max={max}
          step={step}
          value={optVal}
          onChange={applyValue}
          formatValue={(v) => `${Math.round(v)} ${data.unit}`}
        />

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div style={{ width: 120 }}>
            <Input
              size="small"
              type="number"
              value={textVal}
              onChange={(raw) => {
                setTextVal(raw);
                const parsed = Number.parseFloat(raw.replace(',', '.'));
                if (Number.isFinite(parsed)) {
                  const clamped = Math.max(0, Math.min(max, Math.round(parsed * 10) / 10));
                  setOptVal(clamped);
                  sendAction('setValue', { value: clamped });
                }
              }}
            />
          </div>
          <ButtonGroup>
            <Button size="small" disabled={optVal <= 0} onClick={() => applyValue(0)}>
              MIN
            </Button>
            {isPressure ? (
              <Button size="small" onClick={() => applyValue(Math.round(data.oneAtm))}>
                101 kPa
              </Button>
            ) : (
              <Button size="small" onClick={() => applyValue(Math.round(max * 0.5))}>
                50%
              </Button>
            )}
            <Button size="small" disabled={optVal >= max} onClick={() => applyValue(max)}>
              MAX
            </Button>
          </ButtonGroup>
        </div>
      </Section>
    </div>
  );
}
