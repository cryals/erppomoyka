import { useState } from 'react';
import { Button, ButtonGroup, Input, Select } from '@swk/components';
import { sendAction } from '../bridge';

export interface SettingsState {
  revision: number;
  fields: {
    label: string;
    value: string;
    options?: { value: string; label: string }[];
    disabled: boolean;
    required: boolean;
    limit: number;
    nonNegative: boolean;
  }[];
  submit: string | null;
}

export function SettingsView({ data }: { data: SettingsState }) {
  const [values, setValues] = useState(() => data.fields.map(field => field.value));
  const valid = data.fields.every((field, i) => {
    const value = values[i].trim().replace(',', '.');
    if ((field.required && !value) || (field.limit > 0 && values[i].length > field.limit)) return false;
    return !field.nonNegative || (/^\+?(?:\d+\.?\d*|\.\d+)(?:e[+-]?\d+)?$/i.test(value)
      && Number.isFinite(Math.fround(Number(value))));
  });
  const change = (index: number, value: string) => {
    setValues(prev => prev.map((current, i) => index === i ? value : current));
    if (!data.submit) sendAction('change', { index, value, revision: data.revision });
  };

  return (
    <form className="swk-stack" onSubmit={event => {
      event.preventDefault();
      if (data.submit && valid) sendAction('submit', { values, revision: data.revision });
    }}>
      {data.fields.map(({ label, options, disabled }, i) => (
        <div className="swk-stack" key={i}>
          <span className="swk-panel__title">{label.replace(/\[\/?(?:bold|color(?:=[^\]]+)?)\]/gi, '')}</span>
          {!options ? (
            <Input value={values[i]} disabled={disabled} onChange={value => change(i, value)} />
          ) : options.length === 2 ? (
            <ButtonGroup fullWidth>
              {options.map(option => (
                <Button key={option.value} selected={option.value === values[i]} disabled={disabled}
                  onClick={() => change(i, option.value)}>{option.label}</Button>
              ))}
            </ButtonGroup>
          ) : (
            <Select value={values[i]} options={options} disabled={disabled || !options.length}
              onChange={value => change(i, value)} />
          )}
        </div>
      ))}
      {data.submit && <Button variant="primary" type="submit" disabled={!valid}>{data.submit}</Button>}
    </form>
  );
}
