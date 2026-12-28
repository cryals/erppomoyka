import { useState } from 'react';
import { Accordion, Button, Placeholder, Search } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface RetrievalState {
  revision: number;
  placeholder?: string;
  flavor?: string;
  version?: string;
  items?: { id: string; label: string; empty: boolean; sprite?: string }[];
  people?: { id: string; name: string; slots: { id: string; label: string; item: string }[] }[];
  remove?: string;
  empty?: string;
}

export function RetrievalView({ data, lang }: { data: RetrievalState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const sprites = useSprites().entities;
  const retrieve = (id: string) => sendAction('retrieve', { id, revision: data.revision });
  if (data.people) {
    return data.people.length ? <Accordion multiple collapsible items={data.people.map(person => ({
      id: person.id, title: person.name, meta: String(person.slots.length),
      content: <div className="swk-stack">{person.slots.map(slot => (
        <div className="swk-row" key={slot.id}>
          <div className="swk-grow">
            <span className="swk-item__sub">{slot.label}</span>
            <div>{slot.item}</div>
          </div>
          <Button size="small" onClick={() => retrieve(slot.id)}>{data.remove}</Button>
        </div>
      ))}</div>,
    }))} /> : <Placeholder title={data.empty ?? tr(lang, 'empty')} />;
  }
  const visible = data.items?.filter(item => item.label.toLowerCase().includes(query.trim().toLowerCase()));
  return (
    <div className="swk-stack swk-v-choice">
      <Search value={query} onChange={setQuery} placeholder={data.placeholder} />
      <div className="swk-stack swk-panel--scroll swk-grow">
        {!visible?.length && <Placeholder title={tr(lang, 'empty')} />}
        {visible?.map(item => item.empty ? (
          <div className="swk-item" key={item.id}>
            <span>{item.label}</span>
            <Button size="small" variant="danger" title={tr(lang, 'fridgeRemove')} onClick={() => retrieve(item.id)}>×</Button>
          </div>
        ) : (
          <Button key={item.id} size="large" title={item.label} fullWidth onClick={() => retrieve(item.id)}>
            {item.sprite && sprites[item.sprite] && <img className="swk-sprite-img" alt="" width={32} height={32}
              src={entitySpriteUrl(item.sprite, sprites[item.sprite])} />}
            {item.label}
          </Button>
        ))}
      </div>
      <div className="swk-row swk-item__sub"><span className="swk-grow">{data.flavor}</span>{data.version}</div>
    </div>
  );
}
