import { useState } from 'react';
import { Accordion, Button, ButtonGroup, Input, Placeholder, Section } from '@swk/components';
import { useSprites } from '../App';
import { protoSpriteUrl, sendAction } from '../bridge';
import '../styles/forensic.scss';

interface Slot {
  id: number;
  label: string;
  note: string | null;
  question: string;
}

export interface ForensicSlotsState {
  applying: boolean;
  selected: number;
  limit: number;
  capacity: string;
  read: string;
  apply: string;
  note: string;
  empty: string;
  rename: string;
  save: string;
  cancel: string;
  delete: string;
  slots: Slot[];
}

function SlotRow({ slot, data }: { slot: Slot; data: ForensicSlotsState }) {
  const { id } = slot;
  const [mode, setMode] = useState<'rename' | 'delete' | null>(null);
  const [note, setNote] = useState(slot.note ?? '');
  const invalid = mode === 'rename' && (note.length > data.limit || /[\p{Cc}\p{Cf}]/u.test(note));

  function submit() {
    if (!mode || invalid) return;
    sendAction(mode, mode === 'rename' ? { id, note } : { id });
    setMode(null);
  }

  return (
    <Section className="swk-panel swk-stack" size="xsmall">
      <ButtonGroup fullWidth>
        <Button size="small" selected={id === data.selected} title={slot.label}
          onClick={() => sendAction('select', { id })}>{slot.label}</Button>
        <Button size="small" onClick={() => { setNote(slot.note ?? ''); setMode('rename'); }}>{data.rename}</Button>
        <Button size="small" variant="danger" onClick={() => setMode('delete')}>{data.delete}</Button>
      </ButtonGroup>
      {mode && <>
        {mode === 'delete' ? <strong>{slot.question}</strong> : (
          <div className="swk-stack" onKeyDown={e => { if (e.key === 'Enter' && e.target instanceof HTMLInputElement) submit(); }}>
            <div className="swk-item__sub">{data.note} · {note.length}/{data.limit}</div>
            <Input value={note} state={invalid ? 'danger' : 'default'} onChange={setNote} />
          </div>
        )}
        <ButtonGroup fullWidth>
          <Button size="small" onClick={() => setMode(null)}>{data.cancel}</Button>
          <Button size="small" disabled={invalid} variant={mode === 'delete' ? 'danger' : 'primary'} onClick={submit}>
            {mode === 'delete' ? data.delete : data.save}
          </Button>
        </ButtonGroup>
      </>}
    </Section>
  );
}

export function ForensicSlotsView({ data }: { data: ForensicSlotsState }) {
  return (
    <div className="swk-stack swk-v-forensic">
      <ButtonGroup fullWidth>
        <Button selected={!data.applying} onClick={() => sendAction('read')}>{data.read}</Button>
        <Button selected={data.applying} onClick={() => sendAction('apply')}>{data.apply}</Button>
      </ButtonGroup>
      <div className="swk-panel__title">{data.capacity}</div>
      <div className="swk-stack swk-panel--scroll">
        {data.slots.length ? data.slots.map(slot => <SlotRow key={slot.id} slot={slot} data={data} />)
          : <Placeholder title={data.empty} />}
      </div>
    </div>
  );
}

interface Report {
  id: number;
  name: string;
  title: string;
  time: string;
  source: string;
  icon: string | null;
  package: string | null;
  origin: string | null;
  truncated: string | null;
  survey: string | null;
  hint: string | null;
  empty: string;
  sections: { title: string; icon: string | null; lines: string[] }[];
}

export interface ForensicHistoryState {
  version: number;
  device: string | null;
  mode: string;
  help: string;
  history: string;
  empty: string;
  clear: string;
  warning: string;
  cancel: string;
  confirm: string;
  print: string;
  compare: string;
  compareHint: string;
  showCompare: boolean;
  canPrint: boolean;
  pending: boolean;
  retry: string | null;
  result: string;
  noResult: string;
  entries: { id: number; name: string; time: string; hint: string }[];
  tray?: { status: string; sample: number; analyze: string; enabled: boolean; source?: string; icon?: string | null };
  report?: Report;
}

