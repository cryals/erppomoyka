import { useState } from 'react';
import { Button, Checkbox, Input, Search, Select } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

type Option = { value: string; label: string };
type Bounds = { min: number; first: string; second: string; confirm: string };
type NumericFilter = Bounds & (
  | { kind: 'pressure'; max: number; unit: string }
  | { kind: 'stack'; size: number }
);

export type FactoryFilterState =
  | { kind: 'label'; text: string; limit: number; placeholder: string }
  | { kind: 'name'; text: string; limit: number; mode: string; options: Option[] }
  | { kind: 'mob'; options: (Option & { checked: boolean })[] }
  | { kind: 'material'; inverted: boolean; options: (Option & { checked: boolean })[] }
  | NumericFilter;

export function FactoryFilterView({ data }: { data: FactoryFilterState }) {
  switch (data.kind) {
    case 'material':
      return <MaterialFilter data={data} />;
    case 'mob':
      return (
        <div className="swk-stack">
          {data.options.map(({ value, label, checked }) => (
            <Checkbox key={value} label={label} defaultChecked={checked}
              onChange={() => sendAction('toggle', { value })} />
          ))}
        </div>
      );
    case 'pressure':
    case 'stack':
      return <NumericFields data={data} />;
    default:
      return <TextFilter data={data} />;
  }
}

function TextFilter({ data }: { data: Extract<FactoryFilterState, { text: string }> }) {
  const [text, setText] = useState(data.text);
  return (
    <div className="swk-stack">
      {data.kind === 'name' && (
        <Select options={data.options} defaultValue={data.mode}
          onChange={(value) => sendAction('mode', { value })} />
      )}
      <Input
        value={text}
        placeholder={data.kind === 'label' ? data.placeholder : undefined}
        onChange={(value) => {
          if (value.length >= data.limit) return;
          setText(value);
          sendAction('text', { value });
        }}
      />
    </div>
  );
}

function NumericFields({ data }: { data: NumericFilter }) {
  const pressure = data.kind === 'pressure';
  const [bounds, setBounds] = useState([data.min, pressure ? data.max : data.size]);
  const [drafts, setDrafts] = useState(() => bounds.map(String));

  return (
    <div className="swk-stack">
      {[data.first, data.second].map((label, index) => {
        const text = drafts[index].trim().replace(',', '.');
        const value = pressure ? Math.fround(Number(text)) : Number(text);
        const valid = pressure
          ? /^[+]?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?$/i.test(text) && Number.isFinite(value)
            && value !== Math.fround(bounds[index])
            && (index === 0 ? value <= Math.fround(bounds[1]) : value >= Math.fround(bounds[0]))
          : /^\+?\d+$/.test(text) && value >= (index === 0 ? 1 : 0) && value <= 2147483647;

        return (
          <form
            key={index}
            onSubmit={(event) => {
              event.preventDefault();
              if (!valid) return;
              setBounds(bounds.map((old, i) => i === index ? value : old));
              sendAction(index === 0 ? 'min' : pressure ? 'max' : 'size', { value });
            }}
          >
            <label className="swk-panel__title">{label}</label>
            <div className="swk-row">
              <Input
                className="swk-grow"
                value={drafts[index]}
                placeholder={pressure ? (index === 0 ? '0' : '101.325') : '1'}
                onChange={(next) => setDrafts(drafts.map((old, i) => i === index ? next : old))}
              />
              {pressure && <span>{data.unit}</span>}
              <Button type="submit" variant="primary" disabled={!valid}>{data.confirm}</Button>
            </div>
          </form>
        );
      })}
    </div>
  );
}

function MaterialFilter({ data }: { data: Extract<FactoryFilterState, { kind: 'material' }> }) {
  const { entities } = useSprites();
  const [query, setQuery] = useState('');
  const search = query.trim().toLowerCase();

  return (
    <div className="swk-stack">
      <div className="swk-row">
        <Search className="swk-grow" value={query} onChange={setQuery} placeholder="Search" />
        <Button variant={data.inverted ? 'danger' : 'primary'} onClick={() => sendAction('invert')}>
          {data.inverted ? 'Denying' : 'Allowing'}
        </Button>
      </div>
      <div className="swk-v-list">
        {data.options.filter((option) => option.label.toLowerCase().includes(search)).map(({ value, label, checked }) => (
          <Button
            key={value}
            fullWidth
            className="swk-v-material-choice"
            selected={checked}
            title={label}
            onClick={() => sendAction('toggle', { value })}
          >
            <span className="swk-row">
              {entities[value] && (
                <img className="swk-sprite-img" src={entitySpriteUrl(value, entities[value])} width={64} height={64} alt="" />
              )}
              <span className="swk-item__name">{label}</span>
            </span>
          </Button>
        ))}
      </div>
    </div>
  );
}
