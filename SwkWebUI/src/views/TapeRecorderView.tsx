import { Button, ButtonGroup, Progress, Section } from '@swk/components';
import { sendAction } from '../bridge';

export interface TapeRecorderState {
  label: string;
  position: number;
  duration: number;
  controls: string;
  print: string;
  canPrint: boolean;
  modes: { id: number; label: string; selected: boolean; enabled: boolean; record: boolean }[];
}

function clock(seconds: number) {
  return Math.floor(seconds / 60) + ':' + String(Math.floor(seconds % 60)).padStart(2, '0');
}

export function TapeRecorderView({ data }: { data: TapeRecorderState }) {
  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <strong className="swk-grow">{data.label}</strong>
          <span className="swk-nowrap">{clock(data.position)} / {clock(data.duration)}</span>
        </div>
        <Progress value={data.position} max={Math.max(1, data.duration)} />
      </Section>
      <span className="swk-panel__title">{data.controls}</span>
      <ButtonGroup fullWidth>
        {data.modes.map(mode => (
          <Button key={mode.id} size="small" variant={mode.record ? 'danger' : 'default'}
            selected={mode.selected} disabled={!mode.enabled} onClick={() => sendAction('mode', { id: mode.id })}>
            {mode.label}
          </Button>
        ))}
      </ButtonGroup>
      <Button variant="primary" fullWidth disabled={!data.canPrint} onClick={() => sendAction('print')}>
        {data.print}
      </Button>
    </div>
  );
}
