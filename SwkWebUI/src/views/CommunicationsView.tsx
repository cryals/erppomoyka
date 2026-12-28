import { useState } from 'react';
import { Button, ButtonGroup, Label, Section, Select, Tab, Textarea } from '@swk/components';
import { useSprites } from '../App';
import { protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import './CommunicationsView.scss';

export interface CommunicationsState {
  display?: string;
  max: number;
  lineLength: number;
  canAnnounce: boolean;
  canBroadcast: boolean;
  canCall: boolean;
  called: boolean;
  countdown: string;
  unlock: string;
  canChange: boolean;
  level: string;
  current: string;
  color: string;
  radioTab: string;
  screenTab: string;
  radioHeading: string;
  screenHeading: string;
  radioPlaceholder: string;
  screenPlaceholder: string;
  tooLong: string;
  announce: string;
  broadcast: string;
  lineOne: string;
  lineTwo: string;
  levelHeader: string;
  change: string;
  confirm: string;
  shuttle: string;
  call: string;
  recall: string;
  arrival: string;
  levels: { value: string; label: string }[];
}

export function CommunicationsView({ data, lang }: { data: CommunicationsState; lang: SwkLang }) {
  const [tab, setTab] = useState('radio');
  const [radio, setRadio] = useState('');
  const [screen, setScreen] = useState('');
  const [selection, setSelection] = useState('');
  const sprites = useSprites().protos;
  const level = data.levels.some(option => option.value === selection) ? selection : '';
  const [top = '', bottom = ''] = screen.split(/\r?\n/);
  const first = top.slice(0, data.lineLength);
  const second = bottom.slice(0, data.lineLength);
  const tooLong = radio.length > data.max;
  const canSend = !tooLong && !!radio.trim();
  const isRadio = tab === 'radio';
  const counter = (length: number, max: number) => (
    <Label variant={length > max ? 'danger' : 'default'}>{length}/{max}</Label>
  );
  return (
    <div className="swk-stack swk-v-comms">
      <Section size="xsmall" className="swk-panel">
        <Tab activeId={tab} onChange={setTab}
          items={[{ id: 'radio', label: data.radioTab }, { id: 'screen', label: data.screenTab }]} />
        <span className="swk-panel__title">{isRadio ? data.radioHeading : data.screenHeading}</span>
        {isRadio ? <>
          <Textarea rows={5} value={radio} onChange={setRadio} placeholder={data.radioPlaceholder} />
          <div className="swk-row">
            {counter(radio.length, data.max)}
            <Button fullWidth variant="primary" disabled={!data.canAnnounce || !canSend}
              title={tooLong ? data.tooLong : data.announce} onClick={() => sendAction('announce', { message: radio })}>
              {data.announce}
            </Button>
          </div>
        </> : <>
          <div className="swk-row">
            {data.display && sprites[data.display] && <img className="swk-sprite-img" alt="" width={64} height={64}
              src={protoSpriteUrl(data.display, sprites[data.display])} />}
            <div className="swk-v-comms__preview swk-grow">{first}<br />{second}</div>
          </div>
          <Textarea rows={2} value={screen} onChange={setScreen} placeholder={data.screenPlaceholder} />
          <div className="swk-row swk-row--wrap">
            {data.lineOne} {counter(top.length, data.lineLength)}
            {data.lineTwo} {counter(bottom.length, data.lineLength)}
            <Button className="swk-grow" variant="primary" disabled={!data.canBroadcast}
              onClick={() => sendAction('broadcast', { first, second })}>{data.broadcast}</Button>
          </div>
        </>}
      </Section>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <span className="swk-panel__title swk-grow">{data.levelHeader}</span>
          <strong style={{ color: data.color }}>{data.current}</strong>
        </div>
        <div className="swk-row">
          <Select className="swk-grow" disabled={!data.canChange || !data.levels.length}
            options={[{ value: '', label: data.change }, ...data.levels]} value={level} onChange={setSelection} />
          <Button disabled={!data.canChange || !level || level === data.level}
            onClick={() => { sendAction('level', { level }); setSelection(''); }}>{data.confirm}</Button>
        </div>
        {data.unlock && <span className="swk-item__sub">{data.unlock}</span>}
      </Section>
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{data.shuttle}</span>
        <div className="swk-row">
          <span className="swk-grow">{data.arrival}</span>
          <strong>{data.countdown}</strong>
        </div>
        <span className="swk-item__sub">{tr(lang, 'commsReason')}</span>
        <ButtonGroup fullWidth>
          <Button variant="danger" disabled={!data.canCall || data.called || !canSend}
            onClick={() => sendAction('call', { message: radio })}>{data.call}</Button>
          <Button disabled={!data.canCall || !data.called || !canSend}
            onClick={() => sendAction('recall', { message: radio })}>{data.recall}</Button>
        </ButtonGroup>
      </Section>
    </div>
  );
}
