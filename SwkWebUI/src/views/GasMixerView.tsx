import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Label, Range, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface GasMixerState {
  title: string;
  enabled: boolean;
  targetPressure: number;
  maxPressure: number;
  oneAtm: number;
  node1Percent: number;
}

export function GasMixerView({ data, lang }: { data: GasMixerState; lang: SwkLang }) {
  const [optOn, setOptOn] = useState(data.enabled);
  const [optPressure, setOptPressure] = useState(data.targetPressure);
  const [pressureText, setPressureText] = useState(String(Math.round(data.targetPressure)));
  const [optNode1, setOptNode1] = useState(data.node1Percent);

  useEffect(() => {
    setOptOn(data.enabled);
  }, [data.enabled]);

  useEffect(() => {
    setOptPressure(data.targetPressure);
    setPressureText(String(Math.round(data.targetPressure)));
  }, [data.targetPressure]);

  useEffect(() => {
    setOptNode1(data.node1Percent);
  }, [data.node1Percent]);

  const maxP = Math.max(1, data.maxPressure);
  const node1 = Math.round(Math.max(0, Math.min(100, optNode1)));
  const node2 = 100 - node1;

  const applyPressure = (next: number) => {
    const clamped = Math.max(0, Math.min(maxP, Math.round(next)));
    setOptPressure(clamped);
    setPressureText(String(clamped));
    sendAction('setPressure', { pressure: clamped });
  };

  const commitPressure = () => {
    const parsed = Number.parseFloat(pressureText.replace(',', '.'));
    if (Number.isFinite(parsed)) {
      applyPressure(parsed);
    } else {
      setPressureText(String(Math.round(optPressure)));
    }
  };

  const applyRatio = (nextNode1: number) => {
    const clamped = Math.max(0, Math.min(100, Math.round(nextNode1)));
    setOptNode1(clamped);
    sendAction('setRatio', { node1: clamped });
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'atmosOutputPressure')}</span>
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

        <Range
          min={0}
          max={maxP}
          step={10}
          value={optPressure}
          onChange={applyPressure}
          formatValue={(v) => `${Math.round(v)} kPa`}
        />

        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div style={{ width: 120 }}>
            <Input
              size="small"
              type="number"
              value={pressureText}
              onChange={(raw) => {
                setPressureText(raw);
                const parsed = Number.parseFloat(raw.replace(',', '.'));
                if (Number.isFinite(parsed)) {
                  const clamped = Math.max(0, Math.min(maxP, Math.round(parsed)));
                  setOptPressure(clamped);
                  sendAction('setPressure', { pressure: clamped });
                }
              }}
            />
          </div>
          <ButtonGroup>
            <Button size="small" disabled={optPressure <= 0} onClick={() => applyPressure(0)}>
              MIN
            </Button>
            <Button size="small" onClick={() => applyPressure(Math.round(data.oneAtm))}>
              101 kPa
            </Button>
            <Button size="small" disabled={optPressure >= maxP} onClick={() => applyPressure(maxP)}>
              MAX
            </Button>
          </ButtonGroup>
        </div>
      </Section>

      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'atmosMixRatio')}</span>
          <div className="swk-row" style={{ gap: 10 }}>
            <span className="swk-mono swk-gm__n1">
              {tr(lang, 'atmosNode1')}: <strong>{node1}%</strong>
            </span>
            <span className="swk-mono swk-gm__n2">
              {tr(lang, 'atmosNode2')}: <strong>{node2}%</strong>
            </span>
          </div>
        </div>

        {/* Dual-color live proportion bar */}
        <div className="swk-gm__bar">
          <div className="swk-gm__bar-n1" style={{ width: `${node1}%` }} />
          <div className="swk-gm__bar-n2" style={{ width: `${node2}%` }} />
        </div>

        <Range
          min={0}
          max={100}
          step={1}
          value={node1}
          onChange={applyRatio}
          formatValue={(v) => `${Math.round(v)}% / ${100 - Math.round(v)}%`}
        />

        <ButtonGroup fullWidth>
          <Button size="small" selected={node1 === 0} onClick={() => applyRatio(0)}>
            0 / 100
          </Button>
          <Button size="small" selected={node1 === 50} onClick={() => applyRatio(50)}>
            50 / 50
          </Button>
          <Button size="small" selected={node1 === 79} onClick={() => applyRatio(79)}>
            79 / 21
          </Button>
          <Button size="small" selected={node1 === 100} onClick={() => applyRatio(100)}>
            100 / 0
          </Button>
        </ButtonGroup>
      </Section>
    </div>
  );
}
