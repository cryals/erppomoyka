import { useState } from 'react';
import { Button, ButtonGroup, Label, Range, Search, Section, Tab } from '@swk/components';
import { sendAction } from '../bridge';

export interface JukeboxState {
  revision: number;
  playing: boolean;
  stopped: boolean;
  previous: boolean;
  canPlay: boolean;
  full: boolean;
  volume: number;
  loop: boolean;
  position: number;
  duration: number;
  track: string;
  transport: string;
  stop: string;
  repeat: string;
  status: string;
  hint: string;
  labels: Record<string, string>;
  entries: { id: number; name: string }[];
  catalog: { id: string; name: string }[];
}

function clock(value: number) {
  return Math.floor(value / 60) + ':' + String(Math.floor(value % 60)).padStart(2, '0');
}

function Fader({ data, seek = false }: { data: JukeboxState; seek?: boolean }) {
  const [draft, setDraft] = useState<{ value: number; revision: number }>();
  const commit = () => {
    if (!draft) return;
    if (!seek || draft.revision === data.revision) sendAction(seek ? 'seek' : 'volume', { ...draft });
    setDraft(undefined);
  };
  return (
    <div className="swk-grow" onPointerUp={commit} onKeyUp={commit} onBlur={commit}
      onPointerCancel={() => setDraft(undefined)}>
      <Range value={draft?.value ?? (seek ? data.position : data.volume)}
        disabled={seek && data.stopped} max={seek ? Math.max(1, data.duration) : 100}
        variant={seek ? 'positive' : 'primary'}
        formatValue={v => seek ? clock(v) + ' / ' + clock(data.duration) : Math.round(v) + '%'}
        onChange={value => setDraft(old => ({ value, revision: old?.revision ?? data.revision }))} />
    </div>
  );
}

export function JukeboxView({ data }: { data: JukeboxState }) {
  const [tab, setTab] = useState('library');
  const [query, setQuery] = useState('');
  const [selected, setSelected] = useState<number>();
  const labels = data.labels;
  const index = data.entries.findIndex(entry => entry.id === selected);
  const tracks = data.catalog.filter(track => track.name.toLowerCase().includes(query.trim().toLowerCase()));
  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <strong className="swk-grow">{data.track}</strong>
          <Label variant={data.playing ? 'success' : 'warning'}>{data.status}</Label>
        </div>
        <Fader data={data} seek />
        <ButtonGroup fullWidth>
          <Button size="small" title={labels.previous} disabled={!data.previous}
            onClick={() => sendAction('previous')}>|◀</Button>
          <Button size="small" selected={data.playing} disabled={!data.canPlay}
            onClick={() => sendAction(data.playing ? 'pause' : 'play')}>{data.transport}</Button>
          <Button size="small" disabled={data.stopped} onClick={() => sendAction('stop')}>{data.stop}</Button>
          <Button size="small" disabled={!data.entries.length} title={labels.next}
            onClick={() => sendAction('next')}>▶|</Button>
          <Button size="small" selected={data.loop} title={data.repeat} onClick={() => sendAction('loop')}>↻</Button>
        </ButtonGroup>
        <div className="swk-row"><span aria-hidden>♪</span><Fader data={data} /></div>
      </Section>
      <Tab items={['library', 'queue'].map(id => ({ id, label: labels[id] }))} activeId={tab} onChange={setTab} />
      {tab === 'library' ? (
        <>
          <Search placeholder={labels.search} value={query} onChange={setQuery} />
          <div className="swk-panel--scroll swk-grow swk-stack">
            {!tracks.length && <span>{labels['no-results']}</span>}
            {tracks.map(track => (
              <div key={track.id} className="swk-item">
                <span className="swk-grow">{track.name}</span>
                <Button size="small" disabled={data.full} title={labels.add}
                  onClick={() => sendAction('add', { song: track.id })}>＋</Button>
              </div>
            ))}
          </div>
        </>
      ) : (
        <>
          <span className="swk-item__sub">{data.hint}</span>
          <div className="swk-panel--scroll swk-grow">
            <ButtonGroup fullWidth orientation="vertical">
              {data.entries.map((entry, order) => (
                <Button key={entry.id} title={entry.name} selected={entry.id === selected}
                  onClick={() => setSelected(entry.id)}>{order + 1}. {entry.name}</Button>
              ))}
            </ButtonGroup>
          </div>
          <ButtonGroup fullWidth>
            <Button disabled={index <= 0} onClick={() => sendAction('up', { id: selected })}>{labels.up}</Button>
            <Button disabled={index < 0 || index === data.entries.length - 1}
              onClick={() => sendAction('down', { id: selected })}>{labels.down}</Button>
            <Button variant="danger" disabled={index < 0}
              onClick={() => sendAction('remove', { id: selected })}>{labels.remove}</Button>
          </ButtonGroup>
        </>
      )}
    </div>
  );
}
