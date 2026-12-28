import { useEffect, useState } from 'react';
import { Alert, Button, Label, Progress, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface ApcState {
  title: string;
  mainBreaker: boolean;
  hasAccess: boolean;
  accessTooltip: string;
  power: number;
  maxLoad: number;
  tripped: boolean;
  externalPower: 'none' | 'low' | 'good';
  externalPowerLabel: string;
  charge: number; // 0..1
}

export function ApcView({ data, lang }: { data: ApcState; lang: SwkLang }) {
  const [optimisticBreaker, setOptimisticBreaker] = useState(data.mainBreaker);

  useEffect(() => {
    setOptimisticBreaker(data.mainBreaker);
  }, [data.mainBreaker]);

  const chargePct = Math.round(Math.max(0, Math.min(1, data.charge)) * 100);
  const chargeVariant =
    chargePct <= 25 ? 'danger' : chargePct <= 55 ? 'warning' : 'success';

  const extVariant =
    data.externalPower === 'good'
      ? 'success'
      : data.externalPower === 'low'
        ? 'warning'
        : 'danger';

  const toggleBreaker = () => {
    if (!data.hasAccess) return;
    setOptimisticBreaker((prev) => !prev);
    sendAction('toggleBreaker');
  };

  return (
    <div className="swk-stack">
      {data.tripped && (
        <Alert variant="danger" title={tr(lang, 'apcTripped')} icon="bolt">
          {data.power.toFixed(0)} W / {data.maxLoad.toFixed(0)} W
        </Alert>
      )}

      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between">
          <div className="swk-stack" style={{ gap: 2 }}>
            <span className="swk-panel__title">{tr(lang, 'apcBreaker')}</span>
            {!data.hasAccess && (
              <span className="swk-item__sub" style={{ color: 'var(--swk-warning-border)' }}>
                {data.accessTooltip || tr(lang, 'apcNoAccess')}
              </span>
            )}
          </div>
          <Button
            size="large"
            variant={optimisticBreaker ? 'primary' : 'danger'}
            icon="power_settings_new"
            disabled={!data.hasAccess}
            selected={optimisticBreaker}
            title={!data.hasAccess ? data.accessTooltip : undefined}
            onClick={toggleBreaker}
          >
            {optimisticBreaker ? tr(lang, 'apcBreakerOn') : tr(lang, 'apcBreakerOff')}
          </Button>
        </div>
      </Section>

      <div className="swk-kpi-grid">
        <div className="swk-kpi">
          <span className="swk-kpi__label">{tr(lang, 'apcExternal')}</span>
          <div>
            <Label variant={extVariant} icon="bolt">
              {data.externalPowerLabel}
            </Label>
          </div>
        </div>

        <div className="swk-kpi">
          <span className="swk-kpi__label">{tr(lang, 'apcLoad')}</span>
          <span className="swk-kpi__val">
            {data.power.toFixed(0)} <span className="swk-item__sub">/ {data.maxLoad.toFixed(0)} W</span>
          </span>
        </div>
      </div>

      <Section size="xsmall" className="swk-panel">
        <Progress
          value={chargePct}
          max={100}
          variant={chargeVariant}
          size="large"
          label={tr(lang, 'apcCharge')}
          showValue
        />
      </Section>
    </div>
  );
}
