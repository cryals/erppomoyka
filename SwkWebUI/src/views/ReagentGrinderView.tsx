import { Badge, Button, ButtonGroup, Progress, Section, Text } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface GrinderChamberItem {
  netEntity: string;
  name: string;
  spriteKey?: string;
}

export interface GrinderReagentItem {
  name: string;
  quantity: number;
  color: string;
}

export interface ReagentGrinderState {
  title: string;
  powered: boolean;
  active: boolean;
  program: 'none' | 'grind' | 'juice';
  autoModeLabel: string;
  canGrind: boolean;
  canJuice: boolean;
  capacity?: number;
  hasBeaker: boolean;
  beakerName: string;
  beakerSpriteKey?: string;
  currentVolume?: number;
  maxVolume?: number;
  chamberItems: GrinderChamberItem[];
  beakerReagents: GrinderReagentItem[];
}

export function ReagentGrinderView({ data, lang }: { data: ReagentGrinderState; lang: SwkLang }) {
  const sprites = useSprites();
  const totalSlots = Math.max(9, data.capacity ?? 9, data.chamberItems.length);
  const emptyCount = Math.max(0, totalSlots - data.chamberItems.length);
  const beakerVer = data.beakerSpriteKey ? sprites.entities[data.beakerSpriteKey] : undefined;

  return (
    <div className="swk-grinder">
      <div className="swk-grinder__body">
        {/* Column 1: Auto Mode, Manual Mode, Beaker Preview */}
        <div className="swk-stack" style={{ minHeight: 0 }}>
          <Section size="xsmall" className="swk-panel">
            <span className="swk-panel__title">{tr(lang, 'grinderAuto')}</span>
            {!data.powered && <Badge>{tr(lang, 'statusOff')}</Badge>}
            <Button
              size="small"
              fullWidth
              variant="secondary"
              icon="tune"
              onClick={() => sendAction('toggleAuto')}
            >
              {data.autoModeLabel}
            </Button>
          </Section>

          <Section size="xsmall" className="swk-panel">
            <span className="swk-panel__title">{tr(lang, 'grinderManual')}</span>
            <ButtonGroup orientation="vertical" fullWidth>
              <Button
                size="small"
                fullWidth
                variant={data.program === 'grind' ? 'primary' : 'default'}
                selected={data.program === 'grind'}
                disabled={!data.canGrind}
                onClick={() => sendAction('grind')}
              >
                {tr(lang, 'grinderGrind')}
              </Button>
              <Button
                size="small"
                fullWidth
                variant={data.program === 'juice' ? 'primary' : 'default'}
                selected={data.program === 'juice'}
                disabled={!data.canJuice}
                onClick={() => sendAction('juice')}
              >
                {tr(lang, 'grinderJuice')}
              </Button>
            </ButtonGroup>
          </Section>

          <Section size="xsmall" className="swk-panel swk-grow swk-v-spread">
            <span className="swk-panel__title">{tr(lang, 'grinderBeaker')}</span>
            {data.hasBeaker ? (
              <div className="swk-stack" style={{ alignItems: 'center', gap: 6 }}>
                <div className="swk-sprite-box" style={{ width: 56, height: 56 }}>
                  {data.beakerSpriteKey && beakerVer ? (
                    <img
                      className="swk-sprite-img"
                      src={entitySpriteUrl(data.beakerSpriteKey, beakerVer)}
                      alt={data.beakerName}
                      width={48}
                      height={48}
                    />
                  ) : null}
                </div>
                <span className="swk-item__name" style={{ fontSize: 12, textAlign: 'center', width: '100%' }} title={data.beakerName}>
                  {data.beakerName}
                </span>
                {(data.maxVolume ?? 0) > 0 && (
                  <div style={{ width: '100%' }}>
                    <Progress
                      value={data.currentVolume ?? 0}
                      max={data.maxVolume ?? 1}
                      size="small"
                      showValue
                    />
                  </div>
                )}
              </div>
            ) : (
              <Text as="div" variant="muted" align="center">{tr(lang, 'grinderNoBeaker')}</Text>
            )}
          </Section>
        </div>

        {/* Column 2: Chamber Slot Grid with real SS14 sprites */}
        <div className="swk-stack" style={{ minHeight: 0 }}>
          <div className="swk-micro__header">{tr(lang, 'grinderChamber')}</div>
          <Section size="xsmall" className="swk-panel swk-grow swk-panel--scroll">
            <div className="swk-grinder__grid">
              {data.chamberItems.map((item) => {
                const ver = item.spriteKey ? sprites.entities[item.spriteKey] : undefined;
                return (
                  <Button
                    key={item.netEntity}
                    size="small"
                    className="swk-micro__slot"
                    disabled={data.active}
                    title={item.name}
                    onClick={() => sendAction('ejectChamber', { netEntity: item.netEntity })}
                  >
                    {item.spriteKey && ver ? (
                      <img
                        className="swk-sprite-img"
                        src={entitySpriteUrl(item.spriteKey, ver)}
                        alt={item.name}
                        width={46}
                        height={46}
                      />
                    ) : (
                      <span style={{ fontSize: 10 }}>{item.name}</span>
                    )}
                  </Button>
                );
              })}
              {Array.from({ length: emptyCount }).map((_, idx) => (
                <div key={`empty-${idx}`} className="swk-micro__slot swk-micro__slot--empty" />
              ))}
            </div>
          </Section>
          <Button
            size="small"
            variant="danger"
            fullWidth
            disabled={data.active || data.chamberItems.length === 0}
            onClick={() => sendAction('ejectAll')}
          >
            {tr(lang, 'grinderEjectAll')}
          </Button>
        </div>

        {/* Column 3: Beaker Solution Contents */}
        <div className="swk-stack" style={{ minHeight: 0 }}>
          <div className="swk-micro__header">
            {tr(lang, 'grinderSolution')}{' '}
            {data.hasBeaker && (data.maxVolume ?? 0) > 0 && (
              <Badge size="small" variant="secondary">
                {(data.currentVolume ?? 0).toFixed(0)}/{(data.maxVolume ?? 0).toFixed(0)}u
              </Badge>
            )}
          </div>
          <Section size="xsmall" className="swk-panel swk-grow swk-panel--scroll">
            {!data.hasBeaker ? (
              <Text as="div" variant="muted" align="center" className="swk-grow">{tr(lang, 'grinderNoBeaker')}</Text>
            ) : data.beakerReagents.length === 0 ? (
              <Text as="div" variant="muted" align="center" className="swk-grow">{tr(lang, 'grinderBeakerEmpty')}</Text>
            ) : (
              <div className="swk-v-list">
                {data.beakerReagents.map((r, idx) => (
                  <div key={`${r.name}-${idx}`} className="swk-item">
                    <div className="swk-row" style={{ minWidth: 0 }}>
                      <span className="swk-swatch" style={{ backgroundColor: r.color }} />
                      <span className="swk-item__name">{r.name}</span>
                    </div>
                    <span className="swk-mono swk-item__sub">{r.quantity.toFixed(1)}u</span>
                  </div>
                ))}
              </div>
            )}
          </Section>
          <Button
            size="small"
            variant="danger"
            fullWidth
            disabled={data.active || !data.hasBeaker}
            onClick={() => sendAction('ejectBeaker')}
          >
            {tr(lang, 'grinderEjectBeaker')}
          </Button>
        </div>
      </div>

      <div className="swk-micro__footer">
        <span>{tr(lang, 'grinderWarning')}</span>
        <span className="swk-mono">v1.2 · NT</span>
      </div>
    </div>
  );
}
