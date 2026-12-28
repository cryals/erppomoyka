import { useState } from 'react';
import { useSprites } from '../App';
import { Button, Search, ButtonGroup, Placeholder, Select, Text } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface ChoiceState {
  info: string | null;
  label: string | null;
  selected: string | null;
  revision?: number;
  count?: string;
  approve?: string;
  canApprove?: boolean;
  empty?: string;
  options: { value: string; label: string; detail?: string; sprite?: string; selected?: boolean; button?: string }[];
}

export function ChoiceView({ data, lang }: { data: ChoiceState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const sprites = useSprites().entities;
  const choose = (value: string) => sendAction('choose', { value, revision: data.revision });
  if (data.revision) {
    const filter = query.trim().toLowerCase();
    const options = data.options.filter(o => !filter || o.label.toLowerCase().includes(filter));
    return (
      <div className="swk-stack swk-v-choice">
        {data.info && <Text as="div">{data.info}</Text>}
        {data.options.length > 0 && <Search value={query} onChange={setQuery} placeholder={tr(lang, 'searchPlaceholder')} />}
        <div className="swk-stack swk-panel--scroll swk-grow">
          {!options.length && <Placeholder title={(!data.options.length && data.empty) || tr(lang, 'empty')} />}
          {options.map(o => o.button ? (
            <div className="swk-item" key={o.value}>
              {o.sprite && sprites[o.sprite] && <img className="swk-sprite-img" alt="" width={40} height={40}
                src={entitySpriteUrl(o.sprite, sprites[o.sprite])} />}
              <div className="swk-grow">
                <strong>{o.label}</strong>
                <div className="swk-item__sub">{o.detail}</div>
              </div>
              <Button size="small" selected={o.selected} onClick={() => choose(o.value)}>{o.button}</Button>
            </div>
          ) : (
            <Button fullWidth key={o.value} title={o.detail || o.label} onClick={() => choose(o.value)}>
              {o.label}
            </Button>
          ))}
        </div>
        {data.count && <span className="swk-panel__title">{data.count}</span>}
        {data.approve && <Button variant="primary" disabled={!data.canApprove}
          onClick={() => sendAction('approve', { revision: data.revision })}>{data.approve}</Button>}
      </div>
    );
  }
  return (
    <div className="swk-stack">
      {data.info && <Text as="div">{data.info}</Text>}
      {data.label && <span className="swk-panel__title">{data.label}</span>}
      {!data.options.length ? (
        <Placeholder title={tr(lang, 'empty')} />
      ) : data.label ? (
        <Select value={data.selected ?? data.options[0].value} options={data.options} onChange={choose} />
      ) : (
        <ButtonGroup orientation="vertical" fullWidth>
          {data.options.map(({ value, label }) => (
            <Button key={value} selected={data.selected === value} title={label} onClick={() => choose(value)}>{label}</Button>
          ))}
        </ButtonGroup>
      )}
    </div>
  );
}
