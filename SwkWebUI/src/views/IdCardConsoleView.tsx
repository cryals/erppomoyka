import { useState } from 'react';
import { Button, ButtonGroup, Input, Search, Section, Select } from '@swk/components';
import { sendAction } from '../bridge';
import './IdCards.scss';

export interface IdCardConsoleState {
  revision: number;
  editable: boolean;
  privileged: string;
  target: string;
  privilegedLabel: string;
  targetLabel: string;
  privilegedAction: string;
  targetAction: string;
  manifest: string;
  nameLabel: string;
  jobLabel: string;
  presetLabel: string;
  name: string;
  job: string;
  maxName: number;
  maxJob: number;
  save: string;
  all: string;
  none: string;
  search: string;
  preset: string;
  jobs: { value: string; label: string }[];
  access: { id: string; name: string; selected: boolean; allowed: boolean }[];
}

function CardEditor({ data }: { data: IdCardConsoleState }) {
  const [name, setName] = useState(data.name);
  const [job, setJob] = useState(data.job);
  const [query, setQuery] = useState('');
  const filter = query.trim().toLowerCase();
  const editable = data.access.some(level => level.allowed);
  const submit = (action: string, id?: string) => sendAction(action, { revision: data.revision, name, job, id });
  return (
    <>
      <Section size="xsmall" className="swk-panel">
        <form className="swk-v-id__row" onSubmit={event => { event.preventDefault(); submit('save'); }}>
          <span>{data.nameLabel}</span>
          <Input value={name} disabled={!data.editable} onChange={value => setName(value.slice(0, data.maxName))} />
          <Button type="submit" disabled={!data.editable || name === data.name}>{data.save}</Button>
        </form>
        <form className="swk-v-id__row" onSubmit={event => { event.preventDefault(); submit('save'); }}>
          <span>{data.jobLabel}</span>
          <Input value={job} disabled={!data.editable} onChange={value => setJob(value.slice(0, data.maxJob))} />
          <Button type="submit" disabled={!data.editable || job === data.job}>{data.save}</Button>
        </form>
        <div className="swk-v-id__row">
          <span>{data.presetLabel}</span>
          <Select options={data.jobs} disabled={!data.editable || !data.jobs.length}
            value={data.preset} onChange={id => submit('preset', id)} />
        </div>
      </Section>
      <div className="swk-row swk-row--wrap">
        <Search value={query} onChange={setQuery} className="swk-grow" placeholder={data.search} />
        <ButtonGroup>
          <Button disabled={!editable} onClick={() => submit('all')}>{data.all}</Button>
          <Button disabled={!editable} onClick={() => submit('none')}>{data.none}</Button>
        </ButtonGroup>
      </div>
      <div className="swk-panel--scroll swk-grow swk-v-id__access">
        {data.access.filter(level => level.name.toLowerCase().includes(filter)).map(level => (
          <Button key={level.id} selected={level.selected} disabled={!level.allowed}
            title={level.name} onClick={() => submit('toggle', level.id)}>
            <span className="swk-v-id__caption">{level.name}</span>
          </Button>
        ))}
      </div>
    </>
  );
}

export function IdCardConsoleView({ data }: { data: IdCardConsoleState }) {
  return (
    <div className="swk-stack swk-v-id">
      <Section size="xsmall" className="swk-panel">
        {(['privileged', 'target'] as const).map(slot => (
          <div key={slot} className="swk-v-id__row">
            <span>{slot === 'privileged' ? data.privilegedLabel : data.targetLabel}</span>
            <strong>{data[slot]}</strong>
            <Button onClick={() => sendAction(slot, { revision: data.revision })}>
              {slot === 'privileged' ? data.privilegedAction : data.targetAction}
            </Button>
          </div>
        ))}
        <Button fullWidth onClick={() => sendAction('manifest', { revision: data.revision })}>{data.manifest}</Button>
      </Section>
      <CardEditor key={JSON.stringify([data.editable, data.name, data.job, data.preset])} data={data} />
    </div>
  );
}