function Sprite({ id }: { id?: string | null }) {
  const versions = useSprites().protos;
  return id && versions[id] ? <img className="swk-sprite-img" alt="" width="24" height="24" src={protoSpriteUrl(id, versions[id])} /> : null;
}

function Details({ report }: { report: Report }) {
  const items = report.sections.map(({ title, lines, icon }, i) => ({
    id: String(i),
    title,
    meta: String(lines.length),
    content: (
      <div className="swk-row">
        <Sprite id={icon} />
        <div className="swk-stack">{lines.map((line, n) => <div key={n}>{line}</div>)}</div>
      </div>
    ),
  }));
  return (
    <>
      <strong>{report.name}</strong>
      <div className="swk-item__sub">{report.time}</div>
      <div className="swk-row"><Sprite id={report.icon} />{report.source}</div>
      {report.package && <div>{report.package}</div>}
      {report.origin && <div>{report.origin}</div>}
      {report.truncated && <strong>{report.truncated}</strong>}
      {report.survey && <div className="swk-panel__title">{report.survey}</div>}
      {!items.length ? <Placeholder title={report.empty} /> : report.survey
        ? report.sections.map(({ title, icon }) => <div key={title} className="swk-row"><Sprite id={icon} />{title}</div>)
        : <Accordion items={items} multiple collapsible defaultOpenIds={items.map(item => item.id)} />}
      {report.hint && <div className="swk-item__sub">{report.hint}</div>}
    </>
  );
}

export function ForensicHistoryView({ data }: { data: ForensicHistoryState }) {
  const { tray, report } = data;
  const [confirming, setConfirming] = useState<number | null>(null);
  return (
    <div className="swk-stack swk-v-forensic">
      <div className="swk-row">
        <Sprite id={data.device} />
        <div><strong>{data.mode}</strong><div className="swk-item__sub">{data.help}</div></div>
      </div>
      {tray && (
        <Section size="xsmall" className="swk-panel swk-row swk-row--wrap">
          <Sprite id={tray.icon} />
          <div className="swk-grow">{tray.source}<div className="swk-item__sub">{tray.status}</div></div>
          <Button variant="primary" disabled={!tray.enabled} onClick={() => sendAction('analyze', { id: tray.sample })}>{tray.analyze}</Button>
        </Section>
      )}
      {data.retry && <strong>{data.retry}</strong>}
      <div className="swk-v-forensic__columns">
        <Section size="xsmall" className="swk-panel swk-stack swk-panel--scroll">
          <div className="swk-panel__title">{data.history}</div>
          {confirming === data.version ? <>
            <strong>{data.warning}</strong>
            <ButtonGroup fullWidth>
              <Button size="small" onClick={() => setConfirming(null)}>{data.cancel}</Button>
              <Button size="small" variant="danger" onClick={() => {
                setConfirming(null);
                sendAction('clear', { version: data.version });
              }}>{data.confirm}</Button>
            </ButtonGroup>
          </> : <Button size="small" variant="danger" fullWidth disabled={!data.entries.length}
            onClick={() => setConfirming(data.version)}>{data.clear}</Button>}
          {data.entries.length ? data.entries.map(entry => (
            <div key={entry.id}>
              <Button selected={entry.id === report?.id} fullWidth title={entry.hint} disabled={data.pending}
                onClick={() => sendAction('select', { id: entry.id })}>{entry.name}</Button>
              <div className="swk-item__sub">{entry.time}</div>
            </div>
          )) : <Placeholder title={data.empty} />}
        </Section>
        <Section size="xsmall" className="swk-panel swk-stack swk-panel--scroll">
          <div className="swk-panel__title">{report?.title ?? data.result}</div>
          {report ? <>
            <ButtonGroup fullWidth>
              <Button size="small" disabled={!data.canPrint} onClick={() => sendAction('print', { id: report.id })}>{data.print}</Button>
              {data.showCompare && <Button size="small" title={data.compareHint} disabled={data.pending || !!data.retry}
                onClick={() => sendAction('compare', { id: report.id })}>{data.compare}</Button>}
            </ButtonGroup>
            <Details key={report.id} report={report} />
          </> : <Placeholder title={data.noResult} />}
        </Section>
      </div>
    </div>
  );
}
