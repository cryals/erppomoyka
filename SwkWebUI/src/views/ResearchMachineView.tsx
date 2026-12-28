import { Button, ButtonGroup, Label, Placeholder, Progress, Section, Select } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

export interface DiskConsoleState {
  total: string;
  cost: string;
  server: string;
  print: string;
  canPrint: boolean;
}

export function DiskConsoleView({ data }: { data: DiskConsoleState }) {
  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <strong>{data.total}</strong>
        <span>{data.cost}</span>
      </Section>
      <ButtonGroup fullWidth>
        <Button onClick={() => sendAction('serverList')}>{data.server}</Button>
        <Button variant="primary" icon="print" disabled={!data.canPrint}
          onClick={() => sendAction('print')}>{data.print}</Button>
      </ButtonGroup>
    </div>
  );
}

export interface ResearchMachineState {
  heading?: string;
  empty: string;
  servers?: {
    id: number;
    name: string;
    sprite?: string;
    enabled: boolean;
    status: string;
    network: string;
    authority: string;
    toggle: string;
    balances: string;
    rates: string;
    logs: string;
  }[];
  server?: string;
  connection?: string;
  item?: string;
  sprite?: string;
  selected?: string;
  methods?: { value: string; label: string }[];
  run?: string;
  eject?: string;
  canEject?: boolean;
  perform?: string;
  experiments?: {
    id: string;
    name: string;
    description: string;
    goal: string;
    summary: string;
    progress: number;
    target: number;
  }[];
  last?: string;
  subject?: string;
  result?: string;
}

export function ResearchMachineView({ data }: { data: ResearchMachineState }) {
  const versions = useSprites().entities;
  const sprite = (id?: string) => id && versions[id] ? (
    <img alt="" width={48} height={48} className="swk-sprite-img" src={entitySpriteUrl(id, versions[id])} />
  ) : null;
  return (
    <div className="swk-stack" style={{ overflowWrap: 'anywhere' }}>
      {data.server && (
        <div className="swk-row" style={{ flexWrap: 'wrap' }}>
          <strong className="swk-grow">{data.connection}</strong>
          <Button size="small" variant="secondary" onClick={() => sendAction('serverList')}>{data.server}</Button>
        </div>
      )}
      {data.item && (
        <Section size="xsmall" className="swk-panel">
          <div className="swk-row">{sprite(data.sprite)}<strong>{data.item}</strong></div>
          {!!data.methods?.length && (
            <Select value={data.selected ?? data.methods[0].value} options={data.methods}
              onChange={value => sendAction('method', { value })} />
          )}
          {data.run && (
            <ButtonGroup fullWidth>
              <Button variant="danger" onClick={() => sendAction('run')}>{data.run}</Button>
              <Button disabled={!data.canEject} onClick={() => sendAction('eject')}>{data.eject}</Button>
            </ButtonGroup>
          )}
          {data.perform && <Button variant="primary" onClick={() => sendAction('perform')}>{data.perform}</Button>}
        </Section>
      )}
      {data.last && (
        <Section size="xsmall" className="swk-panel">
          <span className="swk-panel__title">{data.last}</span>
          {data.subject && <span>{data.subject}</span>}
          <span>{data.result}</span>
        </Section>
      )}
      {data.heading && <span className="swk-panel__title">{data.heading}</span>}
      {(data.servers?.length === 0 || data.experiments?.length === 0) && <Placeholder title={data.empty} />}
      {data.servers?.map(server => (
        <Section size="xsmall" className="swk-panel" key={server.id}>
          <div className="swk-row" style={{ flexWrap: 'wrap' }}>
            {sprite(server.sprite)}
            <strong className="swk-grow">{server.name}</strong>
            <Button size="small" variant={server.enabled ? 'danger' : 'primary'}
              onClick={() => sendAction('toggle', { id: server.id })}>{server.toggle}</Button>
          </div>
          <div>{server.network} · {server.authority}</div>
          <div><Label variant={server.enabled ? 'success' : 'default'}>{server.status}</Label></div>
          <div>{server.rates}</div>
          <div>{server.balances}</div>
          <div className="swk-item__sub">{server.logs}</div>
        </Section>
      ))}
      {data.experiments?.map(entry => (
        <Section size="xsmall" className="swk-panel" key={entry.id}>
          <strong>{entry.name}</strong>
          <div>{entry.description}</div>
          <div>{entry.goal}</div>
          <Progress variant="primary" value={entry.progress} max={Math.max(entry.target, 1)} />
          <div className="swk-item__sub">{entry.summary}</div>
        </Section>
      ))}
    </div>
  );
}
