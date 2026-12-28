import { useEffect, useState } from 'react';
import { Button, Countdown, Input } from '@swk/components';
import { sendAction } from '../bridge';

export interface SignalTimerState {
  text: string;
  showText: boolean;
  editable: boolean;
  running: boolean;
  remaining: number;
  revision: number;
  minutes: string;
  seconds: string;
  minuteHint: string;
  secondHint: string;
  label: string;
  delay: string;
  toggle: string;
}

export function SignalTimerView({ data }: { data: SignalTimerState }) {
  const [text, setText] = useState(data.text);
  const [minutes, setMinutes] = useState(data.minutes);
  const [seconds, setSeconds] = useState(data.seconds);
  useEffect(() => setText(data.text), [data.text]);
  useEffect(() => {
    setMinutes(data.minutes);
    setSeconds(data.seconds);
  }, [data.minutes, data.seconds, data.revision]);

  const commit = () => {
    if (data.editable && (minutes !== data.minutes || seconds !== data.seconds)) {
      sendAction('delay', { minutes, seconds });
    }
  };

  return (
    <div className="swk-stack">
      {data.showText && (
        <label className="swk-row">
          {data.label}
          <Input className="swk-grow" disabled={!data.editable} value={text} onChange={(value) => {
            const next = value.slice(0, 5);
            setText(next);
            sendAction('text', { value: next });
          }} />
        </label>
      )}
      <form className="swk-row" onBlur={commit} onKeyDown={(event) => {
        if (event.key === 'Enter') {
          event.preventDefault();
          commit();
        }
      }}>
        <span>{data.delay}</span>
        <div className="swk-grow" title={data.minuteHint}>
          <Input value={minutes} onChange={setMinutes} disabled={!data.editable} />
        </div>
        <span>:</span>
        <div className="swk-grow" title={data.secondHint}>
          <Input value={seconds} onChange={setSeconds} disabled={!data.editable} />
        </div>
        <span className="swk-mono">(mm:ss)</span>
      </form>
      <div style={{ alignSelf: 'center' }}>
        <Countdown initialSeconds={data.remaining} running={false} showDays={data.remaining >= 86400} />
      </div>
      <Button fullWidth variant={data.running ? 'danger' : 'primary'} disabled={!data.editable}
        onClick={() => sendAction('toggle', { minutes, seconds })}>
        {data.toggle}
      </Button>
    </div>
  );
}
