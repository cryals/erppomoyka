import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Placeholder, Section, Tab } from '@swk/components';
import { sendAction } from '../bridge';
import { DocumentMarkup, type Mark } from './DocumentMarkup';

interface Entry {
  id: string;
  label: string;
  manifest: Mark[];
  reward: Mark[];
  description?: Mark[];
  notice?: Mark[];
  time?: string;
}

export interface BountyState {
  revision: number;
  available: string;
  history: string;
  empty: string;
  print: string;
  skip: string;
  left: string;
  right: string;
  delay: number;
  entries: Entry[];
  previous: Entry[];
}

export function BountyView({ data }: { data: BountyState }) {
  const [seconds, setSeconds] = useState(Math.ceil(data.delay / 1000));
  useEffect(() => {
    const end = performance.now() + data.delay;
    let timer: number;
    const tick = () => {
      const ms = end - performance.now();
      setSeconds(Math.max(0, Math.ceil(ms / 1000)));
      if (ms > 0) timer = window.setTimeout(tick, ms % 1000 + 1);
    };
    tick();
    return () => window.clearTimeout(timer);
  }, [data.revision, data.delay]);
  const clock = [Math.floor(seconds / 60), seconds % 60].map(n => String(n).padStart(2, '0')).join(':');
  const list = (entries: Entry[]) => (
    <div className="swk-stack">
      {entries.map(e => (
        <Section key={e.id} size="xsmall" className="swk-panel">
          <div className="swk-row swk-row--between">
            <strong>{e.label}</strong>
            <span>{e.time}</span>
            <span><DocumentMarkup marks={e.reward} /></span>
          </div>
          <div><DocumentMarkup marks={e.manifest} /></div>
          {e.notice ? <div><DocumentMarkup marks={e.notice} /></div> : <>
            <div><DocumentMarkup marks={e.description ?? []} /></div>
            <ButtonGroup fullWidth>
              <Button variant="primary" onClick={() => sendAction('print', { id: e.id, revision: data.revision })}>{data.print}</Button>
              <Button disabled={seconds > 0} onClick={() => sendAction('skip', { id: e.id, revision: data.revision })}>
                {seconds > 0 ? clock : data.skip}
              </Button>
            </ButtonGroup>
          </>}
        </Section>
      ))}
    </div>
  );
  return (
    <div className="swk-stack">
      <Tab items={[
        { id: 'open', label: data.available, content: list(data.entries) },
        { id: 'closed', label: data.history, content: data.previous.length ? list(data.previous) : <Placeholder title={data.empty} /> },
      ]} />
      <div className="swk-row swk-item__sub"><span className="swk-grow">{data.left}</span>{data.right}</div>
    </div>
  );
}
