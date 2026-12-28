import { useMemo, useState } from 'react';
import { Button, ButtonGroup, Input, Placeholder, Search, Section, Select, Tab } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { DocumentMarkup, type Mark } from './DocumentMarkup';

type Option = { value: string; label: string };
type Product = { id: string; name: string; category: string; price: string; description: string; sprite: string };
export interface CargoState {
  catalogue: {
    labels: Record<string, string>;
    account: string;
    code: string;
    color: string;
    capacity: number;
    capacityText: string;
    requester: string;
    showApprove: boolean;
    canApprove: boolean;
    showRequests: boolean;
    products: Product[];
    destinations: Option[];
    orders: { id: number; title: string; sprite: string; reason: string; by: Mark[] }[];
  };
  funds: {
    destination?: string;
    accounts: Option[];
    balance: string;
    limit: number;
    limitText: string;
    unbounded: boolean;
    canTransfer: boolean;
  };
}

export function CargoView({ data: { catalogue: c, funds }, lang }: { data: CargoState; lang: SwkLang }) {
  const [tab, setTab] = useState('orders');
  const [query, setQuery] = useState('');
  const [category, setCategory] = useState('');
  const [selected, setSelected] = useState('');
  const [requester, setRequester] = useState(c.requester);
  const [reason, setReason] = useState('');
  const [quantity, setQuantity] = useState('1');
  const [account, setAccount] = useState('');
  const [transfer, setTransfer] = useState('');
  const l = c.labels;
  const sprites = useSprites().entities;
  const sprite = (id: string) => sprites[id] && <img className="swk-sprite-img" alt="" width={32} height={32}
    src={entitySpriteUrl(id, sprites[id])} />;
  const categories = useMemo(() => [{ value: '', label: l['populate-categories-all-text'] },
    ...Array.from(new Set(c.products.map(p => p.category))).sort().map(label => ({ value: label, label }))], [c]);
  const products = useMemo(() => {
    const filter = query.trim().toLowerCase();
    return c.products.filter(p => filter ? (p.name + ' ' + p.description).toLowerCase().includes(filter)
      : !category || category === p.category).sort((a, b) => a.name.localeCompare(b.name));
  }, [c.products, query, category]);
  const product = c.products.find(p => p.id === selected);
  const amount = Number(quantity);
  const canOrder = !!product && amount > 0 && amount <= c.capacity;
  const canTransfer = funds.canTransfer && Number(transfer) > 0 && Number(transfer) <= funds.limit
    && funds.accounts.some(a => a.value === account);

  return (
    <div className="swk-stack swk-v-cargo">
      <div className="swk-row swk-v-cargo__summary">
        <strong className="swk-grow" style={{ color: c.color }}>{c.account} [{c.code}]</strong>
        <strong>{funds.balance}</strong>
        <span>{l['order-capacity-label']} {c.capacityText}</span>
      </div>
      <Tab activeId={tab} onChange={setTab} items={['orders', 'funds', 'destination'].map(id =>
        ({ id, label: l['tab-title-' + id], content: null }))} />
      {tab === 'orders' ? (
        <div className={'swk-v-cargo__body' + (c.showRequests ? ' swk-v-cargo__body--split' : '')}>
          <Section size="xsmall" className="swk-panel">
            {product ? (
              <form className="swk-stack swk-panel--scroll" onSubmit={event => {
                event.preventDefault();
                if (!canOrder) return;
                sendAction('order', { id: selected, amount, requester, reason });
                setSelected('');
              }}>
                <div className="swk-row">{sprite(product.sprite)}<strong className="swk-grow">{product.name}</strong>{product.price}</div>
                <span>{product.description}</span>
                <label>{l['requester-label']}<Input value={requester} onChange={setRequester} /></label>
                <label>{l['reason-label']}<Input value={reason} onChange={setReason} /></label>
                <label>{l['amount-label']}<Input value={quantity} onChange={value => {
                  if (/^[0-9]*$/.test(value)) setQuantity(value);
                }} /></label>
                <ButtonGroup fullWidth>
                  {[-3, -2, -1, 1, 2, 3].map(step => (
                    <Button key={step} size="small" disabled={amount + step < 1 || amount + step > c.capacity}
                      onClick={() => setQuantity(String(amount + step))}>{step > 0 ? '+' : ''}{step}</Button>
                  ))}
                </ButtonGroup>
                <ButtonGroup fullWidth>
                  <Button onClick={() => setSelected('')}>{l['order-row-button-cancel']}</Button>
                  <Button type="submit" variant="primary" disabled={!canOrder}>{l['submit-button']}</Button>
                </ButtonGroup>
              </form>
            ) : <>
              <Search value={query} onChange={setQuery} placeholder={l['search-bar-placeholder']} />
              <Select value={category} options={categories} onChange={value => { setCategory(value); setQuery(''); }} />
              <div className="swk-panel--scroll swk-stack swk-grow">
                {!products.length && <Placeholder title={tr(lang, 'empty')} />}
                {products.map(item => (
                  <div key={item.id} className="swk-item" title={item.description}>
                    {sprite(item.sprite)}
                    <strong className="swk-grow">{item.name}</strong>
                    <Button size="small" onClick={() => {
                      setSelected(item.id);
                      setRequester(c.requester);
                      setReason('');
                      setQuantity('1');
                    }}>{item.price}</Button>
                  </div>
                ))}
              </div>
            </>}
          </Section>
          {c.showRequests && (
            <Section size="xsmall" className="swk-panel">
              <span className="swk-panel__title">{l['requests-label']} · {c.orders.length}</span>
              <div className="swk-panel--scroll swk-stack swk-grow">
                {!c.orders.length && <Placeholder title={tr(lang, 'empty')} />}
                {c.orders.map(o => (
                  <div key={o.id} className="swk-stack swk-v-cargo__request">
                    <div className="swk-row">{sprite(o.sprite)}<strong>{o.title}</strong></div>
                    <span><DocumentMarkup marks={o.by} /></span>
                    <span className="swk-item__sub">{o.reason}</span>
                    <ButtonGroup fullWidth>
                      {c.showApprove && <Button variant="primary" size="small" disabled={!c.canApprove}
                        onClick={() => sendAction('approve', { order: o.id })}>{l['order-row-button-approve']}</Button>}
                      <Button variant="danger" size="small" onClick={() => sendAction('cancel', { order: o.id })}>
                        {l['order-row-button-cancel']}
                      </Button>
                    </ButtonGroup>
                  </div>
                ))}
              </div>
            </Section>
          )}
        </div>
      ) : tab === 'funds' ? (
        <Section size="xsmall" className="swk-panel swk-panel--scroll">
          <strong>{funds.limitText.replace(/\[\/?bold\]/gi, '')} {funds.unbounded && l['account-action-transfer-limit-unlimited-notifier']}</strong>
          <span>{l['account-action-select']}</span>
          <Select options={funds.accounts} value={account} onChange={setAccount} />
          <label>{l['account-action-amount']}<Input value={transfer} onChange={value => {
            if (/^[0-9]*$/.test(value)) setTransfer(value);
          }} /></label>
          <ButtonGroup fullWidth>
            <Button disabled={!canTransfer} variant="primary" onClick={() => {
              sendAction('transfer', { id: account, amount: Number(transfer) });
              setTransfer('');
            }}>{l['account-action-button']}</Button>
            <Button selected={funds.unbounded} onClick={() => sendAction('limit')}>{l['toggle-account-lock-button']}</Button>
          </ButtonGroup>
        </Section>
      ) : (
        <div className="swk-stack swk-panel--scroll">
          <span className="swk-panel__title">{l['set-destination']}</span>
          {!c.destinations.length ? <Placeholder title={l['no-destinations']} /> :
            <ButtonGroup orientation="vertical" fullWidth>
              {c.destinations.map(dest => (
                <Button key={dest.value} selected={dest.value === funds.destination}
                  onClick={() => sendAction('destination', { id: dest.value })}>{dest.label}</Button>
              ))}
            </ButtonGroup>}
        </div>
      )}
      <div className="swk-row swk-item__sub"><span className="swk-grow">{l['flavor-left']}</span>{l['flavor-right']}</div>
    </div>
  );
}
