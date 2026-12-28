import { useState } from 'react';
import { Button, ButtonGroup, Label, Progress, Section } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

export interface AiFixerState {
  revision: number;
  name: string;
  state: string;
  status: string;
  locked: boolean;
  busy: boolean;
  canEject: boolean;
  canPurge: boolean;
  canRepair: boolean;
  lockText: string;
  controls: string;
  eject: string;
  repair: string;
  purge: string;
  cancel: string;
  confirm: string;
  warning: string;
  warning1: string;
  warning2: string;
  warning3: string;
  footer: string;
  version: string;
  operation?: string;
  progress?: number;
  eta?: string;
}

export function AiFixerView({ data }: { data: AiFixerState }) {
  const portrait = useSprites().entities.portrait;
  const [confirm, setConfirm] = useState(false);
  const act = (action: string) => sendAction(action, { revision: data.revision });
  const warning = confirm && !data.locked && !data.busy && data.canPurge;

  return (
    <div className="swk-stack">
      {warning ? (
        <Section size="xsmall" className="swk-panel">
          <Label variant="danger">{data.warning}</Label>
          <strong>{data.name}</strong>
          <span>{data.warning1}</span>
          <span>{data.warning2}</span>
          <span>{data.warning3}</span>
          <ButtonGroup fullWidth>
            <Button onClick={() => setConfirm(false)}>{data.cancel}</Button>
            <Button variant="danger" onClick={() => { setConfirm(false); act('purge'); }}>{data.confirm}</Button>
          </ButtonGroup>
        </Section>
      ) : (
        <div className="swk-split swk-split--two">
          <Section size="xsmall" className="swk-panel">
            <strong>{data.name}</strong>
            {portrait && <img className="swk-sprite-img" alt="" width={100} height={100}
              src={entitySpriteUrl('portrait', portrait)} />}
            <Label variant={data.state === 'Dead' ? 'danger' : data.state === 'Occupied' ? 'success' : 'default'}>
              {data.status}
            </Label>
          </Section>
          <Section size="xsmall" className="swk-panel">
            <span className="swk-panel__title">{data.controls}</span>
            {data.locked ? <Label variant="danger">{data.lockText}</Label> : data.busy ? (
              <>
                <strong>{data.operation}</strong>
                <Progress value={data.progress ?? 0} max={1} variant="primary" />
                <span>{data.eta}</span>
                <Button fullWidth onClick={() => act('cancel')}>{data.cancel}</Button>
              </>
            ) : (
              <ButtonGroup orientation="vertical" fullWidth>
                <Button disabled={!data.canEject} title={data.eject} onClick={() => act('eject')}>{data.eject}</Button>
                <Button disabled={!data.canRepair} title={data.repair} variant="primary" onClick={() => act('repair')}>{data.repair}</Button>
                <Button disabled={!data.canPurge} title={data.purge} variant="danger" onClick={() => setConfirm(true)}>{data.purge}</Button>
              </ButtonGroup>
            )}
          </Section>
        </div>
      )}
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.footer}</span>
        <span>{data.version}</span>
      </div>
    </div>
  );
}
