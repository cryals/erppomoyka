import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Progress, Section } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface GasRegulatorState {
  title: string;
  spriteKey: string;
  threshold: number;
  inletPressure: number;
  outletPressure: number;
  flowRate: number;
}

export function GasRegulatorView({ data, lang }: { data: GasRegulatorState; lang: SwkLang }) {
  const sprites = useSprites();
  const [inputText, setInputText] = useState(String(Math.round(data.threshold * 10) / 10));
  const [dirty, setDirty] = useState(false);

  useEffect(() => {
    if (!dirty) {
      setInputText(String(Math.round(data.threshold * 10) / 10));
    }
  }, [data.threshold, dirty]);

  const spriteVer = data.spriteKey ? sprites.entities[data.spriteKey] : undefined;
  const toTargetRatio =
    data.threshold > 0 ? Math.max(0, Math.min(100, (data.inletPressure / data.threshold) * 100)) : 100;
  const flowBarPct = Math.max(0, Math.min(100, (data.flowRate / 50) * 100));

  const submitValue = (val: number) => {
    const clean = Math.max(0, Math.round(val * 10) / 10);
    setInputText(String(clean));
    setDirty(false);
    sendAction('setThreshold', { threshold: clean });
  };

  const commitInput = () => {
    const parsed = Number.parseFloat(inputText.replace(',', '.'));
    submitValue(Number.isFinite(parsed) ? parsed : 0);
  };

  const nudge = (delta: number) => {
    const current = Number.parseFloat(inputText.replace(',', '.'));
    const base = Number.isFinite(current) ? current : data.threshold;
    submitValue(Math.max(0, base + delta));
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      {/* Live Pipe Telemetry Diagram (mirrors SS14 Outlet -> Regulator Sprite -> Inlet) */}
      <Section size="xsmall" className="swk-panel swk-reg__diagram">
        <div className="swk-reg__end">
          <span className="swk-panel__title">{tr(lang, 'regOutlet')}</span>
          <span className="swk-mono swk-reg__val">{Math.round(data.outletPressure)} kPa</span>
        </div>

        <div className="swk-reg__mid">
          <div className="swk-reg__side">
            <span className="swk-panel__title">{tr(lang, 'regTarget')}</span>
            <span className="swk-mono swk-reg__val">{Math.round(data.threshold)} kPa</span>
            <Progress value={toTargetRatio} max={100} variant={toTargetRatio >= 100 ? 'warning' : 'primary'} size="small" />
          </div>

          <div className="swk-sprite-box" style={{ width: 64, height: 64 }}>
            {data.spriteKey && spriteVer ? (
              <img
                className="swk-sprite-img"
                src={entitySpriteUrl(data.spriteKey, spriteVer)}
                alt={data.title}
                width={56}
                height={56}
              />
            ) : null}
          </div>

          <div className="swk-reg__side">
            <span className="swk-panel__title">{tr(lang, 'regFlow')}</span>
            <span className="swk-mono swk-reg__val">{data.flowRate.toFixed(1)} L/s</span>
            <Progress value={flowBarPct} max={100} variant={data.flowRate > 0.1 ? 'success' : 'default'} size="small" />
          </div>
        </div>

        <div className="swk-reg__end">
          <span className="swk-panel__title">{tr(lang, 'regInlet')}</span>
          <span className="swk-mono swk-reg__val">{Math.round(data.inletPressure)} kPa</span>
        </div>
      </Section>

      {/* Threshold Controls */}
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{tr(lang, 'regThresholdControl')}</span>

        <form
          className="swk-row"
          style={{ gap: 6 }}
          onSubmit={(e) => {
            e.preventDefault();
            commitInput();
          }}
        >
          <div className="swk-grow">
            <Input
              size="small"
              type="number"
              value={inputText}
              onChange={(raw) => {
                setInputText(raw);
                setDirty(true);
              }}
            />
          </div>
          <Button size="small" variant="primary" onClick={commitInput}>
            {tr(lang, 'adminApply')}
          </Button>
        </form>

        <ButtonGroup fullWidth>
          <Button size="small" onClick={() => nudge(-1000)}>-1000</Button>
          <Button size="small" onClick={() => nudge(-100)}>-100</Button>
          <Button size="small" onClick={() => nudge(-10)}>-10</Button>
          <Button size="small" onClick={() => nudge(10)}>+10</Button>
          <Button size="small" onClick={() => nudge(100)}>+100</Button>
          <Button size="small" onClick={() => nudge(1000)}>+1000</Button>
        </ButtonGroup>

        <ButtonGroup fullWidth>
          <Button size="small" onClick={() => submitValue(0)}>
            0 kPa
          </Button>
          <Button size="small" onClick={() => submitValue(Math.round(data.inletPressure))}>
            {tr(lang, 'regSetCurrent')} ({Math.round(data.inletPressure)} kPa)
          </Button>
        </ButtonGroup>
      </Section>
    </div>
  );
}
