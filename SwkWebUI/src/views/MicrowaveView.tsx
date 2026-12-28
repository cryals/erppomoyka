import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Label, Section, Text } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface MicrowaveItem {
  netEntity: string;
  name: string;
  spriteKey?: string;
}

export interface MicrowaveState {
  cooking: string;
  ejectHint: string;
  footerLeft: string;
  footerRight: string;
  title: string;
  isBusy: boolean;
  activeButtonIndex: number;
  remainingSeconds: number;
  presets: { index: number; seconds: number; label: string }[];
  items: MicrowaveItem[];
}

function formatClock(totalSeconds: number): string {
  const safe = Math.max(0, Math.floor(totalSeconds));
  const mins = Math.floor(safe / 60);
  const secs = safe % 60;
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`;
}

export function MicrowaveView({ data, lang }: { data: MicrowaveState; lang: SwkLang }) {
  const sprites = useSprites();
  const [optimisticBtn, setOptimisticBtn] = useState(data.activeButtonIndex);

  useEffect(() => {
    setOptimisticBtn(data.activeButtonIndex);
  }, [data.activeButtonIndex]);

  const hasContents = data.items.length > 0;
  const controlsDisabled = data.isBusy || !hasContents;

  const instantPreset = data.presets.find((p) => p.index === 0) ?? { index: 0, seconds: 0, label: '0' };
  const shortRow = data.presets.filter((p) => p.index >= 1 && p.index <= 3);
  const longRow = data.presets.filter((p) => p.index >= 4);

  const selectPreset = (index: number, seconds: number) => {
    setOptimisticBtn(index);
    sendAction('selectCookTime', { index, seconds });
  };

  return (
    <div className="swk-micro">
      <div className="swk-micro__body">
        {/* Left: Arcane-style 4-column clickable sprite tile grid */}
        <div className="swk-stack" style={{ minHeight: 0 }}>
          <div className="swk-micro__header">{tr(lang, 'microIngredients')}</div>
          <div className={['swk-micro__chamber', data.isBusy && 'swk-micro__chamber--busy'].filter(Boolean).join(' ')}>
            {data.items.length === 0 ? (
              <Text as="div" variant="muted" align="center">{tr(lang, 'microChamberEmpty')}</Text>
            ) : (
              <div className="swk-micro__slots">
                {data.items.map((item) => {
                  const ver = item.spriteKey ? sprites.entities[item.spriteKey] : undefined;
                  return (
                    <Button
                      key={item.netEntity}
                      size="small"
                      className="swk-micro__slot"
                      disabled={data.isBusy}
                      title={item.name}
                      onClick={() => sendAction('ejectItem', { netEntity: item.netEntity })}
                    >
                      {item.spriteKey && ver ? (
                        <img
                          className="swk-sprite-img"
                          src={entitySpriteUrl(item.spriteKey, ver)}
                          alt={item.name}
                          width={54}
                          height={54}
                        />
                      ) : (
                        <span className="swk-micro__slot-fallback">{item.name}</span>
                      )}
                    </Button>
                  );
                })}
              </div>
            )}
          </div>
        </div>

        {/* Right: 7-Segment LCD + Connected Keypad + Vertical Start/Eject Group */}
        <div className="swk-stack" style={{ minHeight: 0, justifyContent: 'space-between' }}>
          <div className="swk-stack">
            <div className="swk-micro__header">
              {tr(lang, 'microCookTime')}
              {data.isBusy && <Label size="small" variant="warning">{data.cooking}</Label>}
            </div>

            <div className={['swk-micro__lcd', data.isBusy && 'swk-micro__lcd--busy'].filter(Boolean).join(' ')}>
              <span className="swk-micro__lcd-ghost" aria-hidden="true">
                88:88
              </span>
              <span className="swk-micro__lcd-val">{formatClock(data.remainingSeconds)}</span>
            </div>

            <Section size="xsmall" className="swk-panel swk-micro__keypad-box">
              <div className="swk-micro__keypad">
                <Button
                  size="medium"
                  fullWidth
                  variant={optimisticBtn === 0 ? 'primary' : 'default'}
                  selected={optimisticBtn === 0}
                  disabled={controlsDisabled}
                  onClick={() => selectPreset(instantPreset.index, instantPreset.seconds)}
                >
                  {tr(lang, 'microInstant')}
                </Button>

                <ButtonGroup fullWidth>
                  {shortRow.map((p) => {
                    const selected = optimisticBtn === p.index;
                    return (
                      <Button
                        key={p.index}
                        size="small"
                        variant={selected ? 'primary' : 'default'}
                        selected={selected}
                        disabled={controlsDisabled}
                        onClick={() => selectPreset(p.index, p.seconds)}
                      >
                        {p.seconds}
                      </Button>
                    );
                  })}
                </ButtonGroup>

                <ButtonGroup fullWidth>
                  {longRow.map((p) => {
                    const selected = optimisticBtn === p.index;
                    return (
                      <Button
                        key={p.index}
                        size="small"
                        variant={selected ? 'primary' : 'default'}
                        selected={selected}
                        disabled={controlsDisabled}
                        onClick={() => selectPreset(p.index, p.seconds)}
                      >
                        {p.seconds}
                      </Button>
                    );
                  })}
                </ButtonGroup>
              </div>
            </Section>
          </div>

          <Section size="xsmall" className="swk-panel swk-micro__keypad-box">
            <ButtonGroup orientation="vertical" fullWidth>
              <Button
                size="medium"
                variant="primary"
                fullWidth
                disabled={controlsDisabled}
                onClick={() => sendAction('start')}
              >
                {tr(lang, 'microStart')}
              </Button>
              <Button
                size="medium"
                variant="danger"
                fullWidth
                disabled={controlsDisabled}
                title={data.ejectHint}
                onClick={() => sendAction('ejectAll')}
              >
                {tr(lang, 'microEjectAll')}
              </Button>
            </ButtonGroup>
          </Section>
        </div>
      </div>

      <div className="swk-micro__footer">
        <span>{data.footerLeft}</span>
        <span className="swk-mono">{data.footerRight}</span>
      </div>
    </div>
  );
}
