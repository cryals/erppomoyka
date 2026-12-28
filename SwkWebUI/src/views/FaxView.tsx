import { Button, ButtonGroup, Label, Section, Select } from '@swk/components';
import { sendAction } from '../bridge';

export interface FaxState {
  device: string;
  from: string;
  to: string;
  refresh: string;
  office: boolean;
  stock: string;
  file: string;
  copy: string;
  send: string;
  status: string;
  empty: string;
  address: string;
  canSend: boolean;
  canCopy: boolean;
  paper: boolean;
  peers: { label: string; value: string }[];
}

export function FaxView({ data }: { data: FaxState }) {
  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <span className="swk-panel__title">{data.from}</span>
          <strong className="swk-grow">{data.device}</strong>
        </div>
        <div className="swk-row">
          <span className="swk-panel__title">{data.to}</span>
          <Select className="swk-grow" value={data.address} disabled={!data.peers.length}
            options={data.peers.length ? data.peers : [{ value: '', label: data.empty }]}
            onChange={address => sendAction('peer', { address })} />
          <Button title={data.refresh} onClick={() => sendAction('refresh')}>↻</Button>
        </div>
        <Label variant={data.paper ? 'success' : 'danger'}>{data.status}</Label>
        <ButtonGroup fullWidth>
          <Button disabled={!data.canCopy} onClick={() => sendAction('copy')}>{data.copy}</Button>
          <Button variant="primary" disabled={!data.canSend || !data.address}
            onClick={() => sendAction('send', { address: data.address })}>{data.send}</Button>
        </ButtonGroup>
      </Section>
      <ButtonGroup fullWidth>
        <Button selected={data.office} onClick={() => sendAction('stock', { office: !data.office })}>{data.stock}</Button>
        <Button variant="secondary" onClick={() => sendAction('file', { office: data.office })}>{data.file}</Button>
      </ButtonGroup>
    </div>
  );
}
