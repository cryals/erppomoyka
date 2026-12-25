import { useMemo, useState } from 'react';
import { Alert, Badge, Button, ButtonGroup, Input, Label, Search } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface LatheMaterialEntry {
  id: string;
  name: string;
  sheets: number;
  maxEject: number;
  unit: string;
  canEject: boolean;
}

export interface LatheRecipeEntry {
  id: string;
  name: string;
  description: string;
  categories: string[];
  canProduce: boolean;
  costSummary: string;
  requiredAlerts: string;
}

export interface LatheQueueEntry {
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
  const [query, setQuery] = useState('');
  const [selectedCategory, setSelectedCategory] = useState<string>('__all__');
  const [amountText, setAmountText] = useState(String(data.defaultAmount || 1));

  const amount = useMemo(() => {
    const parsed = Number.parseInt(amountText, 10);
    if (!Number.isFinite(parsed) || parsed <= 0) return 1;
    return Math.min(data.maxAmount || 50, parsed);
  }, [amountText, data.maxAmount]);

  const filteredRecipes = useMemo(() => {
    const q = query.trim().toLowerCase();
    return data.recipes.filter((r) => {
      if (selectedCategory !== '__all__' && !r.categories.includes(selectedCategory)) {
        return false;
      }
      if (q && !r.name.toLowerCase().includes(q) && !r.costSummary.toLowerCase().includes(q)) {
        return false;
      }
      return true;
    });
  }, [data.recipes, query, selectedCategory]);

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
    <div className="swk-split swk-split--lathe">
      {/* Left column: Search, Qty stepper, Categories, Recipes */}
      <div className="swk-panel">
        <div className="swk-row">
          <Search
            value={query}
            placeholder={tr(lang, 'searchPlaceholder')}
            onChange={setQuery}
            className="swk-grow"
          />
          <div className="swk-lathe-qty">
            <span className="swk-item__sub swk-nowrap">{tr(lang, 'latheAmount')}:</span>
            <ButtonGroup>
              <Button
                size="small"
                icon="remove"
                ariaLabel="-"
                disabled={amount <= 1}
                onClick={() => applyAmount(amount - 1)}
              />
            </ButtonGroup>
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
                icon="add"
                ariaLabel="+"
                disabled={amount >= (data.maxAmount || 50)}
                onClick={() => applyAmount(amount + 1)}
              />
            </ButtonGroup>
          </div>
        </div>

        <div className="swk-filter-pills">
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
        </div>

        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">{tr(lang, 'latheRecipes')}</span>
          <Badge size="small" variant="secondary">
            {filteredRecipes.length}
          </Badge>
        </div>

        <div className="swk-list swk-panel--scroll swk-grow">
          {filteredRecipes.length === 0 ? (
            <div className="swk-empty">{tr(lang, 'empty')}</div>
          ) : (
            filteredRecipes.map((recipe) => (
              <div
                key={recipe.id}
                className={['swk-item', !recipe.canProduce && 'swk-item--disabled']
                  .filter(Boolean)
                  .join(' ')}
                title={recipe.description || recipe.costSummary}
              >
                <div className="swk-item__meta">
                  <span className="swk-item__name">{recipe.name}</span>
                  <span className="swk-item__sub swk-mono">{recipe.costSummary}</span>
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
      </div>

      {/* Right column: Actions, Fabricating, Queue, Materials */}
      <div className="swk-stack" style={{ minHeight: 0 }}>
        {(data.hasDynamicPacks || data.hasMiningPoints) && (
          <div className="swk-panel">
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
          </div>
        )}

        <div className="swk-panel">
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
        </div>

        <div className="swk-panel swk-grow" style={{ flex: 1 }}>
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

          <div className="swk-list swk-panel--scroll swk-grow">
            {data.queue.length === 0 ? (
              <div className="swk-empty">{tr(lang, 'latheQueueEmpty')}</div>
            ) : (
              data.queue.map((q) => (
                <div key={`${q.index}-${q.name}`} className="swk-item">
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
        </div>

        <div className="swk-panel" style={{ maxHeight: 220 }}>
          <div className="swk-row swk-row--between">
            <span className="swk-panel__title">{tr(lang, 'latheMaterials')}</span>
            {data.siloLinked && (
              <Label size="small" variant="success" icon="hub">
                {tr(lang, 'latheSiloLinked')}
              </Label>
            )}
          </div>

          <div className="swk-list swk-panel--scroll">
            {data.materials.length === 0 ? (
              <Alert variant="default">{tr(lang, 'latheNoMaterials')}</Alert>
            ) : (
              data.materials.map((mat) => (
                <div key={mat.id} className="swk-item">
                  <div className="swk-item__meta">
                    <span className="swk-item__name">{mat.name}</span>
                    <span className="swk-item__sub swk-mono">
                      {mat.sheets.toFixed(1)} {mat.unit}
                    </span>
                  </div>
                  {mat.canEject && (
                    <ButtonGroup>
                      {[1, 5, 10].map((sheets) => (
                        <Button
                          key={sheets}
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
        </div>
      </div>
    </div>
  );
}
