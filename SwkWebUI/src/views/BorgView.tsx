import { useRef, useState } from 'react';
import { Button, Input, Progress, Section } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

export interface BorgState {
  name: string;
  identifier?: string;
  maxLength: number;
  charge: number;
  chargeText: string;
  eject: string;
  hasBattery: boolean;
  brain: string;
  brainKey?: string;
  label: string;
  count: string;
  modules: { key: string; name: string; removable: boolean }[];
}

function BorgName({ data }: { data: BorgState }) {
  const [name, setName] = useState(data.name);
  const lastSent = useRef(data.name);
  const commit = () => {
    const next = name.trim();
    setName(next || lastSent.current);
    if (next && next !== lastSent.current) {
      lastSent.current = next;
      sendAction('rename', { name: next });
    }
  };

  return (
    <form className="swk-row" onSubmit={event => { event.preventDefault(); commit(); }} onBlur={commit}>
      <Input value={name} onChange={value => setName(value.slice(0, data.maxLength))} className="swk-grow" />
      {data.identifier && <strong>{data.identifier}</strong>}
    </form>
  );
}

export function BorgView({ data }: { data: BorgState }) {
  const sprites = useSprites().entities;
  const sprite = (key: string, size: number) => sprites[key] &&
    <img alt="" className="swk-sprite-img" src={entitySpriteUrl(key, sprites[key])} width={size} height={size} />;

  return (
    <div className="swk-stack" style={{ height: '100%', minHeight: 0 }}>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          {sprite('borg', 80)}
          <div className="swk-stack swk-grow">
            <BorgName key={data.name} data={data} />
            <div className="swk-row">
              <div className="swk-stack swk-grow">
                <span>{data.chargeText}</span>
                <Progress value={data.charge} max={100} variant="primary" />
              </div>
              <Button size="small" disabled={!data.hasBattery} onClick={() => sendAction('battery')}>{data.eject}</Button>
            </div>
            <div className="swk-row">
              {data.brainKey && sprite(data.brainKey, 32)}
              <Button fullWidth disabled={!data.brainKey} onClick={() => sendAction('brain')}>{data.brain}</Button>
            </div>
          </div>
        </div>
      </Section>
      <div className="swk-row">
        <span className="swk-panel__title swk-grow">{data.label}</span>
        <strong>{data.count}</strong>
      </div>
      <div className="swk-stack swk-panel--scroll swk-grow">
        {data.modules.map(module => (
          <div className="swk-item" key={module.key}>
            {sprite(module.key, 36)}
            <span className="swk-grow">{module.name}</span>
            {module.removable && <Button size="small" variant="danger"
              onClick={() => sendAction('module', { key: module.key })}>{data.eject}</Button>}
          </div>
        ))}
      </div>
    </div>
  );
}
