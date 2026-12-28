import { useState } from 'react';
import { Button, ButtonGroup, Input } from '@swk/components';
import { assetUrl, protoSpriteUrl, sendAction } from '../bridge';
import { useSprites } from '../App';

export interface GpsState {
  name: string;
  placeholder: string;
  positionLabel: string;
  position: string;
  targetLabel: string;
  target: string;
  visibility: string;
  visibilityHint: string;
  clear: string;
  clearHint: string;
  alarmHint: string;
  enabled: boolean;
  distress: boolean;
  footer: string;
  entries: { id: string; selected: boolean; visible: boolean; x: number; y: number; distress: boolean;
    color: string; name: string; sprite: string }[];
}

export function GpsView({ data }: { data: GpsState }) {
  const sprites = useSprites().protos;
  const [name, setName] = useState(data.name);
  const [zoom, setZoom] = useState(6);
  const project = (delta: number) => Math.max(4, Math.min(236, 120 + 15 * delta / zoom));
  const track = (id: string) => sendAction('track', { id });
  return (
    <div className="swk-stack swk-v-gps">
      <form className="swk-row" onSubmit={event => {
        event.preventDefault();
        sendAction('rename', { name });
      }}>
        <Input className="swk-grow" value={name} onChange={setName} placeholder={data.placeholder} />
        <Button type="submit" disabled={name === data.name} title={data.placeholder}>✓</Button>
      </form>
      <div className="swk-row swk-row--between">
        <div><div className="swk-item__sub">{data.positionLabel}</div><strong>{data.position}</strong></div>
        <div><div className="swk-item__sub">{data.targetLabel}</div><strong>{data.target}</strong></div>
      </div>
      <div className="swk-v-gps__body">
        <svg viewBox="0 0 240 240" onWheel={e => setZoom(z => Math.max(1, Math.min(10, z * (1 + Math.sign(e.deltaY) / 8))))}>
          <defs>
            <pattern id="grid" patternUnits="userSpaceOnUse" width={60 / zoom} height={60 / zoom} x="120" y="120">
              <path d="M 0 240 V 0 H 240" stroke="currentColor" strokeOpacity=".24" fill="none" />
            </pattern>
          </defs>
          <rect width="240" height="240" fill="url(#grid)" />
          <path d="M 120 0 V 240 M 0 120 H 240" stroke="currentColor" strokeOpacity=".26" />
          <circle cx="120" cy="120" r="3" fill="cyan" />
          {data.entries.filter(e => e.visible).map(e => (
            <circle key={e.id} cx={project(e.x)} cy={project(e.y)} r={e.selected ? 6 : e.distress ? 5 : 3}
              fill={e.selected ? 'cyan' : e.distress ? 'pink' : '#ff4747'} onClick={() => track(e.id)}>
              <title>{e.name}</title>
            </circle>
          ))}
        </svg>
        <div className="swk-panel--scroll">
          <ButtonGroup fullWidth orientation="vertical">
            {data.entries.map(e => (
              <Button key={e.id} selected={e.selected} title={e.name} variant={e.distress ? 'danger' : 'default'}
                onClick={() => track(e.id)}>
                {(e.distress || sprites[e.sprite]) && <img alt="" width={24} height={24} className="swk-sprite-img"
                  src={e.distress ? assetUrl('/Textures/_Goobstation/Interface/Emotes/surprised.png')
                    : protoSpriteUrl(e.sprite, sprites[e.sprite])} />}
                <span style={{ color: e.color }}>{e.name}</span>
              </Button>
            ))}
          </ButtonGroup>
        </div>
      </div>
      <ButtonGroup fullWidth>
        <Button title={data.visibilityHint} selected={data.enabled} onClick={() => sendAction('visibility')}>{data.visibility}</Button>
        <Button title={data.alarmHint} variant={data.distress ? 'danger' : 'default'} onClick={() => sendAction('distress')}>⚠</Button>
        <Button title={data.clearHint} onClick={() => sendAction('clear')}>{data.clear}</Button>
      </ButtonGroup>
      <span className="swk-item__sub">{data.footer}</span>
    </div>
  );
}
