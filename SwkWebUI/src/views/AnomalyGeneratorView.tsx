import { Button, Label, Progress, Section } from '@swk/components';
import { useSprites } from '../App';
import { assetUrl, entitySpriteUrl, sendAction } from '../bridge';

export interface AnomalyGeneratorState {
  fuel: string;
  progress: number;
  charges: string;
  cooldown: string;
  ready: boolean;
  status: string;
  generate: string;
  left: string;
  right: string;
}

const plain = (value: string) => value.replace(/\[color=[^\]]+\]|\[\/color\]/gi, '');

export function AnomalyGeneratorView({ data }: { data: AnomalyGeneratorState }) {
  const version = useSprites().entities.generator;
  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <div className="swk-stack swk-grow">
            <div className="swk-row swk-row--between">
              <span className="swk-panel__title">{data.fuel}</span>
              <strong>{plain(data.charges)}</strong>
            </div>
            <Progress value={data.progress} max={1} variant="primary" />
            <span className="swk-item__sub">{plain(data.cooldown)}</span>
            <Label variant={data.ready ? 'success' : 'danger'}>{plain(data.status)}</Label>
          </div>
          {version && <img alt="" className="swk-sprite-img" width={96} height={96}
            src={entitySpriteUrl('generator', version)} />}
        </div>
      </Section>
      <Button fullWidth variant="primary" disabled={!data.ready} onClick={() => sendAction('generate')}>
        {data.generate}
      </Button>
      <div className="swk-row swk-item__sub">
        <span className="swk-grow">{data.left}</span>
        <span>{data.right}</span>
        <img src={assetUrl('/Textures/Interface/Nano/ntlogo.svg.png')} width={19} height={19} alt="" />
      </div>
    </div>
  );
}
