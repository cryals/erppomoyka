import { useEffect, useRef, useState } from 'react';
import { Alert, Button, ButtonGroup, Label, Placeholder, Progress, Search, Section } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import '../styles/research-console.scss';

interface Tech {
  id: string;
  name: string;
  icon: string;
  discipline: string;
  status: 'Researched' | 'Available' | 'PrereqsMet' | 'Unavailable';
  x: number;
  y: number;
  parents: string[];
}

interface Details {
  id: string;
  canBuy: boolean;
  buy: string;
  warning: string | null;
  costLabel: string;
  costs: { name: string; original: number; amount: number; balance: number }[];
  experimentLabel: string;
  experiments: { name: string; complete: boolean }[];
  parentLabel: string;
  parents: { id: string; name: string; complete: boolean }[];
  noRequirements: string;
  unlockLabel: string;
  noUnlocks: string;
  unlocks: { name: string; description?: string; icon?: string; product?: string }[];
}

interface Journal {
  experimentsLabel: string;
  emptyExperiments: string;
  logsLabel: string;
  emptyLogs: string;
  experiments: { id: string; name: string; status: string; progress: number; target: number; reward: string }[];
  logs: { category: string; time: string; message: string }[];
}

export interface ResearchConsoleState {
  networkLabel: string;
  network: string;
  serverList: string;
  journal: string;
  recenter: string;
  empty: string;
  balances: { name: string; amount: number }[];
  disciplines?: { icon: string; name: string; percent: number }[];
  nodes?: Tech[];
  selection?: Details;
  history?: Journal;
}

function plain(text: string) {
  return text.replace(/\[color=[^\]]+\]|\[\/color\]/gi, '');
}

function JournalPanels({ history }: { history: Journal }) {
  return (
    <div className="swk-rd__columns swk-rd__history">
      <Section size="xsmall" className="swk-panel">
        <strong className="swk-panel__title">{history.experimentsLabel}</strong>
        <div className="swk-rd__scroll">
          {!history.experiments.length && <Placeholder title={history.emptyExperiments} />}
          {history.experiments.map(item => (
            <div className="swk-stack swk-rd__record" key={item.id}>
              <strong>{item.name}</strong>
              <div className="swk-row swk-row--wrap">
                <Label>{item.status}</Label>
                <span>{item.progress} / {item.target}</span>
              </div>
              <Progress value={item.progress} max={Math.max(item.target, 1)} />
              <span className="swk-item__sub">{item.reward}</span>
            </div>
          ))}
        </div>
      </Section>
      <Section size="xsmall" className="swk-panel">
        <strong className="swk-panel__title">{history.logsLabel}</strong>
        <div className="swk-rd__scroll">
          {!history.logs.length && <Placeholder title={history.emptyLogs} />}
          {history.logs.map((log, index) => (
            <div className="swk-rd__record" key={index}>
              <div className="swk-item__sub">{log.time} · {log.category}</div>
              {log.message}
            </div>
          ))}
        </div>
      </Section>
    </div>
  );
}

function Sprite({ icon, product, size }: { icon?: string; product?: string; size: number }) {
  const versions = useSprites();
  const url = icon && versions.entities[icon] ? entitySpriteUrl(icon, versions.entities[icon])
    : product && versions.protos[product] ? protoSpriteUrl(product, versions.protos[product]) : null;
  return url ? <img src={url} draggable={false} width={size} height={size} alt="" className="swk-sprite-img" /> : null;
}

