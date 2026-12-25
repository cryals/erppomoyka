import { useEffect, useState } from 'react';
import {
  Alert,
  Label,
  Tab,
  Table,
  type TabItem,
  type TableColumn,
} from '@swk/components';
import { entitySpriteUrl, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { useSprites } from '../App';

export interface GasComponentEntry {
  name: string;
  moles: number;
  percent: number;
  color: string;
}

export interface GasMixData {
  name: string;
  volume: number;
  pressure: number;
  temperatureK: number;
  temperatureC: number;
  hasTemperature: boolean;
  gases: GasComponentEntry[];
}

export interface GasAnalyzerState {
  title: string;
  deviceUid: string;
  deviceSpriteKey?: string;
  deviceName: string;
  environment: GasMixData | null;
  deviceMixes: GasMixData[];
}

interface GasRow extends GasComponentEntry {
  id: string;
}

function getPressureBadge(
  mix: GasMixData,
  lang: SwkLang,
): { text: string; variant: 'success' | 'warning' | 'danger' | 'default' } {
  if (mix.pressure < 1) return { text: tr(lang, 'gasStatusVacuum'), variant: 'danger' };
  if (mix.pressure < 50) return { text: tr(lang, 'gasStatusLowPressure'), variant: 'warning' };
  if (mix.pressure > 220) return { text: tr(lang, 'gasStatusHighPressure'), variant: 'warning' };
  return { text: tr(lang, 'gasStatusNormal'), variant: 'success' };
}

function getTempBadge(mix: GasMixData, lang: SwkLang): { text: string; variant: 'warning' | 'danger' } | null {
  if (!mix.hasTemperature) return null;
  if (mix.temperatureC > 45) return { text: tr(lang, 'gasStatusHot'), variant: 'danger' };
  if (mix.temperatureC < 5) return { text: tr(lang, 'gasStatusCold'), variant: 'warning' };
  return null;
}

function GasDonutChart({
  gases,
  totalMoles,
  hoveredGas,
  onHover,
  lang,
}: {
  gases: GasComponentEntry[];
  totalMoles: number;
  hoveredGas: string | null;
  onHover: (name: string | null) => void;
  lang: SwkLang;
}) {
  const radius = 50;
  const circumference = 2 * Math.PI * radius;
  let cumulativePct = 0;

  const active = gases.find((g) => g.name === hoveredGas);

  return (
    <div className="swk-donut-wrap">
      <svg className="swk-donut-svg" viewBox="0 0 140 140">
        <circle
          cx="70"
          cy="70"
          r={radius}
          fill="none"
          stroke="var(--swk-bg-inset)"
          strokeWidth="17"
        />
        {gases.map((gas) => {
          const pct = Math.max(0, Math.min(100, gas.percent));
          const arcLen = (pct / 100) * circumference;
          const offset = -(cumulativePct / 100) * circumference;
          cumulativePct += pct;

          const isHovered = hoveredGas === gas.name;
          const isDimmed = hoveredGas !== null && !isHovered;

          return (
            <circle
              key={gas.name}
              cx="70"
              cy="70"
              r={radius}
              className="swk-donut-slice"
              stroke={gas.color}
              strokeWidth={isHovered ? 21 : 17}
              strokeDasharray={`${Math.max(1.5, arcLen - 1.2)} ${circumference}`}
              strokeDashoffset={offset}
              opacity={isDimmed ? 0.35 : 1}
              onMouseEnter={() => onHover(gas.name)}
              onMouseLeave={() => onHover(null)}
            >
              <title>{`${gas.name}: ${gas.moles.toFixed(2)} mol (${gas.percent.toFixed(1)}%)`}</title>
            </circle>
          );
        })}
      </svg>

      <div className="swk-donut-center">
        {active ? (
          <>
            <span className="swk-donut-center__val" style={{ color: active.color }}>
              {active.percent.toFixed(1)}%
            </span>
            <span className="swk-donut-center__sub" title={active.name}>
              {active.name}
            </span>
            <span className="swk-donut-center__sub swk-mono">
              {active.moles.toFixed(1)} mol
            </span>
          </>
        ) : (
          <>
            <span className="swk-donut-center__val">{totalMoles.toFixed(1)}</span>
            <span className="swk-donut-center__sub">
              {tr(lang, 'gasTotalMoles')} (mol)
            </span>
          </>
        )}
      </div>
    </div>
  );
}

function GasMixSection({
  mix,
  lang,
  compact,
  headerTitle,
  spriteUrl,
}: {
  mix: GasMixData;
  lang: SwkLang;
  compact?: boolean;
  headerTitle?: string;
  spriteUrl?: string | null;
}) {
  const [hoveredGas, setHoveredGas] = useState<string | null>(null);
  const totalMoles = mix.gases.reduce((acc, g) => acc + g.moles, 0);
  const pressureStatus = getPressureBadge(mix, lang);
  const tempStatus = getTempBadge(mix, lang);

  const rows: GasRow[] = mix.gases.map((g) => ({ ...g, id: g.name }));
  const columns: TableColumn<GasRow>[] = [
    {
      key: 'name',
      header: tr(lang, 'gasName'),
      render: (_, g) => (
        <div
          className="swk-row"
          style={{ gap: 6 }}
          onMouseEnter={() => setHoveredGas(g.name)}
          onMouseLeave={() => setHoveredGas(null)}
        >
          <span className="swk-swatch" style={{ backgroundColor: g.color }} />
          <span style={{ fontWeight: hoveredGas === g.name ? 700 : 400 }}>{g.name}</span>
        </div>
      ),
    },
    {
      key: 'moles',
      header: tr(lang, 'gasMoles'),
      align: 'right',
      render: (_, g) => <span className="swk-mono">{g.moles.toFixed(2)}</span>,
    },
    {
      key: 'percent',
      header: tr(lang, 'gasShare'),
      align: 'right',
      render: (_, g) => <span className="swk-mono">{g.percent.toFixed(1)}%</span>,
    },
  ];

  return (
    <div className="swk-gas-pane">
      {/* Single clean flat header row (no nested card inside tab!) */}
      <div className="swk-gas-head">
        <div className="swk-row" style={{ gap: 8, minWidth: 0 }}>
          {spriteUrl && (
            <img
              className="swk-sprite-img"
              src={spriteUrl}
              alt={headerTitle ?? mix.name}
              width={32}
              height={32}
            />
          )}
          <span className="swk-gas-head__title">{headerTitle ?? mix.name}</span>
        </div>
        <div className="swk-row" style={{ gap: 4 }}>
          <Label size="small" variant={pressureStatus.variant}>
            {pressureStatus.text}
          </Label>
          {tempStatus && (
            <Label size="small" variant={tempStatus.variant}>
              {tempStatus.text}
            </Label>
          )}
        </div>
      </div>

      {/* Single flat metrics strip instead of 3 nested boxes */}
      <div className="swk-gas-metrics">
        <div className="swk-gas-metric">
          <span className="swk-kpi__label">{tr(lang, 'gasVolume')}</span>
          <span className="swk-gas-metric__val">{mix.volume.toFixed(0)} L</span>
        </div>
        <div className="swk-gas-metric">
          <span className="swk-kpi__label">{tr(lang, 'gasPressure')}</span>
          <span className="swk-gas-metric__val">{mix.pressure.toFixed(2)} kPa</span>
        </div>
        {mix.hasTemperature && (
          <div className="swk-gas-metric">
            <span className="swk-kpi__label">{tr(lang, 'gasTemp')}</span>
            <span className="swk-gas-metric__val">
              {mix.temperatureK.toFixed(1)} K{' '}
              <span className="swk-item__sub">({mix.temperatureC.toFixed(1)} °C)</span>
            </span>
          </div>
        )}
      </div>

      {/* Donut on the LEFT + Table on the RIGHT */}
      {mix.gases.length === 0 ? (
        <div className="swk-empty">{tr(lang, 'gasVacuum')}</div>
      ) : compact ? (
        <div className="swk-stack">
          <div style={{ display: 'flex', justifyContent: 'center' }}>
            <GasDonutChart
              gases={mix.gases}
              totalMoles={totalMoles}
              hoveredGas={hoveredGas}
              onHover={setHoveredGas}
              lang={lang}
            />
          </div>
          <Table columns={columns} rows={rows} compact striped hover />
        </div>
      ) : (
        <div className="swk-gas-visual">
          <GasDonutChart
            gases={mix.gases}
            totalMoles={totalMoles}
            hoveredGas={hoveredGas}
            onHover={setHoveredGas}
            lang={lang}
          />
          <Table columns={columns} rows={rows} compact striped hover />
        </div>
      )}
    </div>
  );
}

export function GasAnalyzerView({ data, lang }: { data: GasAnalyzerState; lang: SwkLang }) {
  const hasDevice = data.deviceMixes.length > 0;
  const [tab, setTab] = useState(hasDevice ? 'device' : 'env');
  const sprites = useSprites();

  useEffect(() => {
    setTab(hasDevice ? 'device' : 'env');
  }, [data.deviceUid, hasDevice]);

  if (!data.environment && !hasDevice) {
    return <Alert variant="default">{tr(lang, 'gasNoData')}</Alert>;
  }

  const devVer = data.deviceSpriteKey ? sprites.entities[data.deviceSpriteKey] : undefined;
  const devSpriteUrl =
    data.deviceSpriteKey && devVer ? entitySpriteUrl(data.deviceSpriteKey, devVer) : null;

  if (!hasDevice) {
    return data.environment ? (
      <div className="swk-panel">
        <GasMixSection mix={data.environment} lang={lang} />
      </div>
    ) : null;
  }

  const deviceContent =
    data.deviceMixes.length === 1 ? (
      <GasMixSection
        mix={data.deviceMixes[0]}
        lang={lang}
        headerTitle={data.deviceName || data.deviceMixes[0].name}
        spriteUrl={devSpriteUrl}
      />
    ) : (
      <div className="swk-stack">
        {devSpriteUrl && (
          <div className="swk-row" style={{ gap: 8 }}>
            <img className="swk-sprite-img" src={devSpriteUrl} alt={data.deviceName} width={32} height={32} />
            <span className="swk-gas-head__title">{data.deviceName}</span>
          </div>
        )}
        <div
          className="swk-split"
          style={{
            gridTemplateColumns: `repeat(${Math.min(data.deviceMixes.length, 3)}, minmax(0, 1fr))`,
          }}
        >
          {data.deviceMixes.map((mix, idx) => (
            <GasMixSection
              key={`${mix.name}-${idx}`}
              mix={mix}
              lang={lang}
              compact
            />
          ))}
        </div>
      </div>
    );

  const tabItems: TabItem[] = [
    {
      id: 'device',
      label: data.deviceName || tr(lang, 'gasTabDevice'),
      icon: 'sensors',
      content: deviceContent,
    },
    {
      id: 'env',
      label: data.environment?.name || tr(lang, 'gasTabEnv'),
      icon: 'radar',
      content: data.environment ? <GasMixSection mix={data.environment} lang={lang} /> : null,
    },
  ];

  return (
    <Tab
      className="swk-admin-tabs swk-gas-tabs"
      variant="underline"
      items={tabItems}
      activeId={tab}
      onChange={setTab}
    />
  );
}
