import { useEffect, useState } from 'react';
import { Button } from '@swk/components';
import { useSprites } from '../App';
import { assetUrl, entitySpriteUrl, sendAction } from '../bridge';
import { RgbChannels } from './NavMapBeaconView';

export interface SwordState {
  nt: boolean;
  cycle: boolean;
  color: string;
  label: string;
  confirm: string;
  left: string;
  right: string;
}

export function SwordView({ data }: { data: SwordState }) {
  const [color, setColor] = useState(data.color);
  const [cycle, setCycle] = useState(data.cycle);
  const sprite = useSprites().entities.blade;
  useEffect(() => {
    const timer = window.setTimeout(() => sendAction('preview', { color }), 65);
    return () => window.clearTimeout(timer);
  }, [color]);
  return (
    <div className="swk-stack">
      <div className="swk-row">
        {sprite && <img className={'swk-sprite-img' + (cycle ? ' swk-v-sword__cycle' : '')} alt=""
          src={entitySpriteUrl('blade', sprite)} width={108} height={108} />}
        <div className="swk-stack swk-grow">
          <div className="swk-row">
            <span className="swk-swatch" style={{ backgroundColor: color }} />
            <strong>{data.label}</strong>
          </div>
          <RgbChannels color={color} onChange={setColor} />
        </div>
      </div>
      <Button fullWidth variant="primary" onClick={() => sendAction('confirm', { color, cycle })}>{data.confirm}</Button>
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.left}</span>
        <span>{data.right}</span>
        <Button size="small" variant="ghost" selected={cycle} onClick={() => setCycle(!cycle)}>
          <img width={19} height={19} alt="RGB" src={assetUrl(data.nt
            ? '/Textures/Interface/Nano/ntlogo.svg.png'
            : '/Textures/_Goobstation/Interface/syndicate_logo_white.svg.96dpi.png')} />
        </Button>
      </div>
    </div>
  );
}