function TechnologyPanel({ detail, go }: { detail: Details; go: (id: string) => void }) {
  return (
    <>
      {detail.warning && <Alert variant="warning">{plain(detail.warning)}</Alert>}
      <span className="swk-panel__title">{detail.costLabel}</span>
      {detail.costs.map(cost => (
        <div key={cost.name} className="swk-row swk-row--wrap">
          <span className="swk-grow">{cost.name}</span>
          {cost.original > cost.amount && (
            <>
              <s>{cost.original}</s>
              <Label variant="success">−{Math.round(1000 * (1 - cost.amount / cost.original)) / 10}%</Label>
            </>
          )}
          <strong className={cost.balance < cost.amount ? 'swk-rd__short' : ''}>{cost.amount}</strong>
        </div>
      ))}
      <Button fullWidth variant="primary" disabled={!detail.canBuy}
        onClick={() => sendAction('buy', { id: detail.id })}>{detail.buy}</Button>
      {!!detail.experiments.length && <span className="swk-panel__title">{detail.experimentLabel}</span>}
      {detail.experiments.map((item, i) => <div key={i}>{item.complete ? '✓' : '○'} {item.name}</div>)}
      {!!detail.parents.length && <span className="swk-panel__title">{detail.parentLabel}</span>}
      {detail.parents.map(parent => (
        <Button key={parent.id} fullWidth size="small" title={parent.name}
          onClick={() => go(parent.id)}>{parent.complete ? '✓ ' : ''}{parent.name}</Button>
      ))}
      {!detail.parents.length && !detail.experiments.length && <div>{plain(detail.noRequirements)}</div>}
      <span className="swk-panel__title">{detail.unlockLabel}</span>
      {!detail.unlocks.length && <span className="swk-item__sub">{detail.noUnlocks}</span>}
      {detail.unlocks.map((item, index) => (
        <div key={index} className="swk-row" title={item.description}>
          <Sprite icon={item.icon} product={item.product} size={32} />
          <span>{item.name}</span>
        </div>
      ))}
    </>
  );
}

const cell = 150;
const initial = { x: 82, y: 0, scale: 1 };

