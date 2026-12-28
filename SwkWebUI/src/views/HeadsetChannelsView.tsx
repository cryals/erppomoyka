import { Checkbox, Placeholder } from '@swk/components';
import { tr } from '../i18n';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';

export interface HeadsetChannelsState {
  hint: string;
  channels: { id: string; label: string; enabled: boolean }[];
}

export function HeadsetChannelsView({ data, lang }: { data: HeadsetChannelsState; lang: SwkLang }) {
  const { entities } = useSprites();
  if (!data.channels.length) {
    return <Placeholder title={tr(lang, 'empty')} />;
  }

  return (
    <div className="swk-stack">
      {data.channels.map(({ id, label, enabled }) => (
        <div className="swk-row" key={id} title={data.hint}>
          {entities[id] && (
            <img className="swk-sprite-img" src={entitySpriteUrl(id, entities[id])} width={24} height={24} alt="" />
          )}
          <Checkbox label={label} checked={enabled} onChange={(checked) => sendAction('mute', { id, muted: !checked })} />
        </div>
      ))}
    </div>
  );
}
