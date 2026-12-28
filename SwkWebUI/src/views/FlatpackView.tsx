import { Button, Section } from '@swk/components';
import { useSprites } from '../App';
import { protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { MaterialPanel, type LatheState } from './LatheView';

export interface FlatpackState extends Pick<LatheState, 'materials' | 'siloLinked'> {
  materialsTitle: string;
  sprite: string;
  name: string;
  hint?: string;
  costTitle?: string;
  costs?: { name: string; amount: string }[];
  enabled: boolean;
  packing: boolean;
  pack: string;
}

export function FlatpackView({ data, lang }: { data: FlatpackState; lang: SwkLang }) {
  const version = useSprites().protos[data.sprite];
  return (
    <div className="swk-split swk-split--two swk-v-catalog">
      <Section size="xsmall" className="swk-panel">
        <div className="swk-stack swk-panel--scroll">
          {version && <img className="swk-sprite-img" width={96} height={96}
            src={protoSpriteUrl(data.sprite, version)} alt="" />}
          <strong>{data.name}</strong>
          {data.hint && <span className="swk-item__sub">{data.hint}</span>}
          {data.costTitle && <span className="swk-panel__title">{data.costTitle}</span>}
          {data.costs?.map(({ name, amount }, i) => (
            <div className="swk-row" key={i}>
              <span className="swk-grow">{name}</span>
              <strong>{amount}</strong>
            </div>
          ))}
        </div>
        <Button fullWidth variant="primary" loading={data.packing} disabled={!data.enabled}
          onClick={() => sendAction('pack')}>{data.pack}</Button>
      </Section>
      <MaterialPanel data={data} title={data.materialsTitle} lang={lang} />
    </div>
  );
}
