import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Label, Range, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface GasThermoState {
  title: string;
  isHeater: boolean;
  enabled: boolean;
  targetTemp: number;
  minTemp: number;
  maxTemp: number;
  roomTemp: number;
  t0c: number;
}

export function GasThermoView({ data, lang }: { data: GasThermoState; lang: SwkLang }) {
  const [optOn, setOptOn] = useState(data.enabled);
  const [optTemp, setOptTemp] = useState(data.targetTemp);
  const [tempText, setTempText] = useState(data.targetTemp.toFixed(1));

  useEffect(() => {
    setOptOn(data.enabled);
  }, [data.enabled]);

  useEffect(() => {
    setOptTemp(data.targetTemp);
    setTempText(data.targetTemp.toFixed(1));
  }, [data.targetTemp]);

  const min = data.minTemp;
  const max = Math.max(min + 1, data.maxTemp);
  const celsius = optTemp - data.t0c;

  const applyTemp = (nextK: number) => {
    const clamped = Math.max(min, Math.min(max, Math.round(nextK * 10) / 10));
    setOptTemp(clamped);
    setTempText(clamped.toFixed(1));
    sendAction('setTemp', { temp: clamped });
  };

  const commitText = () => {
    const parsed = Number.parseFloat(tempText.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      applyTemp(parsed);
    } else {
      setTempText(optTemp.toFixed(1));
    }
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8 }}>
            <Label
              size="small"
              variant={data.isHeater ? 'warning' : 'primary'}
              icon={data.isHeater ? 'local_fire_department' : 'ac_unit'}
            >
              {data.isHeater ? tr(lang, 'thermoHeater') : tr(lang, 'thermoFreezer')}
            </Label>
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
      </Section>

      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'thermoTarget')}</span>
          <span className="swk-mono swk-thermo__readout">
            <strong>{optTemp.toFixed(1)} K</strong>
            <span className="swk-item__sub"> ({celsius >= 0 ? '+' : ''}{celsius.toFixed(1)} °C)</span>
          </span>
        </div>

        <Range
          min={Math.round(min)}
          max={Math.round(max)}
          step={1}
          value={optTemp}
          onChange={applyTemp}
          formatValue={(v) => `${v.toFixed(1)} K`}
        />

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div style={{ width: 112 }}>
            <Input
              size="small"
              type="number"
              value={tempText}
              onChange={(raw) => {
                setTempText(raw);
                const parsed = Number.parseFloat(raw.replace(',', '.'));
                if (Number.isFinite(parsed)) {
                  const clamped = Math.max(min, Math.min(max, Math.round(parsed * 10) / 10));
                  setOptTemp(clamped);
                  sendAction('setTemp', { temp: clamped });
                }
              }}
            />
          </div>
          <ButtonGroup>
            <Button size="small" disabled={optTemp <= min + 0.1} onClick={() => applyTemp(min)}>
              MIN ({Math.round(min)} K)
            </Button>
            <Button size="small" onClick={() => applyTemp(data.roomTemp)}>
              20 °C
            </Button>
            <Button size="small" disabled={optTemp >= max - 0.1} onClick={() => applyTemp(max)}>
              MAX ({Math.round(max)} K)
            </Button>
          </ButtonGroup>
        </div>
      </Section>
    </div>
  );
}
