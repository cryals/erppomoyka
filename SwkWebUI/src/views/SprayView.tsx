import { useState } from 'react';
import { Button, ButtonGroup, Input, Search, Select, Tab } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { RgbChannels } from './NavMapBeaconView';

interface Swatch { color: string; name: string }
interface Decals {
  decals: { id: string }[];
  palettes: { name: string; colors: Swatch[] }[];
  snap: boolean;
  picker: boolean;
  tint: string | null;
  angle: number;
  selected: string;
  angleLabel: string;
  resetLabel: string;
  customLabel: string;
  snapLabel: string;
}

export type SprayState = {
  index: number;
  tabs: { label: string }[];
} & (Decals | { colors: (Swatch & { id: string })[]; pipe: string } | {
  groups: { id: string; name: string; selected: string; items: { id: string; name: string; prototype: string }[] }[];
});

function DecalTools({ data, lang }: { data: Decals; lang: SwkLang }) {
  const [palette, setPalette] = useState('0');
  const [query, setQuery] = useState('');
  const [angle, setAngle] = useState(String(data.angle));
  const sprites = useSprites().entities;
  const tint = (id: string) => sendAction('tint', { id });
  const rotate = (value: number) => {
    const next = value % 360;
    setAngle(String(next));
    sendAction('angle', { angle: next });
  };
  return (
    <div className="swk-stack">
      <ButtonGroup fullWidth>
        <Button size="small" selected={data.snap} onClick={() => sendAction('snap')}>{data.snapLabel}</Button>
        <Button size="small" selected={!!data.tint} onClick={() => data.tint ? sendAction('clear') : tint('#ffffff')}>
          {data.customLabel}
        </Button>
        <Button size="small" selected={data.picker} onClick={() => sendAction('picker')}>{tr(lang, 'sprayPicker')}</Button>
      </ButtonGroup>
      {data.tint && <>
        <RgbChannels color={data.tint} onChange={tint} />
        {data.palettes.length > 0 && <>
          <Select options={data.palettes.map((p, i) => ({ value: String(i), label: p.name }))}
            value={palette} onChange={setPalette} />
          <div className="swk-v-spray__palette">
            {data.palettes[Number(palette)]?.colors.map(c =>
              <Button key={c.name} size="small" title={c.name} onClick={() => tint(c.color)}>
                <span className="swk-swatch" style={{ backgroundColor: c.color }} />
              </Button>)}
          </div>
        </>}
      </>}
      <div className="swk-row">
        <span className="swk-grow">{data.angleLabel}</span>
        <div className="swk-v-spray__angle">
          <Input value={angle} onChange={value => {
            if (!/^-?[0-9]{0,3}$/.test(value)) return;
            if (value === '-' || !value) setAngle(value);
            else rotate(Number(value));
          }} />
        </div>
        <ButtonGroup>
          <Button size="small" onClick={() => rotate(data.angle - 90)}>−90°</Button>
          <Button size="small" onClick={() => rotate(0)}>{data.resetLabel}</Button>
          <Button size="small" onClick={() => rotate(data.angle + 90)}>+90°</Button>
        </ButtonGroup>
      </div>
      <Search value={query} onChange={setQuery} placeholder={tr(lang, 'searchPlaceholder')} />
      <div className="swk-v-crayon__grid">
        {data.decals.filter(d => d.id.toLowerCase().includes(query.toLowerCase())).map(({ id }) =>
          <Button key={id} size="large" title={id} selected={id === data.selected} onClick={() => sendAction('decal', { id })}>
            {sprites[id] ? <img className="swk-sprite-img" alt={id} width={32} height={32}
              style={{ transform: 'rotate(' + -data.angle + 'deg)' }} src={entitySpriteUrl(id, sprites[id])} /> : id}
          </Button>)}
      </div>
    </div>
  );
}

export function SprayView({ data, lang }: { data: SprayState; lang: SwkLang }) {
  const sprites = useSprites().protos;
  const activeId = String(data.index);
  return (
    <div className="swk-stack swk-v-spray">
      <Tab activeId={activeId} items={data.tabs.map((t, i) => ({ id: String(i), label: t.label, content: null }))}
        onChange={value => sendAction('tab', { index: Number(value) })} />
      <div key={activeId} className="swk-panel--scroll swk-grow">
        {'decals' in data ? <DecalTools data={data} lang={lang} /> : 'colors' in data ? (
          <div className="swk-v-spray__tiles">
            {data.colors.map(c => (
              <Button key={c.id} selected={data.pipe === c.id} onClick={() => sendAction('pipe', { id: c.id })}>
                <span className="swk-swatch" style={{ backgroundColor: c.color }} /> {c.name}
              </Button>
            ))}
          </div>
        ) : data.groups.map(g => (
          <div key={g.id} className="swk-stack">
            {g.name && <span className="swk-panel__title">{g.name}</span>}
            <div className="swk-v-spray__tiles">
              {[...g.items].sort((a, b) => a.name.localeCompare(b.name)).map(item =>
                <Button key={item.id} title={item.name} size="large" selected={item.id === g.selected}
                  onClick={() => sendAction('style', { group: g.id, id: item.id })}>
                  {sprites[item.prototype] && <img className="swk-sprite-img" width={32} height={32}
                    src={protoSpriteUrl(item.prototype, sprites[item.prototype])} alt="" />}
                  {item.name}
                </Button>)}
            </div>
          </div>
        ))}
      </div>
    </div>
  );
}
