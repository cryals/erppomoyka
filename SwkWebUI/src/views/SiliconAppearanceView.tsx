import { useState } from 'react';
import { Button, ButtonGroup, Section } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import './SiliconAppearanceView.scss';

interface Appearance {
  id: string;
  name: string;
  prototype?: string;
  icon?: string;
  background?: string;
}

export interface SiliconAppearanceState {
  categories: string;
  options: string;
  confirm?: string;
  warning?: string;
  hint?: string;
  groups: (Appearance & { description?: string; selected?: string; items: Appearance[] })[];
}

function Preview({ item }: { item: Appearance }) {
  const { protos, entities } = useSprites();
  const { icon, background, prototype } = item;
  return (
    <span className="swk-v-appearance__preview">
      {background && entities[background] && <img alt="" src={entitySpriteUrl(background, entities[background])} />}
      {icon && entities[icon] && <img alt="" src={entitySpriteUrl(icon, entities[icon])} />}
      {prototype && protos[prototype] && <img alt="" src={protoSpriteUrl(prototype, protos[prototype])} />}
    </span>
  );
}

export function SiliconAppearanceView({ data, lang }: { data: SiliconAppearanceState; lang: SwkLang }) {
  const [index, setIndex] = useState(0);
  const [selected, setSelected] = useState(() => data.groups.map(group => group.selected));
  const [armed, setArmed] = useState(false);
  const group = data.groups[index];
  if (!group) return null;
  const choose = (item: string) => {
    setArmed(false);
    setSelected(prev => prev.map((id, i) => i === index ? item : id));
    if (!data.confirm) sendAction('choose', { group: group.id, item });
  };
  return (
    <div className="swk-v-appearance">
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{data.categories}</span>
        <div className="swk-panel--scroll">
          <ButtonGroup orientation="vertical" fullWidth>
            {data.groups.map((option, i) => (
              <Button key={option.id} title={option.name} selected={i === index}
                onClick={() => { setIndex(i); setArmed(false); }}>
                <span className="swk-v-appearance__caption">
                  {option.prototype && <Preview item={option} />}
                  {option.name}
                </span>
              </Button>
            ))}
          </ButtonGroup>
        </div>
      </Section>
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{data.options}</span>
        <div className="swk-panel--scroll swk-grow" key={group.id}>
          {group.description && <p>{group.description}</p>}
          {data.hint && <p className="swk-item__sub">{data.hint}</p>}
          <div className="swk-v-appearance__grid">
            {group.items.map(item => (
              <Button key={item.id} title={item.name} selected={selected[index] === item.id}
                onClick={() => choose(item.id)}>
                <Preview item={item} />
                <span className="swk-v-appearance__caption">{item.name}</span>
              </Button>
            ))}
          </div>
        </div>
        {data.confirm && <>
          <span className="swk-item__sub">{data.warning}</span>
          <Button variant={armed ? 'danger' : 'primary'} disabled={!selected[index]} onClick={() => {
            if (!armed) return setArmed(true);
            setArmed(false);
            sendAction('choose', { group: group.id, item: selected[index] });
          }}>{armed ? tr(lang, 'adminConfirmDanger') : data.confirm}</Button>
        </>}
      </Section>
    </div>
  );
}
