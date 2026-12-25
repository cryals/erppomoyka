import { useEffect, useMemo, useState } from 'react';
import { Button, ButtonGroup, Icon, Progress, Search } from '@swk/components';
import { entitySpriteUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface ChemJugEntry {
  index: number;
  id?: string;
  label: string;
  quantity: number;
  energyCost?: number;
  color: string;
}

export interface ChemContainerReagent {
  name: string;
  quantity: number;
  color: string;
}

export interface ChemDispenserState {
  title: string;
  energyMode?: boolean;
  batteryCharge?: number;
  batteryMaxCharge?: number;
  selectedAmount: string;
  beakerSpriteKey?: string;
  amounts: string[];
  hasContainer: boolean;
  containerName: string;
  currentVolume: number;
  maxVolume: number;
  containerReagents: ChemContainerReagent[];
  inventory: ChemJugEntry[];
}

export function ChemDispenserView({ data, lang }: { data: ChemDispenserState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const [optimisticAmount, setOptimisticAmount] = useState(data.selectedAmount);
  const sprites = useSprites();

  useEffect(() => {
    setOptimisticAmount(data.selectedAmount);
  }, [data.selectedAmount]);

  const numericAmounts = useMemo(
    () => data.amounts.filter((a) => a.toUpperCase() !== 'MAX'),
    [data.amounts],
  );
  const hasMax = useMemo(
    () => data.amounts.some((a) => a.toUpperCase() === 'MAX'),
    [data.amounts],
  );

  const filteredJugs = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return data.inventory;
    return data.inventory.filter((jug) => jug.label.toLowerCase().includes(q));
  }, [data.inventory, query]);

  const selectedNum = useMemo(() => {
    const parsed = Number.parseFloat(optimisticAmount);
    return Number.isFinite(parsed) && parsed > 0 ? parsed : 10;
  }, [optimisticAmount]);

  const batteryCharge = data.batteryCharge ?? 0;
  const batteryMax = Math.max(1, data.batteryMaxCharge ?? 1);
  const batteryPct = Math.round(Math.min(100, Math.max(0, (batteryCharge / batteryMax) * 100)));
  const batteryVariant = batteryPct > 60 ? 'success' : batteryPct > 30 ? 'warning' : 'danger';

  const fillVariant =
    data.maxVolume > 0 && data.currentVolume / data.maxVolume >= 0.95 ? 'warning' : 'primary';

  const beakerVer = data.beakerSpriteKey ? sprites.entities[data.beakerSpriteKey] : undefined;

  const selectAmount = (amt: string) => {
    setOptimisticAmount(amt);
    sendAction('setAmount', { amount: amt });
  };

  return (
    <div className="swk-chem">
      {/* Left column (SS14/TG compact style): Battery (if energy mode) + 3-col Amount keypad + Beaker sprite + Clear/Eject */}
      <div className="swk-chem__sidebar">
        {data.energyMode && (
          <div className="swk-chem__section">
            <div className="swk-row swk-row--between" style={{ gap: 6, flexWrap: 'nowrap' }}>
              <span className="swk-panel__title">{tr(lang, 'chemBattery')}</span>
              <span className="swk-mono swk-item__sub" style={{ whiteSpace: 'nowrap', fontSize: 11 }}>
                {Math.floor(batteryCharge)}/{Math.round(batteryMax)} J ({batteryPct}%)
              </span>
            </div>
            <Progress value={batteryCharge} max={batteryMax} variant={batteryVariant} size="small" />
          </div>
        )}

        <div className="swk-chem__section">
          <span className="swk-panel__title" style={{ textAlign: 'center' }}>
            {tr(lang, 'chemAmount')}
          </span>
          <div className="swk-chem__amounts">
            {numericAmounts.map((amt) => {
              const active = optimisticAmount === amt;
              return (
                <Button
                  key={amt}
                  size="small"
                  fullWidth
                  variant={active ? 'primary' : 'default'}
                  selected={active}
                  onClick={() => selectAmount(amt)}
                >
                  {amt}
                </Button>
              );
            })}
          </div>
          {hasMax && (
            <Button
              size="small"
              fullWidth
              variant={optimisticAmount === 'MAX' ? 'primary' : 'default'}
              selected={optimisticAmount === 'MAX'}
              onClick={() => selectAmount('MAX')}
            >
              MAX
            </Button>
          )}
        </div>

        <div className="swk-chem__beaker-box">
          {data.hasContainer ? (
            <>
              <div className="swk-chem__beaker-meta">
                <span className="swk-item__name" title={data.containerName}>
                  {data.containerName}
                </span>
                <span className="swk-mono swk-item__sub">
                  {data.currentVolume.toFixed(0)} / {data.maxVolume.toFixed(0)}u
                </span>
              </div>
              <div className="swk-chem__beaker-stage">
                {data.beakerSpriteKey && beakerVer ? (
                  <img
                    className="swk-sprite-img"
                    src={entitySpriteUrl(data.beakerSpriteKey, beakerVer)}
                    alt={data.containerName}
                    width={72}
                    height={72}
                  />
                ) : null}
              </div>
            </>
          ) : (
            <div className="swk-empty swk-grow" style={{ width: '100%', boxSizing: 'border-box' }}>
              {tr(lang, 'chemNoBeaker')}
            </div>
          )}

          <ButtonGroup fullWidth>
            <Button
              size="small"
              variant="danger"
              disabled={!data.hasContainer}
              onClick={() => sendAction('clear')}
            >
              {tr(lang, 'chemClear')}
            </Button>
            <Button
              size="small"
              variant="default"
              disabled={!data.hasContainer}
              onClick={() => sendAction('ejectBeaker')}
            >
              {tr(lang, 'chemEjectBeaker')}
            </Button>
          </ButtonGroup>
        </div>
      </div>

      {/* Right column (SS14/TG vertical split): Top 3-col 1-click reagents, Bottom Beaker solution */}
      <div className="swk-chem__main">
        <div className="swk-chem__reagents-area">
          {data.inventory.length > 15 && (
            <Search
              value={query}
              placeholder={tr(lang, 'searchPlaceholder')}
              onChange={setQuery}
              className="swk-search--full"
            />
          )}

          <div className="swk-chem__reagents-scroll">
            {filteredJugs.length === 0 ? (
              <div className="swk-empty">{tr(lang, 'chemNoJugs')}</div>
            ) : (
              <div className="swk-chem__reagents-grid">
                {filteredJugs.map((jug) => {
                  const unitCost = jug.energyCost ?? 0;
                  const totalCost = Math.round(unitCost * selectedNum * 10) / 10;
                  const canDispense = data.energyMode
                    ? data.hasContainer && totalCost <= batteryCharge + 0.001
                    : data.hasContainer && jug.quantity > 0;

                  const subText = data.energyMode
                    ? `${totalCost} J (${unitCost} J/u)`
                    : `${jug.quantity.toFixed(0)}u`;

                  const tooltip = data.energyMode
                    ? totalCost > batteryCharge
                      ? `${jug.label} — ${tr(lang, 'chemInsufficientEnergy')}`
                      : `${jug.label} (${subText})`
                    : `${jug.label} (${jug.quantity.toFixed(0)}u)`;

                  return (
                    <div key={`${jug.id ?? jug.index}-${jug.label}`} className="swk-chem__reagent-cell">
                      <button
                        type="button"
                        className="swk-chem__reagent-btn"
                        disabled={!canDispense}
                        title={tooltip}
                        onClick={() =>
                          sendAction('dispense', jug.id ? { id: jug.id, index: jug.index } : { index: jug.index })
                        }
                      >
                        <span
                          className="swk-chem__reagent-stripe"
                          style={{ backgroundColor: jug.color }}
                        />
                        <span className="swk-chem__reagent-text">
                          <span className="swk-chem__reagent-name">{jug.label}</span>
                          <span className="swk-chem__reagent-qty swk-mono">{subText}</span>
                        </span>
                      </button>
                      {!data.energyMode && (
                        <button
                          type="button"
                          className="swk-chem__eject-btn"
                          title={tr(lang, 'chemEjectJug')}
                          aria-label={tr(lang, 'chemEjectJug')}
                          onClick={() => sendAction('ejectJug', { index: jug.index })}
                        >
                          <Icon name="upload" size={13} />
                        </button>
                      )}
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        </div>

        <div className="swk-chem__contents">
          <div className="swk-row swk-row--between" style={{ gap: 10 }}>
            <span className="swk-panel__title">{tr(lang, 'chemBeaker')}</span>
            {data.hasContainer && (
              <div style={{ flex: 1, maxWidth: 220 }}>
                <Progress
                  value={data.currentVolume}
                  max={Math.max(1, data.maxVolume)}
                  variant={fillVariant}
                  size="small"
                />
              </div>
            )}
          </div>

          <div className="swk-chem__contents-list">
            {!data.hasContainer ? (
              <span className="swk-item__sub">{tr(lang, 'chemNoBeaker')}</span>
            ) : data.containerReagents.length === 0 ? (
              <span className="swk-item__sub">{tr(lang, 'chemBeakerEmpty')}</span>
            ) : (
              data.containerReagents.map((r, idx) => (
                <div key={`${r.name}-${idx}`} className="swk-chem__sol-row">
                  <span className="swk-swatch" style={{ backgroundColor: r.color }} />
                  <span className="swk-chem__sol-name">{r.name}:</span>
                  <span className="swk-mono swk-chem__sol-qty">{r.quantity.toFixed(1)}u</span>
                </div>
              ))
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
