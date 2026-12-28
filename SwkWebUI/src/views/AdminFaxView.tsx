import { useState } from 'react';
import { Button, Checkbox, Input, Range, Select, Textarea } from '@swk/components';
import { sendAction } from '../bridge';

type Option = { label: string; value: string };

export interface AdminFaxState {
  labels: Record<string, string>;
  targets: Option[];
  stamps: Option[];
}

export function AdminFaxView({ data }: { data: AdminFaxState }) {
  const { labels, targets, stamps } = data;
  const [selected, setSelected] = useState(targets[0]?.value ?? '');
  const [stamp, setStamp] = useState(stamps[0]?.value ?? '');
  const [title, setTitle] = useState('');
  const [from, setFrom] = useState('');
  const [content, setContent] = useState('');
  const [locked, setLocked] = useState(false);
  const [color, setColor] = useState({ red: 187, green: 50, blue: 50 });
  const target = targets.some(entry => entry.value === selected) ? selected : '';
  const canSend = !!(target && title && content && stamp);
  return (
    <div className="swk-stack">
      <div className="swk-row">
        <span className="swk-panel__title">{labels.fax}</span>
        <Select className="swk-grow" value={target} options={targets} onChange={setSelected} disabled={!targets.length} />
        <Button disabled={!target} onClick={() => sendAction('follow', { target })}>{labels.follow}</Button>
      </div>
      <Input value={title} onChange={setTitle} placeholder={labels['title-placeholder']} />
      <Input value={from} onChange={setFrom} placeholder={labels['from-placeholder']} />
      <Textarea value={content} onChange={setContent} rows={8} placeholder={labels['message-placeholder']} />
      <div className="swk-row">
        <span className="swk-panel__title">{labels.stamp}</span>
        <Select className="swk-grow" value={stamp} options={stamps} onChange={setStamp} disabled={!stamps.length} />
      </div>
      <div className="swk-row">
        <span className="swk-panel__title">{labels['stamp-color']}</span>
        <strong style={{ color: 'rgb(' + [color.red, color.green, color.blue].join(',') + ')',
          padding: '2px 6px', border: '2px solid currentColor' }}>{from || stamp.slice('paper_stamp-'.length)}</strong>
      </div>
      {(['red', 'green', 'blue'] as const).map(channel => (
        <div className="swk-row" key={channel}>
          <span>{channel[0].toUpperCase()}</span>
          <Range className="swk-grow" max={255} value={color[channel]}
            variant={channel === 'red' ? 'danger' : channel === 'green' ? 'positive' : 'primary'}
            onChange={value => setColor(previous => ({ ...previous, [channel]: value }))} />
        </div>
      ))}
      <div title={labels['lock-page-tooltip']}>
        <Checkbox label={labels['lock-page']} checked={locked} onChange={setLocked} />
      </div>
      <Button fullWidth variant="primary" disabled={!canSend} onClick={() => {
        if (canSend) sendAction('send', { target, title, from, stamp, content, locked, ...color });
      }}>{labels.send}</Button>
    </div>
  );
}
