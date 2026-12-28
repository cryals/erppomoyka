import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Label, Progress, Range, Section } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface BatteryState {
  title: string;
  smesSpriteKey?: string;
  charge: number;
  capacity: number;
  chargePercent: number;
  storedPercentText: string;
  storedEnergyText: string;
  etaLabel: string;
  etaValue: string;
  storageDelta: number;
  canCharge: boolean;
  canDischarge: boolean;
  supplyingNetworkHasPower: boolean;
  loadingNetworkHasPower: boolean;
  currentReceiving: number;
  currentSupply: number;
  passthrough: number;
  inText: string;
  outText: string;
  passthroughText: string;
  chargeMaxText: string;
  chargeCurrentText: string;
  dischargeMaxText: string;
  dischargeCurrentText: string;
  minMaxChargeRate: number;
  maxMaxChargeRate: number;
  maxChargeRate: number;
  minMaxSupply: number;
  maxMaxSupply: number;
  maxSupply: number;
  footerLeft: string;
  footerRight: string;
}

function formatWattsShort(watts: number): string {
  const abs = Math.abs(watts);
  if (abs >= 1_000_000) return `${(watts / 1_000_000).toFixed(2)} MW`;
  if (abs >= 1_000) return `${(watts / 1_000).toFixed(1)} kW`;
  return `${Math.round(watts)} W`;
}

