import { useEffect, useRef, useState } from 'react';
import { Button, Search } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';
import { RgbChannels } from './NavMapBeaconView';

export interface CrayonState {
  selected: string;
  editable: boolean;
  color: string;
  placeholder: string;
  sequence: number;
  drawn: string | null;
  groups: { name: string; items: { id: string }[] }[];
}

export function CrayonView({ data }: { data: CrayonState }) {
  const sprites = useSprites().entities;
  const [query, setQuery] = useState('');
  const [color, setColor] = useState(data.color);
  const [selected, setSelected] = useState(data.selected);
  const sequence = useRef(data.sequence);
  const pending = useRef<number | undefined>(undefined);
  useEffect(() => () => window.clearTimeout(pending.current), []);
  useEffect(() => setSelected(data.selected), [data.selected]);
  useEffect(() => { if (!pending.current) setColor(data.color); }, [data.color]);

  const choose = (value: string) => {
    setSelected(value);
    sendAction('decal', { value });
  };
  const search = (value: string) => {
    setQuery(value);
    const id = value.split(',')[0].trim();
    if (id !== selected && data.groups.some(g => g.items.some(i => i.id === id))) choose(id);
  };
  useEffect(() => {
    if (sequence.current === data.sequence) return;
    sequence.current = data.sequence;
    const comma = query.indexOf(',');
    if (comma >= 0 && query.slice(0, comma).trim().toLowerCase() === data.drawn?.toLowerCase())
      search(query.slice(comma + 1).trim());
  }, [data.sequence]);

  const filter = query.split(',')[0].trim().toLowerCase();
  return (
    <div className="swk-stack swk-v-crayon">
      {data.editable && <RgbChannels color={color} onChange={value => {
        setColor(value);
        window.clearTimeout(pending.current);
        pending.current = window.setTimeout(() => {
          pending.current = undefined;
          sendAction('color', { value });
        }, 45);
      }} />}
      <Search value={query} onChange={search} placeholder={data.placeholder} />
      <div className="swk-panel--scroll swk-grow">
        {data.groups.map(group => {
          const items = group.items.filter(i =>
            group.name.toLowerCase().includes(filter) || i.id.toLowerCase().includes(filter));
          return !!items.length && (
            <div key={group.name}>
              <span className="swk-panel__title">{group.name}</span>
              <div className="swk-v-crayon__grid">
                {items.map(({ id }) => (
                  <Button key={id} size="large" title={id} selected={selected === id} onClick={() => choose(id)}>
                    {sprites[id] ? <span className="swk-v-crayon__decal" style={{
                      backgroundColor: color,
                      maskImage: 'url(' + entitySpriteUrl(id, sprites[id]) + ')',
                    }} /> : id}
                  </Button>
                ))}
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
