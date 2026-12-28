import { useMemo, useState } from 'react';
import { Alert, Badge, Button, ButtonGroup, Input, Label, Search, Section, Placeholder } from '@swk/components';
import { useSprites } from '../App';
import { entitySpriteUrl, protoSpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

interface LatheSprite {
  spriteKey?: string;
  product?: string;
}

export interface LatheMaterialEntry extends LatheSprite {
  amountText: string;
  id: string;
  name: string;
  sheets: number;
  maxEject: number;
  unit: string;
  canEject: boolean;
}

export interface LatheRecipeEntry extends LatheSprite {
  id: string;
  name: string;
  description: string;
  categories: string[];
  canProduce: boolean;
  costSummary: string;
  requiredAlerts: string;
}

export interface LatheQueueEntry extends LatheSprite {
  index: number;
  name: string;
  printed: number;
  requested: number;
}

export interface LatheState {
  title: string;
  hasDynamicPacks: boolean;
  defaultAmount: number;
  maxAmount: number;
  siloLinked: boolean;
  hasMiningPoints: boolean;
  miningPoints: number;
  canClaimMiningPoints: boolean;
  currentlyProducing: string | null;
  materials: LatheMaterialEntry[];
  categories: { id: string; name: string }[];
  recipes: LatheRecipeEntry[];
  queue: LatheQueueEntry[];
}

export function LatheView({ data, lang }: { data: LatheState; lang: SwkLang }) {
  const sprites = useSprites();
  const renderSprite = ({ spriteKey, product }: LatheSprite) => {
    const src = spriteKey && sprites.entities[spriteKey]
      ? entitySpriteUrl(spriteKey, sprites.entities[spriteKey])
      : product && sprites.protos[product]
        ? protoSpriteUrl(product, sprites.protos[product])
        : null;
    return src && <img className="swk-sprite-img" src={src} width={32} height={32} alt="" />;
  };

  const [query, setQuery] = useState('');
  const [selectedCategory, setSelectedCategory] = useState<string>('__all__');
  const [amountText, setAmountText] = useState(String(data.defaultAmount || 1));

  const amount = useMemo(() => {
    const parsed = Number.parseInt(amountText, 10);
    if (!Number.isFinite(parsed) || parsed <= 0) return 1;
    return Math.min(data.maxAmount || 50, parsed);
  }, [amountText, data.maxAmount]);

  // Both locales mark only the missing quantity. Keep markup out of search and native tooltips.
  const recipes = useMemo(() => data.recipes.map((recipe) => {
    const parts = recipe.costSummary.split(/\[color=red\](.*?)\[\/color\]/gi);
    return { ...recipe, costSummary: parts.join(''), parts };
  }), [data.recipes]);

  const filteredRecipes = useMemo(() => {
    const q = query.trim().toLowerCase();
    return recipes.filter((r) => {
      if (selectedCategory !== '__all__' && !r.categories.includes(selectedCategory)) {
        return false;
      }
      if (q && !r.name.toLowerCase().includes(q) && !r.costSummary.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [recipes, query, selectedCategory]);

  const applyAmount = (nextNum: number) => {
    const clamped = Math.max(1, Math.min(data.maxAmount || 50, nextNum));
    setAmountText(String(clamped));
    sendAction('setAmount', { amount: clamped });
  };

  const handleAmountChange = (val: string) => {
    const clean = val.replace(/[^0-9]/g, '');
    setAmountText(clean);
    const parsed = Number.parseInt(clean, 10);
    if (Number.isFinite(parsed) && parsed > 0) {
      sendAction('setAmount', { amount: Math.min(data.maxAmount || 50, parsed) });
    }
  };

  return (
    <div className="swk-split swk-split--lathe swk-v-catalog">
      {/* Left column: Search, Qty stepper, Categories, Recipes */}
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row">
          <Search
            value={query}
            placeholder={tr(lang, 'searchPlaceholder')}
            onChange={setQuery}
            className="swk-grow"
          />
          <div className="swk-lathe-qty">
            <span className="swk-item__sub swk-nowrap">{tr(lang, 'latheAmount')}:</span>
            <div className="swk-lathe-qty__input">
              <Input
                size="small"
                value={amountText}
                onChange={handleAmountChange}
                placeholder="1"
              />
            </div>
            <ButtonGroup>
              <Button
                size="small"
                icon="remove"
                ariaLabel="-"
                disabled={amount <= 1}
                onClick={() => applyAmount(amount - 1)}
              />
              <Button
                size="small"
                icon="add"
                ariaLabel="+"
                disabled={amount >= (data.maxAmount || 50)}
                onClick={() => applyAmount(amount + 1)}
              />
            </ButtonGroup>
          </div>
        </div>

        <div
          className="swk-v-rail"
          onWheel={(event) => {
            const rail = event.currentTarget;
            if (!event.deltaX && rail.scrollWidth > rail.clientWidth) rail.scrollLeft += event.deltaY;
          }}
        >
          <ButtonGroup>
            <Button
              size="small"
              variant={selectedCategory === '__all__' ? 'primary' : 'default'}
              selected={selectedCategory === '__all__'}
              onClick={() => setSelectedCategory('__all__')}
            >
              {tr(lang, 'latheAllCategories')}
            </Button>
            {data.categories.map((cat) => (
              <Button
                key={cat.id}
                size="small"
                variant={selectedCategory === cat.id ? 'primary' : 'default'}
                selected={selectedCategory === cat.id}
                onClick={() => setSelectedCategory(cat.id)}
              >
                {cat.name}
              </Button>
            ))}
          </ButtonGroup>
        </div>

        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'latheRecipes')}</span>
          <Badge variant="secondary">
            {filteredRecipes.length}
          </Badge>
        </div>

        <div className="swk-v-list swk-panel--scroll swk-grow">
          {filteredRecipes.length === 0 ? (
            <Placeholder title={tr(lang, 'empty')} />
          ) : (
            filteredRecipes.map((recipe) => (
              <div
                key={recipe.id}
                className="swk-item"
                title={[recipe.name, recipe.requiredAlerts, recipe.costSummary, recipe.description].filter(Boolean).join('\n')}
              >
                {renderSprite(recipe)}
                <div className="swk-item__meta">
                  <span className="swk-item__name">{recipe.name}</span>
                  <span className="swk-item__sub">
                    {recipe.parts.map((part, i) => i % 2
                      ? <strong key={i} className="swk-v-lathe__missing">{part}</strong>
                      : part)}
                  </span>
                  {recipe.requiredAlerts && (
                    <span className="swk-item__sub" style={{ color: 'var(--swk-warning-border)' }}>
                      {recipe.requiredAlerts}
                    </span>
                  )}
                </div>
                <Button
                  size="small"
                  variant={recipe.canProduce ? 'primary' : 'default'}
                  icon="print"
                  disabled={!recipe.canProduce}
                  onClick={() => sendAction('queue', { recipe: recipe.id, amount })}
                >
                  {tr(lang, 'lathePrint')}
                </Button>
              </div>
            ))
          )}
        </div>
      </Section>

      {/* Right column: Actions, Fabricating, Queue, Materials */}
      <div className="swk-stack" style={{ minHeight: 0 }}>
        {(data.hasDynamicPacks || data.hasMiningPoints) && (
          <Section size="xsmall" className="swk-panel">
            <div className="swk-row swk-row--wrap swk-row--between">
              {data.hasDynamicPacks && (
                <Button
                  size="small"
                  variant="secondary"
                  icon="hub"
                  onClick={() => sendAction('serverList')}
                >
                  {tr(lang, 'latheResearchServers')}
                </Button>
              )}
              {data.hasMiningPoints && (
                <div className="swk-row">
                  <Badge variant="highlight" icon="star">
                    {data.miningPoints}
                  </Badge>
                  <Button
                    size="small"
                    variant="primary"
                    disabled={!data.canClaimMiningPoints}
                    onClick={() => sendAction('claimMiningPoints')}
                  >
                    {tr(lang, 'latheClaimPoints')}
                  </Button>
                </div>
              )}
            </div>
          </Section>
        )}

        <Section size="xsmall" className="swk-panel">
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'latheFabricating')}</span>
            {data.currentlyProducing ? (
              <Label size="small" variant="warning" icon="build">
                {tr(lang, 'statusBusy')}
              </Label>
            ) : (
              <Label size="small" variant="default">
                {tr(lang, 'latheIdle')}
              </Label>
            )}
          </div>
          {data.currentlyProducing ? (
            <div className="swk-row swk-row--between">
              <span className="swk-item__name">{data.currentlyProducing}</span>
              <Button
                size="small"
                variant="danger"
                icon="close"
                onClick={() => sendAction('abortFabricating')}
              >
                {tr(lang, 'latheAbort')}
              </Button>
            </div>
          ) : (
            <span className="swk-item__sub">{tr(lang, 'latheIdle')}</span>
          )}
        </Section>

        <Section size="xsmall" className="swk-panel swk-grow">
          <div className="swk-row swk-row--between">
            <div className="swk-row">
              <span className="swk-panel__title">{tr(lang, 'latheQueue')}</span>
              <Badge size="small" variant="primary">
                {data.queue.length}
              </Badge>
            </div>
            {data.queue.length > 0 && (
              <Button
                size="small"
                variant="danger"
                icon="delete"
                onClick={() => sendAction('resetQueue')}
              >
                {tr(lang, 'latheClearQueue')}
              </Button>
            )}
          </div>

          <div className="swk-v-list swk-panel--scroll swk-grow">
            {data.queue.length === 0 ? (
              <Placeholder title={tr(lang, 'latheQueueEmpty')} />
            ) : (
              data.queue.map((q) => (
                <div key={`${q.index}-${q.name}`} className="swk-item" title={q.name}>
                  {renderSprite(q)}
                  <div className="swk-item__meta">
                    <span className="swk-item__name">
                      {q.index + 1}. {q.name}
                    </span>
                    {q.requested > 1 && (
                      <span className="swk-item__sub swk-mono">
                        {q.printed} / {q.requested}
                      </span>
                    )}
                  </div>
                  <ButtonGroup>
                    <Button
                      size="small"
                      icon="arrow_upward"
                      ariaLabel="Move up"
                      disabled={q.index === 0}
                      onClick={() => sendAction('queueMoveUp', { index: q.index })}
                    />
                    <Button
                      size="small"
                      icon="arrow_downward"
                      ariaLabel="Move down"
                      disabled={q.index >= data.queue.length - 1}
                      onClick={() => sendAction('queueMoveDown', { index: q.index })}
                    />
                    <Button
                      size="small"
                      variant="danger"
                      icon="close"
                      ariaLabel="Remove"
                      onClick={() => sendAction('queueDelete', { index: q.index })}
                    />
                  </ButtonGroup>
                </div>
              ))
            )}
          </div>
        </Section>

        <MaterialPanel data={data} title={tr(lang, 'latheMaterials')} lang={lang} compact />
      </div>
    </div>
  );
}

export function MaterialPanel({ data, title, lang, compact }: {
  data: Pick<LatheState, 'materials' | 'siloLinked'>;
  title: string;
  lang: SwkLang;
  compact?: boolean;
}) {
  const sprites = useSprites();
  return (
    <Section size="xsmall" className={compact ? 'swk-panel swk-v-materials' : 'swk-panel'}>
      <div className="swk-row swk-row--between">
        <span className="swk-panel__title">{title}</span>
        {data.siloLinked && (
          <Label size="small" variant="success" icon="hub">
            {tr(lang, 'latheSiloLinked')}
          </Label>
        )}
      </div>

      <div className="swk-v-list swk-panel--scroll">
        {data.materials.length === 0 ? (
          <Alert variant="default">{tr(lang, 'latheNoMaterials')}</Alert>
        ) : (
          data.materials.map((mat) => (
            <div key={mat.id} className="swk-item" title={mat.name}>
              {mat.spriteKey && sprites.entities[mat.spriteKey] && (
                <img className="swk-sprite-img" src={entitySpriteUrl(mat.spriteKey, sprites.entities[mat.spriteKey])} width={32} height={32} alt="" />
              )}
              <div className="swk-item__meta">
                <span className="swk-item__name">{mat.name}</span>
                <span className="swk-item__sub swk-mono">
                  {mat.amountText}
                </span>
              </div>
              {mat.canEject && (
                <ButtonGroup>
                  {[1, 5, 10].map((sheets) => (
                    <Button
                      key={sheets}
                      title={`${mat.name}: ${sheets} ${mat.unit}`}
                      size="small"
                      disabled={mat.maxEject < sheets}
                      onClick={() => sendAction('ejectMaterial', { material: mat.id, sheets })}
                    >
                      -{sheets}
                    </Button>
                  ))}
                </ButtonGroup>
              )}
            </div>
          ))
        )}
      </div>
    </Section>
  );
}
