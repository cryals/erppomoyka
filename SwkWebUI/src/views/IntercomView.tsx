import { Button, ButtonGroup, Text } from '@swk/components';
import { assetUrl, sendAction } from '../bridge';

export interface IntercomState {
  channels: { id: string; name: string }[];
  current: string | null;
  mic: boolean;
  speaker: boolean;
  label: string;
  micText: string;
  speakerText: string;
  none: string;
  footer: string;
}

export function IntercomView({ data }: { data: IntercomState }) {
  const disabled = !data.channels.length;
  return (
    <div className="swk-stack swk-v-intercom">
      <span className="swk-panel__title">{data.label}</span>
      {disabled ? <Text variant="muted">{data.none}</Text> : (
        <div className="swk-panel--scroll">
          <ButtonGroup orientation="vertical" fullWidth>
            {data.channels.map(({ id, name }) => (
              <Button key={id} title={name} selected={id === data.current} onClick={() => sendAction('channel', { id })}>
                {name}
              </Button>
            ))}
          </ButtonGroup>
        </div>
      )}
      <ButtonGroup fullWidth>
        <Button disabled={disabled} selected={data.mic} onClick={() => sendAction('mic', { enabled: !data.mic })}>
          {data.micText}
        </Button>
        <Button disabled={disabled} selected={data.speaker} onClick={() => sendAction('speaker', { enabled: !data.speaker })}>
          {data.speakerText}
        </Button>
      </ButtonGroup>
      <div className="swk-row swk-row--between">
        <span className="swk-item__sub">{data.footer}</span>
        <img src={assetUrl('/Textures/Interface/Nano/ntlogo.svg.png')} width={19} height={19} alt="" />
      </div>
    </div>
  );
}
