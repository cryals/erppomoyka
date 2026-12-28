import { Placeholder } from '@swk/components';
import { WireCable } from './WireCable';
import type { SwkLang } from '../bridge';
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
  wireSeed: number;
  statuses: WireStatusEntry[];
  wires: WireEntry[];
}

export function WiresView({ data, lang }: { data: WiresState; lang: SwkLang }) {
  return (
    <div className="swk-v-wires">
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
      {data.wires.length === 0 ? <Placeholder title={tr(lang, 'empty')} /> : (
        <div className="swk-v-wires__scroll">
          <div className="swk-v-wires__bay" style={{ minWidth: data.wires.length * 28 + 28 }}>
            {data.wires.map((wire) => {
              const seed = Math.imul(data.wireSeed ^ wire.id, 0x9e3779b1) >>> 0;
              const bend = (seed & 0x80000000 ? -1 : 1) * (4 + ((seed >>> 16) % 6));
              return <WireCable key={data.wireSeed + ':' + wire.id} wire={wire} lang={lang} bend={bend} />;
            })}
          </div>
        </div>
      )}
    </div>
  );
}
