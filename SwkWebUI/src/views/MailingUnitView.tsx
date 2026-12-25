import { useMemo, useState } from 'react';
import { Button, Label, Progress, Search } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface MailingUnitState {
  title: string;
  unitTag: string;
  currentTarget: string;
  powered: boolean;
  engaged: boolean;
  stateText: string;
  pressure: number;
  targets: string[];
}

export function MailingUnitView({ data, lang }: { data: MailingUnitState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const pct = Math.max(0, Math.min(100, Math.round(data.pressure * 100)));

  const filteredTargets = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return data.targets;
    return data.targets.filter((t) => t.toLowerCase().includes(q));
  }, [data.targets, query]);

  return (
    <div className="swk-stack" style={{ gap: 8, height: '100%', minHeight: 0 }}>
      {/* Unit Header & Pressure */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div className="swk-row" style={{ gap: 6, flexWrap: 'wrap' }}>
            {data.unitTag && (
              <Label size="small" variant="primary" icon="mail">
                {data.unitTag}
              </Label>
            )}
            <Label
              size="small"
              variant={data.powered ? (pct >= 100 ? 'success' : 'warning') : 'default'}
            >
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
            <span className="swk-item__sub">
              {tr(lang, 'mailTarget')}:{' '}
              <strong style={{ color: 'var(--swk-text-primary)' }}>
                {data.currentTarget || tr(lang, 'tagNone')}
              </strong>
            </span>
            <span className="swk-mono">
              <strong>{pct}%</strong>
            </span>
          </div>
          <Progress
            value={pct}
            max={100}
            variant={pct >= 100 ? 'success' : data.powered ? 'warning' : 'default'}
            size="small"
          />
        </div>

        <div className="swk-grid-2">
          <Button
            size="small"
            fullWidth
            variant={data.engaged ? 'danger' : 'primary'}
            selected={data.engaged}
            icon="send"
            onClick={() => sendAction('engage')}
          >
            {data.engaged ? tr(lang, 'dispDisengage') : tr(lang, 'mailSend')}
          </Button>
          <Button size="small" fullWidth icon="eject" onClick={() => sendAction('eject')}>
            {tr(lang, 'dispEject')}
          </Button>
        </div>
      </div>

      {/* Destination List */}
      <div className="swk-panel" style={{ gap: 6, flex: 1, minHeight: 0 }}>
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'mailDestinations')}</span>
          <span className="swk-mono swk-item__sub">{data.targets.length}</span>
        </div>

        <Search
          className="swk-search--full"
          placeholder={tr(lang, 'searchPlaceholder')}
          value={query}
          onChange={setQuery}
        />

        <div className="swk-mail__grid">
          {filteredTargets.length === 0 ? (
            <div className="swk-empty" style={{ gridColumn: '1 / -1' }}>
              {tr(lang, 'empty')}
            </div>
          ) : (
            filteredTargets.map((target) => {
              const isSelected = target === data.currentTarget;
              return (
                <button
                  key={target}
                  type="button"
                  className={`swk-gf__chip${isSelected ? ' is-selected' : ''}`}
                  onClick={() => sendAction('selectTarget', { target })}
                >
                  <span className="swk-gf__name">{target}</span>
                </button>
              );
            })
          )}
        </div>
      </div>
    </div>
  );
}
