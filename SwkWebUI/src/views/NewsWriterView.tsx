import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Input, Placeholder, Textarea } from '@swk/components';
import { sendAction } from '../bridge';
import { DocumentMarkup, type Mark } from './DocumentMarkup';

type Article = { id: number; index: number; author: string; title: string; time: string };
type Labels = Record<string, string>;

export interface NewsWriterState {
  enabled: boolean;
  remaining: number;
  editor: number;
  requesting: boolean;
  draftTitle: string;
  draftContent: string;
  maxTitle: number;
  maxContent: number;
  count: string;
  empty: string;
  selected: number;
  loading: boolean;
  busy: boolean;
  labels: Labels;
  articles: Article[];
  help: Mark[];
  preview?: Mark[];
  thread?: {
    count: string;
    status?: string;
    moderate: boolean;
    locked: boolean;
    page: number;
    pages: number;
    pager: string;
    reactions: { count: number; title: string; selected: boolean }[];
    comments: { id: number; author: string; time: string; text: string }[];
  };
}

function Delete({ labels, remove }: { labels: Labels; remove: () => void }) {
  const [armed, setArmed] = useState(false);
  useEffect(() => {
    if (!armed) return;
    const timeout = window.setTimeout(() => setArmed(false), 3000);
    return () => window.clearTimeout(timeout);
  }, [armed]);
  return (
    <Button size="small" variant="danger" onClick={() => {
      if (armed) remove();
      setArmed(!armed);
    }}>{armed ? labels.confirm : labels.delete}</Button>
  );
}

function Discussion({ data, article }: { data: NewsWriterState; article: Article }) {
  const { thread, loading, busy, labels } = data;
  const command = (action: string, value?: number) => sendAction(action, { id: article.id, index: article.index, value });
  return (
    <div className="swk-stack">
      {loading && <span className="swk-item__sub">{labels.loading}</span>}
      {busy && (
        <div className="swk-row">
          <span className="swk-grow">{labels['open-busy']}</span>
          <Button size="small" onClick={() => command('retry')}>{labels['open-retry']}</Button>
        </div>
      )}
      {thread && (
        <>
          <div className="swk-row">
            <strong className="swk-grow">{thread.count}</strong>
            {thread.moderate && <Button disabled={loading} size="small" onClick={() => command('lock')}>
              {thread.locked ? labels.unlock : labels.lock}
            </Button>}
          </div>
          <ButtonGroup fullWidth>
            {thread.reactions.map((reaction, i) => (
              <Button key={i} size="small" disabled title={reaction.title} selected={reaction.selected}>
                {['▲', '▼', '☺', '‼', '♥'][i]} {reaction.count}
              </Button>
            ))}
          </ButtonGroup>
          {thread.status && <span className="swk-item__sub">{thread.status}</span>}
          {thread.comments.map(comment => (
            <div className="swk-stack" key={comment.id}>
              <div className="swk-row">
                <strong className="swk-grow">{comment.author}</strong>
                <span className="swk-item__sub">{comment.time}</span>
                {thread.moderate && <Delete labels={labels} remove={() => command('deleteComment', comment.id)} />}
              </div>
              <span style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{comment.text}</span>
            </div>
          ))}
          {thread.pages > 1 && (
            <div className="swk-row">
              <span className="swk-grow">{thread.pager}</span>
              <ButtonGroup>
                <Button size="small" disabled={loading || thread.page === 0}
                  onClick={() => command('page', thread.page - 1)}>{labels.newer}</Button>
                <Button size="small" disabled={loading || thread.page + 1 >= thread.pages}
                  onClick={() => command('page', thread.page + 1)}>{labels.older}</Button>
              </ButtonGroup>
            </div>
          )}
        </>
      )}
    </div>
  );
}

