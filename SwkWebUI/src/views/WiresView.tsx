import { useState } from 'react';
import { Button, ButtonGroup, Label, Modal } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface WireStatusEntry {
  isLight: boolean;
  text: string;
  color: string;
  state: 'on' | 'off' | 'blinkFast' | 'blinkSlow';
}

export interface WireEntry {
  id: number;
  colorName: string;
  colorHex: string;
  letter: string;
  letterName: string;
  isCut: boolean;
}

export interface WiresState {
  boardName: string;
  serialNumber: string;
  statuses: WireStatusEntry[];
  wires: WireEntry[];
}

export function WiresView({ data, lang }: { data: WiresState; lang: SwkLang }) {
  const [helpOpen, setHelpOpen] = useState(false);
  return (
    <div className="swk-stack swk-wires" style={{ gap: 8, height: '100%', minHeight: 0 }}>
      {/* Header & Status LEDs */}
      <div className="swk-panel" style={{ gap: 6 }}>
        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          {data.serialNumber && (
            <Label size="small" variant="default">
              {data.serialNumber}
            </Label>
          )}
          <Button size="small" onClick={() => setHelpOpen(true)}>
            {tr(lang, 'wiresHelp')}
          </Button>
        </div>

        {data.statuses.length > 0 && (
          <div className="swk-wires__leds">
            {data.statuses.map((s, idx) => (
              <div key={idx} className="swk-wires__led-item">
                {s.isLight && (
                  <span
                    className={`swk-wires__led is-${s.state}`}
                    style={
                      s.state === 'off'
                        ? { borderColor: s.color }
                        : { backgroundColor: s.color, boxShadow: `0 0 6px ${s.color}` }
                    }
                  />
                )}
                <span className="swk-wires__led-text">{s.text}</span>
              </div>
            ))}
          </div>
        )}
      </div>

      {/* Wires List */}
      <Modal open={helpOpen} title={tr(lang, 'wiresHelp')} onClose={() => setHelpOpen(false)}>
        <p>{tr(lang, 'wiresHelpTools')}</p>
        <p>{tr(lang, 'wiresHelpLayout')}</p>
      </Modal>
      <div className="swk-panel swk-wires__list-panel">
        <div className="swk-wires__list">
          {data.wires.length === 0 ? (
            <div className="swk-empty">{tr(lang, 'empty')}</div>
          ) : (
            data.wires.map((wire) => (
              <div key={wire.id} className={`swk-wires__row${wire.isCut ? ' is-cut' : ''}`}>
                <span
                  className="swk-wires__letter swk-mono"
                  title={`${wire.colorName} (${wire.letterName})`}
                  style={{ borderColor: wire.colorHex, color: wire.colorHex }}
                >
                  {wire.letter}
                </span>

                <span className="swk-wires__name" title={wire.colorName}>
                  {wire.colorName}
                </span>

                <div className="swk-wires__cable" aria-hidden="true">
                  {wire.isCut ? (
                    <>
                      <span className="swk-wires__cable-seg" style={{ backgroundColor: wire.colorHex }} />
                      <span className="swk-wires__cable-gap" />
                      <span className="swk-wires__cable-seg" style={{ backgroundColor: wire.colorHex }} />
                    </>
                  ) : (
                    <span className="swk-wires__cable-full" style={{ backgroundColor: wire.colorHex }} />
                  )}
                </div>

                <ButtonGroup>
                  <Button
                    size="small"
                    variant={wire.isCut ? 'primary' : 'danger'}
                    className={wire.isCut ? 'swk-btn--positive-fill' : undefined}
                    icon={wire.isCut ? 'build' : 'content_cut'}
                    onClick={() => sendAction(wire.isCut ? 'mend' : 'cut', { id: wire.id })}
                  >
                    {wire.isCut ? tr(lang, 'wiresMend') : tr(lang, 'wiresCut')}
                  </Button>
                  <Button
                    size="small"
                    variant="primary"
                    icon="electric_bolt"
                    onClick={() => sendAction('pulse', { id: wire.id })}
                  >
                    {tr(lang, 'wiresPulse')}
                  </Button>
                </ButtonGroup>
              </div>
            ))
          )}
        </div>
      </div>
    </div>
  );
}
