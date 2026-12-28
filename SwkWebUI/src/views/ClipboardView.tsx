import { useEffect, useRef, useState } from 'react';
import { Button, ButtonGroup, Input, Placeholder } from '@swk/components';
import { sendAction } from '../bridge';

export interface ClipboardState {
  pen: string;
  editable: boolean;
  labels: Record<string, string>;
  papers: { id: number; paper: boolean; name: string }[];
  editor?: { session: number; id: number; title: string; hint: string; limit: number; pending: boolean };
}

function Rename({ data, editor }: { data: ClipboardState; editor: NonNullable<ClipboardState['editor']> }) {
  const [draft, setDraft] = useState<string>();
  const form = useRef<HTMLFormElement>(null);
  useEffect(() => { form.current?.querySelector('input')?.select(); }, []);
  const title = draft ?? editor.title;
  const valid = title.trim().length > 0 && title.length <= editor.limit && !/[\x00-\x1f\x7f-\x9f]/.test(title);
  const canSave = data.editable && !editor.pending && valid;
  return (
    <form className="swk-stack" ref={form} onSubmit={event => {
      event.preventDefault();
      if (canSave) sendAction('save', { id: editor.id, session: editor.session, title });
    }} onKeyDown={event => {
      if (event.key === 'Escape') {
        event.preventDefault();
        event.stopPropagation();
        sendAction('cancel');
      }
    }}>
      <span className="swk-item__sub">{editor.hint}</span>
      <div className="swk-row">
        <Input className="swk-grow" value={title} onChange={setDraft} state={valid ? 'default' : 'danger'}
          disabled={editor.pending} placeholder={data.labels['new-title']} />
        <ButtonGroup>
          <Button type="submit" variant="primary" disabled={!canSave}>{data.labels.save}</Button>
          <Button type="button" onClick={() => sendAction('cancel')}>{data.labels.cancel}</Button>
        </ButtonGroup>
      </div>
    </form>
  );
}

export function ClipboardView({ data }: { data: ClipboardState }) {
  const labels = data.labels;
  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      <div className="swk-item">
        <strong className="swk-grow">{data.pen}</strong>
        <Button size="small" disabled={!data.editable} onClick={() => sendAction('ejectPen')}>{labels['eject-pen']}</Button>
      </div>
      <span className="swk-panel__title">{labels.documents} · {data.papers.length}</span>
      <div className="swk-stack swk-panel--scroll swk-grow">
        {!data.papers.length && <Placeholder title={labels.empty} />}
        {data.papers.map(({ id, name, paper }) => (
          <div className="swk-item" style={{ flexWrap: 'wrap' }} key={id}>
            <div className="swk-grow" style={{ minWidth: '10em' }}>
              {paper ? <Button variant="link" title={labels.read + ' · ' + name} onClick={() => sendAction('read', { id })}>
                {name}
              </Button> : name}
            </div>
            <ButtonGroup>
              {paper && ['write', 'sign', 'rename'].map(action => (
                <Button key={action} size="small" title={data.editable ? labels[action] : labels['attach-first']}
                  disabled={!data.editable || (action === 'rename' && data.editor?.pending)}
                  selected={action === 'rename' && data.editor?.id === id}
                  onClick={() => sendAction(action, { id })}>{labels[action]}</Button>
              ))}
              <Button size="small" variant="secondary" onClick={() => sendAction('eject', { id })}>{labels.eject}</Button>
            </ButtonGroup>
          </div>
        ))}
      </div>
      {data.editor && <Rename key={data.editor.session} data={data} editor={data.editor} />}
    </div>
  );
}
