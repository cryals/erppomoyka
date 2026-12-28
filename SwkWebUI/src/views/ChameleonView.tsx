import { Button, ButtonGroup, Section } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, sendAction } from '../bridge';

export interface ChameleonState {
  locked: boolean;
  departments: {
    name: string;
    outfits: { id: string; name: string; icon: string }[];
  }[];
}

export function ChameleonView({ data }: { data: ChameleonState }) {
  const { entities } = useSprites();
  return (
    <div className="swk-v-chameleon">
      {data.departments.map((dept) => (
        <Section key={dept.name} size="xsmall" className="swk-panel">
          <span className="swk-panel__title">{dept.name}</span>
          <ButtonGroup orientation="vertical" fullWidth>
            {dept.outfits.map(({ id, name, icon }) => (
              <Button key={id} title={name} disabled={data.locked} onClick={() => sendAction('outfit', { id })}>
                <span className="swk-row">
                  {entities[icon] && (
                    <img className="swk-sprite-img" src={entitySpriteUrl(icon, entities[icon])}
                      width={20} height={20} alt="" />
                  )}
                  <span className="swk-item__name">{name}</span>
                </span>
              </Button>
            ))}
          </ButtonGroup>
        </Section>
      ))}
    </div>
  );
}