export function BatteryView({ data, lang }: { data: BatteryState; lang: SwkLang }) {
  const sprites = useSprites();
  const [optIn, setOptIn] = useState(data.canCharge);
  const [optOut, setOptOut] = useState(data.canDischarge);
  const [optChargeRate, setOptChargeRate] = useState(data.maxChargeRate);
  const [optSupplyRate, setOptSupplyRate] = useState(data.maxSupply);

  useEffect(() => {
    setOptIn(data.canCharge);
  }, [data.canCharge]);

  useEffect(() => {
    setOptOut(data.canDischarge);
  }, [data.canDischarge]);

  useEffect(() => {
    setOptChargeRate(data.maxChargeRate);
  }, [data.maxChargeRate]);

  useEffect(() => {
    setOptSupplyRate(data.maxSupply);
  }, [data.maxSupply]);

  const smesVer = data.smesSpriteKey ? sprites.entities[data.smesSpriteKey] : undefined;
  const pct = Math.round(Math.max(0, Math.min(100, data.chargePercent)));
  const storageVariant = pct >= 55 ? 'success' : pct >= 20 ? 'warning' : 'danger';

  const chargeStep = Math.max(1000, Math.round((data.maxMaxChargeRate - data.minMaxChargeRate) / 50));
  const supplyStep = Math.max(1000, Math.round((data.maxMaxSupply - data.minMaxSupply) / 50));
  const chargeNudge = Math.max(1000, Math.round((data.maxMaxChargeRate - data.minMaxChargeRate) * 0.1));
  const supplyNudge = Math.max(1000, Math.round((data.maxMaxSupply - data.minMaxSupply) * 0.1));

  const setChargeRate = (val: number) => {
    const clamped = Math.max(data.minMaxChargeRate, Math.min(data.maxMaxChargeRate, val));
    setOptChargeRate(clamped);
    sendAction('setChargeRate', { rate: clamped });
  };

  const setSupplyRate = (val: number) => {
    const clamped = Math.max(data.minMaxSupply, Math.min(data.maxMaxSupply, val));
    setOptSupplyRate(clamped);
    sendAction('setDischargeRate', { rate: clamped });
  };

  const flowLabel =
    data.storageDelta > 0
      ? { text: tr(lang, 'batCharging'), variant: 'success' as const, icon: 'trending_up' }
      : data.storageDelta < 0
        ? { text: tr(lang, 'batDischarging'), variant: 'warning' as const, icon: 'trending_down' }
        : { text: tr(lang, 'batIdle'), variant: 'default' as const, icon: 'bolt' };

  return (
    <div className="swk-bat">
      {/* Top Storage Summary (flat single surface) */}
      <Section size="xsmall" className="swk-panel swk-bat__storage">
        <div className="swk-row swk-row--between" style={{ gap: 10 }}>
          <div className="swk-row" style={{ gap: 10, minWidth: 0 }}>
            <div className="swk-sprite-box" style={{ width: 46, height: 46 }}>
              {data.smesSpriteKey && smesVer ? (
                <img
                  className="swk-sprite-img"
                  src={entitySpriteUrl(data.smesSpriteKey, smesVer)}
                  alt={data.title}
                  width={42}
                  height={42}
                />
              ) : null}
            </div>
            <div className="swk-stack" style={{ gap: 2, minWidth: 0 }}>
              <span className="swk-panel__title">{tr(lang, 'batStorage')}</span>
              <div className="swk-row" style={{ gap: 8 }}>
                <span className="swk-mono swk-bat__big">{data.storedPercentText}</span>
                <span className="swk-mono swk-item__sub">{data.storedEnergyText}</span>
              </div>
            </div>
          </div>

          <div className="swk-bat__meta">
            <Label size="small" variant={flowLabel.variant} icon={flowLabel.icon}>
              {flowLabel.text}
            </Label>
            <span className="swk-item__sub swk-mono">
              {data.etaLabel.replace(/:+\s*$/, '')}: <strong>{data.etaValue}</strong>
            </span>
            <span className="swk-item__sub swk-mono">
              {tr(lang, 'batPassthrough')}: <strong>{data.passthroughText}</strong>
            </span>
          </div>
        </div>

        <Progress value={data.charge} max={Math.max(1, data.capacity)} variant={storageVariant} size="medium" />
      </Section>

      {/* Dual I/O Control Columns (SS14 + TGstation SMES parity) */}
      <div className="swk-split swk-split--two swk-grow">
        {/* Input / Charge */}
        <Section size="xsmall" className="swk-panel swk-bat__io">
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'batInput')}</span>
            <Button
              size="small"
              variant={optIn ? 'primary' : 'danger'}
              selected={optIn}
              icon="power_settings_new"
              onClick={() => {
                const next = !optIn;
                setOptIn(next);
                sendAction('setInBreaker', { on: next });
              }}
            >
              {optIn ? tr(lang, 'batOn') : tr(lang, 'batOff')}
            </Button>
          </div>

          <div className="swk-row swk-row--between">
            <span className="swk-item__sub">{tr(lang, 'batSupplyGrid')}</span>
            <Label
              size="small"
              variant={data.supplyingNetworkHasPower ? 'success' : 'danger'}
              icon="bolt"
            >
              {data.supplyingNetworkHasPower ? tr(lang, 'batGridPowered') : tr(lang, 'batGridOffline')}
            </Label>
          </div>

          <div className="swk-stack" style={{ gap: 5 }}>
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batChargeLimit')}</span>
              <span className="swk-mono swk-item__sub">{data.chargeMaxText}</span>
            </div>
            <Range
              value={optChargeRate}
              min={data.minMaxChargeRate}
              max={Math.max(data.minMaxChargeRate + 1, data.maxMaxChargeRate)}
              step={chargeStep}
              variant={optIn ? 'positive' : 'primary'}
              formatValue={formatWattsShort}
              onChange={setChargeRate}
            />
            <ButtonGroup fullWidth>
              <Button
                size="small"
                disabled={optChargeRate <= data.minMaxChargeRate}
                onClick={() => setChargeRate(data.minMaxChargeRate)}
              >
                MIN
              </Button>
              <Button
                size="small"
                disabled={optChargeRate <= data.minMaxChargeRate}
                onClick={() => setChargeRate(optChargeRate - chargeNudge)}
              >
                -10%
              </Button>
              <Button
                size="small"
                disabled={optChargeRate >= data.maxMaxChargeRate}
                onClick={() => setChargeRate(optChargeRate + chargeNudge)}
              >
                +10%
              </Button>
              <Button
                size="small"
                disabled={optChargeRate >= data.maxMaxChargeRate}
                onClick={() => setChargeRate(data.maxMaxChargeRate)}
              >
                MAX
              </Button>
            </ButtonGroup>
          </div>

          <div className="swk-bat__stats">
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batInReceiving')}</span>
              <span className="swk-mono">{data.inText}</span>
            </div>
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batChargeCurrent')}</span>
              <span className="swk-mono">{data.chargeCurrentText}</span>
            </div>
          </div>
        </Section>

        {/* Output / Discharge */}
        <Section size="xsmall" className="swk-panel swk-bat__io">
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'batOutput')}</span>
            <Button
              size="small"
              variant={optOut ? 'primary' : 'danger'}
              selected={optOut}
              icon="power_settings_new"
              onClick={() => {
                const next = !optOut;
                setOptOut(next);
                sendAction('setOutBreaker', { on: next });
              }}
            >
              {optOut ? tr(lang, 'batOn') : tr(lang, 'batOff')}
            </Button>
          </div>

          <div className="swk-row swk-row--between">
            <span className="swk-item__sub">{tr(lang, 'batLoadGrid')}</span>
            <Label
              size="small"
              variant={data.loadingNetworkHasPower ? 'success' : 'default'}
              icon="bolt"
            >
              {data.loadingNetworkHasPower ? tr(lang, 'batGridPowered') : tr(lang, 'batGridOffline')}
            </Label>
          </div>

          <div className="swk-stack" style={{ gap: 5 }}>
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batOutputLimit')}</span>
              <span className="swk-mono swk-item__sub">{data.dischargeMaxText}</span>
            </div>
            <Range
              value={optSupplyRate}
              min={data.minMaxSupply}
              max={Math.max(data.minMaxSupply + 1, data.maxMaxSupply)}
              step={supplyStep}
              variant={optOut ? 'primary' : 'warning'}
              formatValue={formatWattsShort}
              onChange={setSupplyRate}
            />
            <ButtonGroup fullWidth>
              <Button
                size="small"
                disabled={optSupplyRate <= data.minMaxSupply}
                onClick={() => setSupplyRate(data.minMaxSupply)}
              >
                MIN
              </Button>
              <Button
                size="small"
                disabled={optSupplyRate <= data.minMaxSupply}
                onClick={() => setSupplyRate(optSupplyRate - supplyNudge)}
              >
                -10%
              </Button>
              <Button
                size="small"
                disabled={optSupplyRate >= data.maxMaxSupply}
                onClick={() => setSupplyRate(optSupplyRate + supplyNudge)}
              >
                +10%
              </Button>
              <Button
                size="small"
                disabled={optSupplyRate >= data.maxMaxSupply}
                onClick={() => setSupplyRate(data.maxMaxSupply)}
              >
                MAX
              </Button>
            </ButtonGroup>
          </div>

          <div className="swk-bat__stats">
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batOutSupply')}</span>
              <span className="swk-mono">{data.outText}</span>
            </div>
            <div className="swk-row swk-row--between">
              <span className="swk-item__sub">{tr(lang, 'batDischargeCurrent')}</span>
              <span className="swk-mono">{data.dischargeCurrentText}</span>
            </div>
          </div>
        </Section>
      </div>

      <div className="swk-micro__footer">
        <span>{data.footerLeft}</span>
        <span className="swk-mono">{data.footerRight}</span>
      </div>
    </div>
  );
}
