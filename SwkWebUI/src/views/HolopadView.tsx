import { useState } from 'react';
import { Button, ButtonGroup, Label, Placeholder, Search, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface HolopadState {
  locked: boolean;
  active: boolean;
  status: string;
  caller: string;
  device: string;
  relay: string;
  answer: string;
  end: string;
  ringing: boolean;
  canEnd: boolean;
  heading: string;
  lockText: string;
  unlock: string;
  subtitle: string;
  options: string;
  project?: string;
  request?: string;
  broadcast: string;
  cooldown: boolean;
  hasContacts: boolean;
  choose: string;
  waiting: string;
  footer: string;
  version: string;
  contacts: { id: string; name: string }[];
}

export function HolopadView({ data, lang }: { data: HolopadState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const filter = query.toLowerCase().trim();
  const matches = data.contacts.filter(item => item.name.toLowerCase().includes(filter));
  return (
    <div className="swk-stack" style={{ height: '100%', minHeight: 0 }}>
      {data.locked ? (
        <Section size="xsmall" className="swk-panel">
          <Label variant="danger">{data.heading}</Label>
          <span>{data.lockText}</span>
          <strong>{data.caller}</strong>
          <span className="swk-item__sub">{data.unlock}</span>
        </Section>
      ) : data.active ? (
        <Section size="xsmall" className="swk-panel">
          <strong>{data.status}</strong>
          {data.ringing && <>
            <span>{data.caller}</span>
            <span className="swk-item__sub">{data.relay}</span>
            <span>{data.device}</span>
          </>}
          <ButtonGroup fullWidth>
            {data.ringing && <Button variant="primary" onClick={() => sendAction('answer')}>{data.answer}</Button>}
            <Button disabled={!data.canEnd} variant="danger" onClick={() => sendAction('end')}>{data.end}</Button>
          </ButtonGroup>
        </Section>
      ) : (
        <>
          <strong>{data.subtitle}</strong>
          <span className="swk-item__sub">{data.options}</span>
          {data.request && <Button fullWidth onClick={() => sendAction('request')}>{data.request}</Button>}
          {data.project && <Button fullWidth onClick={() => sendAction('project')}>{data.project}</Button>}
          {data.hasContacts && <>
            <span className="swk-panel__title">{data.choose}</span>
            <Search value={query} onChange={setQuery} placeholder={tr(lang, 'searchPlaceholder')} />
            <div className="swk-panel--scroll swk-grow" style={{ minHeight: 80 }}>
              {matches.length ? (
                <ButtonGroup fullWidth orientation="vertical">
                  {matches.map(contact => (
                    <Button key={contact.id} title={contact.name} onClick={() => sendAction('call', { id: contact.id })}>
                      {contact.name}
                    </Button>
                  ))}
                </ButtonGroup>
              ) : <Placeholder title={data.contacts.length ? tr(lang, 'empty') : data.waiting} />}
            </div>
          </>}
          <Button fullWidth variant="danger" title={data.broadcast}
            disabled={data.cooldown} onClick={() => sendAction('broadcast')}>{data.broadcast}</Button>
        </>
      )}
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.footer}</span>
        <span>{data.version}</span>
      </div>
    </div>
  );
}
