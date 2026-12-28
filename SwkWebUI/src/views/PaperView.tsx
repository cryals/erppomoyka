import { useEffect, useRef, useState } from 'react';
import { Button, ButtonGroup, Input, Textarea } from '@swk/components';
import { DocumentMarkup, type Mark } from './DocumentMarkup';
import { assetUrl, sendAction } from '../bridge';

export interface PaperState {
  text: string;
  revision: number;
  editing: boolean;
  limit: number;
  pending: boolean;
  ack: number;
  accepted: number;
  error?: string;
  save: string;
  cancel: string;
  fill: string;
  sign: string;
  help?: string;
  conflict: string;
  saving: string;
  blank: string;
  background: string;
  tile: boolean;
  content?: string;
  header?: string;
  footer?: string;
  ink?: string;
  tint?: string;
  lines: number;
  nodes: Mark[];
  stamps: { name: string; color: string; image?: string }[];
}

function Document({ data }: { data: PaperState }) {
  const [active, setActive] = useState<Mark>();
  const [drafts, setDrafts] = useState<Record<number, string>>({});
  const submit = (field: number, value: string) => {
    sendAction('field', { revision: data.revision, field, value });
    setActive(undefined);
  };
  const field = active?.field;
  const draft = field != null ? drafts[field] ?? '' : '';
  const valid = !!draft && draft.length <= data.limit;
  return (
    <>
      {data.text ? <DocumentMarkup marks={data.nodes} renderField={(node, index) => (
        <Button key={index} size="small" disabled={node.field == null} onClick={() => {
          if (node.field == null) return;
          if (node.kind === 'signature') submit(node.field, '');
          else setActive(node);
        }}>{node.kind === 'check' ? '☐' : node.kind === 'signature' ? data.sign : data.fill}</Button>
      )} /> : data.blank}
      {field != null && (
        <form className="swk-item" style={{ position: 'sticky', bottom: 0 }} onSubmit={event => {
          event.preventDefault();
          if (valid) submit(field, draft);
        }}>
          {active?.kind === 'check' ? (
            <ButtonGroup fullWidth>
              {['☐', '✔', '✖'].map(value => (
                <Button key={value} onClick={() => submit(field, value)}>{value}</Button>
              ))}
            </ButtonGroup>
          ) : (
            <>
              <Input value={draft} className="swk-grow" state={draft.length > data.limit ? 'danger' : 'default'}
                onChange={value => setDrafts(previous => ({ ...previous, [field]: value }))} />
              <Button type="submit" variant="primary" disabled={!valid}>{data.save}</Button>
            </>
          )}
          <Button type="button" onClick={() => setActive(undefined)}>{data.cancel}</Button>
        </form>
      )}
    </>
  );
}

export function PaperView({ data }: { data: PaperState }) {
  const [draft, setDraft] = useState<{ value: string; revision: number }>();
  const submitted = useRef<string | undefined>(undefined);
  const lastAck = useRef(data.ack);
  useEffect(() => {
    if (data.ack === lastAck.current) return;
    lastAck.current = data.ack;
    const saved = submitted.current;
    setDraft(before => !before || before.value === saved ? undefined : { ...before, revision: data.accepted });
    submitted.current = undefined;
  }, [data.ack, data.accepted]);
  const revision = draft?.revision ?? data.revision;
  const value = draft?.value ?? data.text;
  const conflict = !data.pending && revision < data.revision;
  const disabled = !data.pending && (conflict || value.length > data.limit);
  const save = () => {
    if (disabled) return;
    if (!data.pending) submitted.current = value;
    sendAction('save', { value, revision });
  };
  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      <div className="swk-panel--scroll swk-grow" style={{
        padding: 18, color: data.ink ?? '#191919', backgroundColor: data.tint ?? 'white',
        backgroundImage: 'url("' + assetUrl(data.background) + '")', backgroundBlendMode: 'multiply',
        backgroundSize: data.tile ? 'auto' : '100% 100%', lineHeight: '21px', fontSize: 15,
      }}>
        <div style={{ backgroundImage: data.content && 'url("' + assetUrl(data.content) + '")',
          backgroundSize: '100% ' + (data.lines * 21) + 'px' }}>
          {data.header && <img src={assetUrl(data.header)} alt="" style={{ display: 'block', margin: 'auto', maxWidth: '100%' }} />}
          {data.editing || draft || data.pending ? (
            <div onKeyDown={event => {
              if ((event.ctrlKey || event.metaKey) && event.key === 'Enter') {
                event.preventDefault();
                save();
              }
            }}>
              <Textarea rows={15} value={value}
                onChange={next => setDraft({ value: next, revision })} />
              {data.help && <small>{data.help}</small>}
            </div>
          ) : <Document key={data.revision} data={data} />}
          {data.footer && <img src={assetUrl(data.footer)} alt="" style={{ display: 'block', margin: 'auto', maxWidth: '100%' }} />}
        </div>
        <div className="swk-row" style={{ flexWrap: 'wrap', paddingTop: 16 }}>
          {data.stamps.map((stamp, i) => stamp.image
            ? <img key={i} src={assetUrl(stamp.image)} alt={stamp.name} title={stamp.name} style={{ maxWidth: '100%' }} />
            : <strong key={i} style={{ color: stamp.color, border: '2px solid currentColor', padding: '4px 8px',
              transform: 'rotate(' + ((i * 13) % 17 - 7) + 'deg)' }}>{stamp.name}</strong>)}
        </div>
      </div>
      {(data.editing || draft || data.pending) && (
        <div className="swk-row">
          <span className="swk-grow">{data.pending ? data.saving : conflict ? data.conflict : data.error}</span>
          <span>{value.length}/{data.limit}</span>
          <Button variant="primary" disabled={disabled} onClick={save}>{data.save}</Button>
        </div>
      )}
    </div>
  );
}
