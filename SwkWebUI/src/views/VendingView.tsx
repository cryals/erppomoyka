import { useMemo, useState } from 'react';
import { Badge, Button, ButtonGroup, Icon, Label, Search, Section, Placeholder } from '@swk/components';
import { protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface VendingItemEntry {
  index: number;
  type: number;
  category?: 'regular' | 'contraband' | 'emagged';
  id: string;
  name: string;
  amount: number;
  spriteCached?: boolean;
}

export interface VendingState {
  title: string;
  enabled: boolean;
  status: 'ready' | 'busy' | 'denied' | 'broken' | 'off';
  items: VendingItemEntry[];
}

export function VendingView({ data, lang }: { data: VendingState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const [layout, setLayout] = useState<'grid' | 'list'>('grid');
  const [category, setCategory] = useState<'all' | 'regular' | 'contraband' | 'emagged'>('all');
  const sprites = useSprites();

  const hasExtraCategories = useMemo(
    () => data.items.some((it) => it.category === 'contraband' || it.category === 'emagged'),
    [data.items],
  );

  const filtered = useMemo(() => {
    const q = query.trim().toLowerCase();
    return data.items.filter((item) => {
      if (category !== 'all' && (item.category ?? 'regular') !== category) return false;
      if (q && !item.name.toLowerCase().includes(q)) return false;
      return true;
    });
  }, [data.items, query, category]);

  const statusMeta = {
    ready: { label: tr(lang, 'statusReady'), variant: 'success' as const, icon: 'check_circle' },
    busy: { label: tr(lang, 'statusBusy'), variant: 'warning' as const, icon: 'timer' },
    denied: { label: tr(lang, 'statusDenied'), variant: 'danger' as const, icon: 'lock' },
    broken: { label: tr(lang, 'statusBroken'), variant: 'danger' as const, icon: 'warning' },
    off: { label: tr(lang, 'statusOff'), variant: 'default' as const, icon: 'power_settings_new' },
  }[data.status];

  const getSpriteUrl = (item: VendingItemEntry) => {
    const ver = sprites.protos[item.id] ?? (item.spriteCached ? 1 : undefined);
    return ver ? protoSpriteUrl(item.id, ver) : null;
  };

  return (
    <div className="swk-stack" style={{ height: '100%', minHeight: 0 }}>
      {/* TGstation-style top bar: Search + Grid/List LayoutToggle + Status */}
      <div className="swk-row">
        <Search
          value={query}
          placeholder={tr(lang, 'vendSearch')}
          onChange={setQuery}
          className="swk-grow swk-v-vend-search"
        />
        <ButtonGroup>
          <Button
            size="small"
            icon="grid_view"
            variant={layout === 'grid' ? 'primary' : 'default'}
            selected={layout === 'grid'}
            ariaLabel={tr(lang, 'vendGrid')}
            title={tr(lang, 'vendGrid')}
            onClick={() => setLayout('grid')}
          />
          <Button
            size="small"
            icon="view_list"
            variant={layout === 'list' ? 'primary' : 'default'}
            selected={layout === 'list'}
            ariaLabel={tr(lang, 'vendList')}
            title={tr(lang, 'vendList')}
            onClick={() => setLayout('list')}
          />
        </ButtonGroup>
        {data.status !== 'ready' && (
          <Label size="small" variant={statusMeta.variant} icon={statusMeta.icon}>
            {statusMeta.label}
          </Label>
        )}
      </div>

      {/* Product section */}
      <Section size="xsmall" className="swk-panel swk-grow swk-panel--scroll">
        {filtered.length === 0 ? (
          <Placeholder className="swk-grow" title={tr(lang, 'vendEmpty')} />
        ) : layout === 'grid' ? (
          <div className="swk-vend-grid">
            {filtered.map((item) => {
              const canVend = data.enabled && item.amount > 0;
              const imgUrl = getSpriteUrl(item);
              const catClass =
                item.category === 'contraband'
                  ? 'swk-vend-tile--contraband'
                  : item.category === 'emagged'
                    ? 'swk-vend-tile--emagged'
                    : '';

              return (
                <Button
                  key={`${item.type}-${item.id}-${item.index}`}
                  size="small"
                  disabled={!canVend}
                  title={`${item.name} (x${item.amount})`}
                  className={['swk-vend-tile', catClass].filter(Boolean).join(' ')}
                  onClick={() => sendAction('eject', { index: item.index })}
                >
                  <span className="swk-vend-tile__content">
                    <span className="swk-vend-tile__stock">x{item.amount}</span>
                    <span
                      className="swk-sprite-box"
                      style={{ width: 48, height: 48, background: 'transparent', border: 'none' }}
                    >
                      {imgUrl ? (
                        <img
                          className="swk-sprite-img"
                          src={imgUrl}
                          alt={item.name}
                          width={44}
                          height={44}
                        />
                      ) : (
                        <Icon name="grid_view" size={22} />
                      )}
                    </span>
                    <span className="swk-vend-tile__name">{item.name}</span>
                  </span>
                </Button>
              );
            })}
          </div>
        ) : (
          <div className="swk-v-list">
            {filtered.map((item) => {
              const canVend = data.enabled && item.amount > 0;
              const imgUrl = getSpriteUrl(item);
              return (
                <Button
                  key={`${item.type}-${item.id}-${item.index}`}
                  size="small"
                  disabled={!canVend}
                  className="swk-vend-row"
                  title={item.name}
                  fullWidth
                  onClick={() => sendAction('eject', { index: item.index })}
                >
                  <span className="swk-vend-row__content">
                    <span className="swk-sprite-box" style={{ width: 34, height: 34 }}>
                      {imgUrl ? (
                        <img
                          className="swk-sprite-img"
                          src={imgUrl}
                          alt={item.name}
                          width={30}
                          height={30}
                        />
                      ) : (
                        <Icon name="grid_view" size={16} />
                      )}
                    </span>
                    <span className="swk-item__name swk-grow">{item.name}</span>
                    <Badge
                      size="small"
                      variant={
                        item.amount === 0
                          ? 'default'
                          : item.category === 'contraband'
                            ? 'danger'
                            : item.category === 'emagged'
                              ? 'warning'
                              : 'primary'
                      }
                    >
                      x{item.amount}
                    </Badge>
                  </span>
                </Button>
              );
            })}
          </div>
        )}
      </Section>

      {/* TGstation-style bottom Category Selector (shown when Contraband/Emagged items exist) */}
      {hasExtraCategories && (
        <div className="swk-row swk-row--wrap">
          <ButtonGroup fullWidth>
            <Button
              size="small"
              variant={category === 'all' ? 'primary' : 'default'}
              selected={category === 'all'}
              onClick={() => setCategory('all')}
            >
              {tr(lang, 'vendCatAll')}
            </Button>
            <Button
              size="small"
              variant={category === 'regular' ? 'primary' : 'default'}
              selected={category === 'regular'}
              onClick={() => setCategory('regular')}
            >
              {tr(lang, 'vendCatRegular')}
            </Button>
            {data.items.some((i) => i.category === 'contraband') && (
              <Button
                size="small"
                variant={category === 'contraband' ? 'danger' : 'default'}
                selected={category === 'contraband'}
                onClick={() => setCategory('contraband')}
              >
                {tr(lang, 'vendCatContraband')}
              </Button>
            )}
            {data.items.some((i) => i.category === 'emagged') && (
              <Button
                size="small"
                variant={category === 'emagged' ? 'secondary' : 'default'}
                selected={category === 'emagged'}
                onClick={() => setCategory('emagged')}
              >
                {tr(lang, 'vendCatEmagged')}
              </Button>
            )}
          </ButtonGroup>
        </div>
      )}
    </div>
  );
}
