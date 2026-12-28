import { Alert, Button, ButtonGroup, Progress, Section } from '@swk/components';
import { assetUrl, sendAction } from '../bridge';

export interface DeviceState {
  rows: {
    label: string;
    value: string;
    commands: { id: string; text: string; disabled: boolean; selected: boolean }[];
  }[];
  warning?: string;
  note?: string;
  parts?: { present: boolean }[];
  glow?: number;
  progress?: number;
}

const plain = (text: string) => text.replace(/\[\/?(?:bold|font|color)(?:=[^\]]*)?\]/gi, '');
const segments = ['', 'end_cap', '', 'control_box', 'fuel_chamber', '', '', 'power_box', '',
  'emitter_starboard', 'emitter_fore', 'emitter_port'];

function Accelerator({ parts, glow = -1 }: Required<Pick<DeviceState, 'parts'>> & { glow?: number }) {
  let index = 0;
  return (
    <div className="swk-v-device__parts" aria-hidden>
      {segments.map((name, i) => {
        if (!name) return <span key={i} />;
        const present = parts[index++].present;
        const path = '/Textures/Structures/Power/Generation/PA/' + name + '.rsi/';
        return (
          <span key={i} className={present ? '' : 'swk-v-device__missing'}>
            <img src={assetUrl(path + 'completed.png')} alt="" />
            {present && glow >= 0 && name !== 'end_cap' &&
              <img src={assetUrl(path + 'unlitp' + (glow ? glow - 1 : '') + '.png')} alt="" />}
          </span>
        );
      })}
    </div>
  );
}

export function DeviceView({ data }: { data: DeviceState }) {
  return (
    <div className="swk-stack swk-v-device">
      {data.warning && <Alert variant="danger">{plain(data.warning)}</Alert>}
      <div className="swk-v-device__layout">
        {data.parts && <Accelerator parts={data.parts} glow={data.glow} />}
        <Section size="xsmall" className="swk-panel swk-grow">
          {data.rows.map(({ label, value, commands }, index) => (
            <div className="swk-v-device__row" key={index}>
              <div className="swk-row">
                <span className="swk-grow">{plain(label)}</span>
                <strong>{plain(value)}</strong>
              </div>
              {index === 0 && data.progress != null && <Progress value={data.progress} max={1} variant="primary" />}
              {!!commands.length && (
                <ButtonGroup fullWidth>
                  {commands.map(c => (
                    <Button key={c.id} disabled={c.disabled} selected={c.selected}
                      onClick={() => sendAction('command', { id: c.id })}>{c.text}</Button>
                  ))}
                </ButtonGroup>
              )}
            </div>
          ))}
        </Section>
      </div>
      {data.note && <span className="swk-item__sub">{plain(data.note)}</span>}
    </div>
  );
}