function Editor({ data, close }: { data: NewsWriterState; close: () => void }) {
  const { labels, maxTitle, maxContent } = data;
  const [title, setTitle] = useState(data.draftTitle);
  const [content, setContent] = useState(data.draftContent);
  const [help, setHelp] = useState(false);
  const valid = title.length <= maxTitle && content.length <= maxContent;
  const publishable = valid && !!title.trim() && !!content.trim() && data.enabled;
  const edit = (name: string, text: string) => {
    setTitle(name);
    setContent(text);
    if (name.length <= maxTitle && text.length <= maxContent) sendAction('draft', { title: name, content: text });
  };
  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      <div className="swk-row">
        <strong className="swk-grow">{labels['new-article']}</strong>
        <Button size="small" selected={help} onClick={() => setHelp(!help)}>?</Button>
      </div>
      <div className="swk-stack swk-panel--scroll swk-grow">
        {help && <DocumentMarkup marks={data.help} />}
        <div className="swk-row">
          <span>{labels['article-name-label']}</span>
          <Input className="swk-grow" value={title} onChange={next => edit(next, content)}
            state={title.length > maxTitle ? 'danger' : 'default'} />
          <span>{title.length}/{maxTitle}</span>
        </div>
        {data.preview ? <DocumentMarkup marks={data.preview} /> : (
          <Textarea rows={17} value={content} onChange={next => edit(title, next)}
            state={content.length > maxContent ? 'danger' : 'default'} />
        )}
      </div>
      <div className="swk-row">
        <span className="swk-grow">{!valid && labels.limit}</span>
        <span>{content.length}/{maxContent}</span>
      </div>
      <ButtonGroup fullWidth>
        <Button variant="danger" size="small" onClick={() => { edit('', ''); close(); }}>{labels.cancel}</Button>
        <Button size="small" disabled={!valid} onClick={() => { sendAction('draft', { title, content }); close(); }}>
          {labels.save}
        </Button>
        <Button size="small" selected={!!data.preview} disabled={!valid && !data.preview}
          onClick={() => sendAction(data.preview ? 'edit' : 'preview', data.preview ? {} : { content })}>
          {labels.preview}
        </Button>
        <Button size="small" variant="primary" disabled={!publishable}
          onClick={() => { sendAction('publish', { title, content }); close(); }}>{labels.publish}</Button>
      </ButtonGroup>
    </div>
  );
}

export function NewsWriterView({ data }: { data: NewsWriterState }) {
  const [closed, setClosed] = useState(0);
  const [seconds, setSeconds] = useState(Math.ceil(data.remaining));
  useEffect(() => {
    const until = performance.now() + data.remaining * 1000;
    setSeconds(Math.ceil(data.remaining));
    if (data.remaining <= 0) return;
    const timer = window.setInterval(() => {
      const remaining = Math.max(0, Math.ceil((until - performance.now()) / 1000));
      setSeconds(remaining);
      if (!remaining) window.clearInterval(timer);
    }, 500);
    return () => window.clearInterval(timer);
  }, [data.remaining]);
  if (data.editor > closed) return <Editor data={data} close={() => setClosed(data.editor)} />;
  const { labels } = data;
  return (
    <div className="swk-stack" style={{ height: '100%' }}>
      <div className="swk-row">
        <strong className="swk-grow">{data.count}</strong>
        <Button variant="primary" disabled={!data.enabled || data.requesting}
          onClick={() => sendAction('create')}>{seconds > 0 ? seconds : labels.create}</Button>
      </div>
      <div className="swk-stack swk-panel--scroll swk-grow">
        {!data.articles.length && <Placeholder title={data.empty} />}
        {data.articles.map(article => {
          const { id, index } = article;
          const open = id > 0 && data.selected === id;
          return (
            <div key={id || 'article-' + index} className="swk-item" style={{ display: 'block' }}>
              <div className="swk-stack">
                <strong style={{ overflowWrap: 'anywhere' }}>{article.title}</strong>
                <div className="swk-row">
                  <span className="swk-grow swk-item__sub">{article.author} · {article.time}</span>
                  <ButtonGroup>
                    <Button size="small" selected={open} disabled={id <= 0}
                      onClick={() => sendAction('discussion', { id, index })}>{labels.discussion}</Button>
                    <Delete labels={labels} remove={() => sendAction('delete', { id, index })} />
                  </ButtonGroup>
                </div>
                {open && <Discussion data={data} article={article} />}
              </div>
            </div>
          );
        })}
      </div>
      <span className="swk-item__sub">{labels.footer}</span>
    </div>
  );
}