export function ResearchConsoleView({ data, lang }: { data: ResearchConsoleState; lang: SwkLang }) {
  const viewport = useRef<HTMLDivElement>(null);
  const surface = useRef<HTMLDivElement>(null);
  const camera = useRef({ ...initial });
  const drag = useRef<{ x: number; y: number } | null>(null);
  const [query, setQuery] = useState('');
  const [selection, setSelection] = useState('');
  const nodes = data.nodes ?? [];
  const byId = new Map(nodes.map(node => [node.id, node]));
  const selected = byId.get(selection) ?? byId.get(data.selection?.id ?? '');
  const matching = nodes.filter(node => node.name.toLowerCase().includes(query.trim().toLowerCase()));

  function paint() {
    const { x, y, scale } = camera.current;
    if (surface.current) surface.current.style.transform = 'translate(' + x + 'px,' + y + 'px) scale(' + scale + ')';
  }

  function zoom(step: number, x: number, y: number) {
    const view = camera.current;
    const scale = Math.max(0.5, Math.min(2, view.scale + step * 0.125));
    view.x = x - (x - view.x) * scale / view.scale;
    view.y = y - (y - view.y) * scale / view.scale;
    view.scale = scale;
    paint();
  }

  const isJournal = !!data.history;
  useEffect(() => {
    const element = viewport.current;
    if (!element) return;
    paint();
    const wheel = (event: WheelEvent) => {
      event.preventDefault();
      const bounds = element.getBoundingClientRect();
      zoom(-Math.sign(event.deltaY), event.clientX - bounds.left, event.clientY - bounds.top - bounds.height / 2);
    };
    element.addEventListener('wheel', wheel, { passive: false });
    return () => element.removeEventListener('wheel', wheel);
  }, [isJournal]);

  function select(id: string, focus = false) {
    const node = byId.get(id);
    if (!node) return;
    if (focus) {
      const cam = camera.current;
      cam.x = (viewport.current?.clientWidth ?? 0) / 2 - node.x * cell * cam.scale;
      cam.y = -node.y * cell * cam.scale;
      paint();
    }
    setSelection(id);
    sendAction('select', { id });
  }

  return (
    <div className="swk-stack swk-rd">
      <div className="swk-row swk-row--wrap">
        <strong className="swk-grow">{plain(data.networkLabel)} {data.network}</strong>
        <ButtonGroup>
          <Button size="small" onClick={() => sendAction('serverList')}>{data.serverList}</Button>
          <Button size="small" selected={isJournal} onClick={() => sendAction('journal')}>{data.journal}</Button>
        </ButtonGroup>
      </div>
      <div className="swk-row swk-row--wrap">
        {data.balances.map(point => <Label key={point.name} variant="success">{point.name} · {point.amount}</Label>)}
        {data.disciplines?.map(d => (
          <span className="swk-row" key={d.icon} title={d.name}>
            <Sprite icon={d.icon} size={23} />{d.percent}%
          </span>
        ))}
      </div>
      {data.history ? <JournalPanels history={data.history} /> : (
        <div className="swk-rd__columns">
          <div className="swk-stack swk-rd__map">
            <div className="swk-row">
              <Search value={query} onChange={setQuery} className="swk-grow" placeholder={tr(lang, 'searchPlaceholder')} />
              <ButtonGroup>
                <Button size="small" onClick={() => zoom(-1, (viewport.current?.clientWidth ?? 0) / 2, 0)}>−</Button>
                <Button size="small" onClick={() => { camera.current = { ...initial }; paint(); }}>{data.recenter}</Button>
                <Button size="small" onClick={() => zoom(1, (viewport.current?.clientWidth ?? 0) / 2, 0)}>+</Button>
              </ButtonGroup>
            </div>
            <div ref={viewport} className="swk-rd__viewport"
              onPointerDown={event => {
                if (event.button !== 0 || (event.target as Element).closest('button')) return;
                event.currentTarget.setPointerCapture(event.pointerId);
                drag.current = { x: event.clientX - camera.current.x, y: event.clientY - camera.current.y };
              }}
              onPointerMove={event => {
                if (!drag.current) return;
                camera.current.x = event.clientX - drag.current.x;
                camera.current.y = event.clientY - drag.current.y;
                paint();
              }}
              onLostPointerCapture={() => { drag.current = null; }}>
              {!nodes.length && <Placeholder title={data.empty} />}
              <div ref={surface} className="swk-rd__surface">
                <svg width="1" height="1" className="swk-rd__links" aria-hidden="true">
                  {nodes.map(node => node.parents.map(id => {
                    const parent = byId.get(id);
                    if (!parent) return null;
                    const distance = Math.abs(parent.x - node.x) + Math.abs(parent.y - node.y);
                    if (distance > 12) return null;
                    const mx = (node.x + parent.x) * cell / 2;
                    return <path key={node.id + ':' + id}
                      d={['M', parent.x * cell, parent.y * cell, 'H', mx, 'V', node.y * cell, 'H', node.x * cell].join(' ')}
                      className={node.id === selected?.id ? 'swk-rd__active' : undefined}
                      strokeDasharray={distance > 6 ? '8 5' : undefined} />;
                  }))}
                </svg>
                {nodes.map(node => (
                  <div key={node.id} className={'swk-rd__node swk-rd__' + node.status}
                    style={{ left: node.x * cell, top: node.y * cell }}>
                    <Button className="swk-rd__tile" square ariaLabel={node.name} title={node.name}
                      selected={selected?.id === node.id} onClick={() => select(node.id)}>
                      <Sprite icon={node.icon} size={42} />
                    </Button>
                    <span className="swk-rd__stamp"><Sprite icon={node.discipline} size={20} /></span>
                    <div className="swk-rd__caption">{node.name}</div>
                  </div>
                ))}
              </div>
            </div>
          </div>
          <Section size="xsmall" className="swk-panel">
            <div className="swk-rd__scroll" key={query || selected?.id}>
              {!query && selected ? (
                <>
                  <div className="swk-row">
                    <Sprite icon={selected.icon} size={42} />
                    <strong>{selected.name}</strong>
                  </div>
                  {data.selection?.id === selected.id && (
                    <TechnologyPanel detail={data.selection} go={id => select(id, true)} />
                  )}
                </>
              ) : (
                <>
                  {!matching.length && <Placeholder title={tr(lang, 'empty')} />}
                  {matching.map(node => (
                    <Button key={node.id} fullWidth title={node.name} selected={selected?.id === node.id}
                      onClick={() => { setQuery(''); select(node.id, true); }}>{node.name}</Button>
                  ))}
                </>
              )}
            </div>
          </Section>
        </div>
      )}
    </div>
  );
}
