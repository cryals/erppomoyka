import { Button, ButtonGroup, Label, Progress } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface PowerChargeState {
  title: string;
  spriteKey: string;
  on: boolean;
  charge: number;
  chargePercentText: string;
  powerDrawText: string;
  powerGood: boolean;
  statusText: string;
  statusKind: 'off' | 'discharging' | 'charging' | 'full';
  hasEta: boolean;
  etaText: string;
}

export function PowerChargeView({ data, lang }: { data: PowerChargeState; lang: SwkLang }) {
  const sprites = useSprites();
  const spriteVer = data.spriteKey ? sprites.entities[data.spriteKey] : undefined;
  const pct = Math.max(0, Math.min(100, (data.charge / 255) * 100));

  const statusVariant =
    data.statusKind === 'full'
      ? 'success'
      : data.statusKind === 'charging'
        ? 'primary'
        : data.statusKind === 'discharging'
          ? 'warning'
          : 'default';

  const progressVariant =
    data.statusKind === 'full'
      ? 'success'
      : data.statusKind === 'discharging'
        ? 'warning'
        : 'primary';

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      {/* Header: Entity Sprite + Status + Power Switch */}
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
            <div className="swk-stack" style={{ gap: 4, minWidth: 0 }}>
              <span className="swk-panel__title">{tr(lang, 'dispState')}</span>
              <Label size="small" variant={statusVariant} icon={data.on ? 'bolt' : 'power_off'}>
                {data.statusText}
              </Label>
            </div>
          </div>

          <ButtonGroup>
            <Button
              size="small"
              variant={data.on ? 'primary' : 'default'}
              className={data.on ? 'swk-btn--positive-fill' : undefined}
              selected={data.on}
              onClick={() => sendAction('setPower', { on: true })}
            >
              {tr(lang, 'batOn')}
            </Button>
            <Button
              size="small"
              variant={!data.on ? 'danger' : 'default'}
              selected={!data.on}
              onClick={() => sendAction('setPower', { on: false })}
            >
              {tr(lang, 'batOff')}
            </Button>
          </ButtonGroup>
        </div>
      </div>

      {/* Charge & Telemetry */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'apcCharge')}</span>
          <span className="swk-mono">
            <strong>{data.chargePercentText}</strong>
          </span>
        </div>

        <Progress value={pct} max={100} variant={progressVariant} size="medium" />

        <div className="swk-grid-2">
          <div className="swk-pc__stat">
            <span className="swk-item__sub">{tr(lang, 'apcLoad')}</span>
            <span
              className="swk-mono"
              style={{
                fontWeight: 600,
                color: data.powerGood ? 'var(--swk-positive-top)' : 'var(--swk-warning-top)',
              }}
            >
              {data.powerDrawText}
            </span>
          </div>
          <div className="swk-pc__stat">
            <span className="swk-item__sub">{tr(lang, 'pcEta')}</span>
            <span className="swk-mono" style={{ fontWeight: 600 }}>
              {data.etaText}
            </span>
          </div>
        </div>
      </div>
    </div>
  );
}
