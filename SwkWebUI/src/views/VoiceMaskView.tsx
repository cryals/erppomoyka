import { useEffect, useRef, useState } from 'react';
import { Button, ButtonGroup, Input, Select } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

type Option = { value: string; label: string };

export interface VoiceMaskState {
  name: string;
  verb: string;
  active: boolean;
  accentHide: boolean;
  jobIcon: string | null;
  info: string;
  submit: string;
  speech: string;
  toggle: string;
  accent: string;
  job: string;
  verbs: Option[];
  icons: Option[];
}

export function VoiceMaskView({ data }: { data: VoiceMaskState }) {
  const { entities } = useSprites();
  const [name, setName] = useState(data.name);
  const grid = useRef<HTMLDivElement>(null);
  const [columns, setColumns] = useState(6);
  useEffect(() => setName(data.name), [data.name]);
  useEffect(() => {
    const observer = new ResizeObserver(([entry]) => {
      setColumns(Math.max(1, Math.min(10, Math.floor(entry.contentRect.width / 42))));
    });
    observer.observe(grid.current!);
    return () => observer.disconnect();
  }, []);

  return (
    <div className="swk-stack">
      <span>{data.info}</span>
      <form className="swk-row" onSubmit={(event) => {
        event.preventDefault();
        sendAction('name', { value: name });
      }}>
        <Input className="swk-grow" value={name} onChange={setName} />
        <Button type="submit" variant="primary">{data.submit}</Button>
      </form>
      <div className="swk-row swk-row--wrap">
        <span>{data.speech}</span>
        <Select className="swk-grow" options={data.verbs} value={data.verb}
          onChange={(value) => sendAction('verb', { value })} />
      </div>
      <ButtonGroup orientation="vertical" fullWidth>
        <Button selected={data.accentHide} onClick={() => sendAction('accent')}>{data.accent}</Button>
        <Button selected={data.active} onClick={() => sendAction('toggle')}>{data.toggle}</Button>
      </ButtonGroup>
      <span className="swk-panel__title">{data.job}</span>
      <div ref={grid}>
        {Array.from({ length: Math.ceil(data.icons.length / columns) }, (_, row) => (
          <div key={row}>
            <ButtonGroup>
              {data.icons.slice(row * columns, (row + 1) * columns).map(({ label, value }) => (
                <Button key={value} title={label} ariaLabel={label} size="small"
                  selected={data.jobIcon === value} onClick={() => sendAction('icon', { value })}>
                  {entities[value]
                    ? <img className="swk-sprite-img" src={entitySpriteUrl(value, entities[value])}
                        width={20} height={20} alt="" />
                    : label.slice(0, 2)}
                </Button>
              ))}
            </ButtonGroup>
          </div>
        ))}
      </div>
    </div>
  );
}
