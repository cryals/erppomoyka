import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Label, Range, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface GasFilterGasEntry {
  id: string;
  name: string;
  abbr: string;
  color: string;
}

export interface GasFilterState {
  title: string;
  enabled: boolean;
  rate: number;
  maxRate: number;
  currentGasId: string;
  currentGasName: string;
  gases: GasFilterGasEntry[];
}

export function GasFilterView({ data, lang }: { data: GasFilterState; lang: SwkLang }) {
  const [optOn, setOptOn] = useState(data.enabled);
  const [optRate, setOptRate] = useState(data.rate);
  const [textRate, setTextRate] = useState(String(Math.round(data.rate * 10) / 10));
  const [optGasId, setOptGasId] = useState(data.currentGasId);

  useEffect(() => {
    setOptOn(data.enabled);
  }, [data.enabled]);

  useEffect(() => {
    setOptRate(data.rate);
    setTextRate(String(Math.round(data.rate * 10) / 10));
  }, [data.rate]);

  useEffect(() => {
    setOptGasId(data.currentGasId);
  }, [data.currentGasId]);

  const max = Math.max(1, data.maxRate);

  const applyRate = (next: number) => {
    const clamped = Math.max(0, Math.min(max, Math.round(next * 10) / 10));
    setOptRate(clamped);
    setTextRate(String(clamped));
    sendAction('setRate', { rate: clamped });
  };

  const commitText = () => {
    const parsed = Number.parseFloat(textRate.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      applyRate(parsed);
    } else {
      setTextRate(String(Math.round(optRate * 10) / 10));
    }
  };

  const selectGas = (id: string) => {
    setOptGasId(id);
    sendAction('selectGas', { id });
  };

  return (
    <div className="swk-stack" style={{ gap: 8, height: '100%' }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'atmosTransferRate')}</span>
            <Label size="small" variant={optGasId ? 'primary' : 'default'} icon="filter_alt">
              {data.currentGasName || tr(lang, 'atmosGasNone')}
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

        <Range
          min={0}
          max={max}
          step={1}
          value={optRate}
          onChange={applyRate}
          formatValue={(v) => `${Math.round(v)} L/s`}
        />

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div style={{ width: 120 }}>
            <Input
              size="small"
              type="number"
              value={textRate}
              onChange={(raw) => {
                setTextRate(raw);
                const parsed = Number.parseFloat(raw.replace(',', '.'));
                if (Number.isFinite(parsed)) {
                  const clamped = Math.max(0, Math.min(max, Math.round(parsed * 10) / 10));
                  setOptRate(clamped);
                  sendAction('setRate', { rate: clamped });
                }
              }}
            />
          </div>
          <ButtonGroup>
            <Button size="small" disabled={optRate <= 0} onClick={() => applyRate(0)}>
              MIN
            </Button>
            <Button size="small" onClick={() => applyRate(Math.round(max * 0.5))}>
              50%
            </Button>
            <Button size="small" disabled={optRate >= max} onClick={() => applyRate(max)}>
              MAX
            </Button>
          </ButtonGroup>
        </div>
      </Section>

      <Section size="xsmall" className="swk-panel swk-grow">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'atmosFilteredGas')}</span>
          <Button
            size="small"
            variant={!optGasId ? 'primary' : 'default'}
            selected={!optGasId}
            onClick={() => selectGas('')}
          >
            {tr(lang, 'atmosGasNone')}
          </Button>
        </div>

        <div className="swk-gf__grid">
          {data.gases.map((gas) => {
            const selected = optGasId === gas.id;
            return (
              <Button
                key={gas.id}
                size="small"
                selected={selected}
                title={gas.name}
                onClick={() => selectGas(gas.id)}
              >
                <span className="swk-row">
                  <span className="swk-gf__swatch" style={{ backgroundColor: gas.color }} />
                  <span className="swk-gf__name">{gas.name}</span>
                  {gas.abbr && <span className="swk-gf__abbr swk-mono">{gas.abbr}</span>}
                </span>
              </Button>
            );
          })}
        </div>
      </Section>
    </div>
  );
}
