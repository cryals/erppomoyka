import { useRef, useState } from 'react';
import { Button, Input, Section, Tab } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';
import './IdCards.scss';

export interface AgentCardState {
  name: string;
  job: string;
  number: string;
  maxName: number;
  maxJob: number;
  settings: string;
  icons: string;
  nameLabel: string;
  jobLabel: string;
  numberLabel: string;
  os: string;
  flavor: string;
  footer: string;
  version: string;
  selected: string;
  sprite?: string;
  groups: { label: string; sprite: string; icons: { id: string; label: string; sprite: string }[] }[];
}

function CardField({ label, action, original, limit }: {
  label: string; action: 'name' | 'job' | 'number'; original: string; limit: number;
}) {
  const [value, setValue] = useState(original);
  const sent = useRef(original);
  const numeric = action === 'number';
  const commit = () => {
    if (numeric && !Number(value)) {
      setValue(sent.current);
      return;
    }
    const normalized = numeric ? value.padStart(4, '0') : value;
    setValue(normalized);
    if (normalized === sent.current) return;
    sent.current = normalized;
    sendAction(action, { value: normalized });
  };
  return (
    <form className="swk-v-id__row" onSubmit={event => { event.preventDefault(); commit(); }} onBlur={commit}>
      <span>{label}</span>
      <Input value={value} placeholder={numeric ? '#0000' : undefined}
        onChange={next => setValue((numeric ? next.replace(/\D/g, '') : next).slice(0, limit))} />
    </form>
  );
}

export function AgentCardView({ data }: { data: AgentCardState }) {
  const sprites = useSprites().entities;
  const [tab, setTab] = useState('settings');
  const [index, setIndex] = useState(() => Math.max(0,
    data.groups.findIndex(group => group.icons.some(icon => icon.id === data.selected))));
  const sprite = (key?: string, size = 22) => key && sprites[key] &&
    <img alt="" className="swk-sprite-img" width={size} height={size} src={entitySpriteUrl(key, sprites[key])} />;
  return (
    <div className="swk-stack swk-v-id">
      <Section className="swk-panel" size="xsmall">
        <div className="swk-row">
          {sprite(data.sprite, 42)}
          <div className="swk-grow">
            <strong>{data.name}</strong>
            <div className="swk-item__sub">{data.job}</div>
          </div>
          <span className="swk-item__sub">{data.os}</span>
        </div>
      </Section>
      <Tab items={[{ id: 'settings', label: data.settings }, { id: 'icons', label: data.icons }]}
        activeId={tab} onChange={setTab} />
      {tab === 'settings' ? (
        <div className="swk-stack swk-grow">
          <CardField key={'name-' + data.name} label={data.nameLabel} action="name" original={data.name} limit={data.maxName} />
          <CardField key={'job-' + data.job} label={data.jobLabel} action="job" original={data.job} limit={data.maxJob} />
          <CardField key={'number-' + data.number} label={data.numberLabel} action="number" original={data.number} limit={4} />
          <span className="swk-item__sub">{data.flavor}</span>
        </div>
      ) : (
        <div className="swk-split swk-v-id__groups">
          <div className="swk-stack swk-panel--scroll">
            {data.groups.map((group, i) => (
              <Button key={group.sprite} title={group.label} selected={i === index} onClick={() => setIndex(i)}>
                <span className="swk-v-id__icon">{sprite(group.sprite)}{group.label}</span>
              </Button>
            ))}
          </div>
          <div className="swk-panel--scroll swk-v-id__icons" key={index}>
            {data.groups[index]?.icons.map(icon => (
              <Button key={icon.id} title={icon.label} ariaLabel={icon.label} selected={icon.id === data.selected}
                onClick={() => sendAction('icon', { value: icon.id })}>
                {sprite(icon.sprite, 28) || icon.label}
              </Button>
            ))}
          </div>
        </div>
      )}
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.footer}</span>
        <span>{data.version}</span>
      </div>
    </div>
  );
}
