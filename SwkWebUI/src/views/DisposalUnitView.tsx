import { Button, Label, Progress } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface DisposalUnitState {
  title: string;
  powered: boolean;
  engaged: boolean;
  stateText: string;
  stateKind: 'ready' | 'pressurizing' | 'off';
  pressure: number;
  routingVisible: boolean;
  routingAccessible: boolean;
}

export function DisposalUnitView({ data, lang }: { data: DisposalUnitState; lang: SwkLang }) {
  const pct = Math.max(0, Math.min(100, Math.round(data.pressure * 100)));
  const statusVariant =
    data.stateKind === 'ready'
      ? 'success'
      : data.stateKind === 'pressurizing'
        ? 'warning'
        : 'default';

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      {/* Status & Pressure */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div className="swk-row" style={{ gap: 6 }}>
            <span className="swk-panel__title">{tr(lang, 'dispState')}</span>
            <Label size="small" variant={statusVariant} icon={data.powered ? 'check_circle' : 'power_off'}>
              {data.stateText}
            </Label>
          </div>
          <Button
            size="small"
            variant={data.powered ? 'primary' : 'default'}
            className={data.powered ? 'swk-btn--positive-fill' : undefined}
            icon="power_settings_new"
            onClick={() => sendAction('power')}
          >
            {data.powered ? tr(lang, 'batOn') : tr(lang, 'batOff')}
          </Button>
        </div>

        <div className="swk-stack" style={{ gap: 4 }}>
          <div className="swk-row swk-row--between">
            <span className="swk-item__sub">{tr(lang, 'gasPressure')}</span>
            <span className="swk-mono">
              <strong>{pct}%</strong>
            </span>
          </div>
          <Progress
            value={pct}
            max={100}
            variant={pct >= 100 ? 'success' : data.powered ? 'warning' : 'default'}
            size="medium"
          />
        </div>
      </div>

      {/* Controls */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-grid-2">
          <Button
            size="small"
            fullWidth
            variant={data.engaged ? 'danger' : 'primary'}
            selected={data.engaged}
            icon={data.engaged ? 'sync' : 'delete_sweep'}
            onClick={() => sendAction('engage')}
          >
            {data.engaged ? tr(lang, 'dispDisengage') : tr(lang, 'dispFlush')}
          </Button>
          <Button
            size="small"
            fullWidth
            icon="eject"
            onClick={() => sendAction('eject')}
          >
            {tr(lang, 'dispEject')}
          </Button>
        </div>

        {data.routingVisible && (
          <Button
            size="small"
            fullWidth
            icon="alt_route"
            disabled={!data.routingAccessible}
            onClick={() => sendAction('routing')}
          >
            {tr(lang, 'dispRouting')}
          </Button>
        )}
      </div>
    </div>
  );
}
