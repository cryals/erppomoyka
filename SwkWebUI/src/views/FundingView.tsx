import { useState } from 'react';
import { Button, Input, Range, Table, type TableColumn } from '@swk/components';
import { sendAction } from '../bridge';

type Account = { id: string; name: string; color: string; code: string; balance: string; percent: number };

export interface FundingState {
  revision: number;
  account: string;
  code: string;
  balance: string;
  cut: string;
  help: string;
  save: string;
  editPrimary: boolean;
  editLockbox: boolean;
  primaryLabel: string;
  lockboxLabel: string;
  primary: number;
  lockbox: number;
  accounts: Account[];
}

export function FundingView({ data }: { data: FundingState }) {
  const [primary, setPrimary] = useState(data.primary);
  const [lockbox, setLockbox] = useState(data.lockbox);
  const [draft, setDraft] = useState(() => Object.fromEntries(data.accounts.map(a => [a.id, String(a.percent)])));
  const values = data.accounts.map(a => Number(draft[a.id]));
  const total = values.reduce((a, b) => a + b, 0);
  const changed = primary !== data.primary || lockbox !== data.lockbox ||
    data.accounts.some((a, i) => a.percent !== values[i]);
  const valid = total === 100 && data.accounts.every(a => draft[a.id] !== '');
  const columns: TableColumn<Account>[] = [
    { key: 'name', header: data.account, render: (_, a) => <strong style={{ color: a.color }}>{a.name}</strong> },
    { key: 'code', header: data.code },
    { key: 'balance', header: data.balance },
    { key: 'percent', header: data.cut, render: (_, a) => (
      <Input value={draft[a.id]} onChange={value => {
        if (/^[0-9]{0,3}$/.test(value) && Number(value) <= 100) setDraft({ ...draft, [a.id]: value });
      }} />
    ) },
  ];
  return (
    <div className="swk-stack">
      {data.editPrimary && <><span>{data.primaryLabel}</span><Range value={primary} onChange={setPrimary} unit="%" /></>}
      {data.editLockbox && <><span>{data.lockboxLabel}</span><Range value={lockbox} onChange={setLockbox} unit="%" /></>}
      <span>{data.help}</span>
      <Table columns={columns} rows={data.accounts} compact striped />
      <div className="swk-row">
        <strong className="swk-grow" style={{ color: valid ? undefined : 'var(--swk-danger-border)' }}>{total} / 100%</strong>
        <Button variant="primary" disabled={!valid || !changed}
          onClick={() => sendAction('save', { primary, lockbox, values, revision: data.revision })}>{data.save}</Button>
      </div>
    </div>
  );
}
