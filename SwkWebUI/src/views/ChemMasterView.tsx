import { useEffect, useState } from 'react';
import { Badge, Button, ButtonGroup, Input, Tab, Section, Text } from '@swk/components';
import { assetUrl, sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface ChemMasterReagent {
  index: number;
  name: string;
  quantity: number;
  color: string;
}

export interface ChemMasterEntity {
  name: string;
  quantity: number;
}

export interface ChemMasterContainer {
  displayName: string;
  currentVolume: number;
  maxVolume: number;
  holdsReagents: boolean;
  holdsEntities: boolean;
  entities: ChemMasterEntity[];
  reagents: ChemMasterReagent[];
}

export interface ChemMasterState {
  title: string;
  mode: 'transfer' | 'discard';
  sortingLabel: string;
  drawSource: 'internal' | 'external';
  bufferCurrentVolume: number;
  bufferMaxVolume: number;
  selectedPillType: number;
  pillTypesCount: number;
  pillDosageLimit: number;
  labelMaxLength: number;
  labelSeq: number;
  generatedLabel: string;
  inputTabLabel: string;
  outputTabLabel: string;
  inputContainer: ChemMasterContainer | null;
  outputContainer: ChemMasterContainer | null;
  bufferReagents: ChemMasterReagent[];
}

const TRANSFER_ROWS = [
  ['1', '5', '10', '15', '20', '25', '30'],
  ['40', '50', '60', '100', '120', 'all'],
] as const;

export function ChemMasterView({ data, lang }: { data: ChemMasterState; lang: SwkLang }) {
  const [activeTab, setActiveTab] = useState('input');
  const [optMode, setOptMode] = useState(data.mode);
  const [optDrawSource, setOptDrawSource] = useState(data.drawSource);
  const [optPillType, setOptPillType] = useState(data.selectedPillType);
  const [labelText, setLabelText] = useState(data.generatedLabel || '');
  const [pillDosage, setPillDosage] = useState(1);
  const [pillNumber, setPillNumber] = useState(0);
  const [bottleDosage, setBottleDosage] = useState(0);

  useEffect(() => {
    setOptMode(data.mode);
  }, [data.mode]);

  useEffect(() => {
    setOptDrawSource(data.drawSource);
  }, [data.drawSource]);

  useEffect(() => {
    setOptPillType(data.selectedPillType);
  }, [data.selectedPillType]);

  useEffect(() => {
    if (data.labelSeq > 0) {
      setLabelText(data.generatedLabel || '');
    }
  }, [data.labelSeq, data.generatedLabel]);

  const outContainer = data.outputContainer;
  const remainingCap = outContainer
    ? Math.max(0, Math.floor(outContainer.maxVolume - outContainer.currentVolume))
    : 0;
  const holdsReagents = Boolean(outContainer?.holdsReagents);
  const holdsEntities = Boolean(outContainer?.holdsEntities);
  const pillNumberMax = holdsEntities ? remainingCap : 0;
  const bottleAmountMax = holdsReagents ? remainingCap : 0;
  const sourceVolume =
    optDrawSource === 'internal'
      ? Math.floor(data.bufferCurrentVolume)
      : Math.floor(data.inputContainer?.currentVolume ?? 0);

  // Keep dosage/count defaults synchronized with SS14 ChemMasterWindow.UpdateDosageFields
  useEffect(() => {
    const nextDosage = Math.min(sourceVolume, data.pillDosageLimit || 50);
    setPillDosage(nextDosage);
    if (nextDosage > 0 && pillNumberMax > 0) {
      setPillNumber(Math.min(Math.floor(sourceVolume / nextDosage), pillNumberMax));
    } else {
      setPillNumber(0);
    }
    setBottleDosage(Math.min(bottleAmountMax, sourceVolume));
  }, [sourceVolume, data.pillDosageLimit, pillNumberMax, bottleAmountMax]);

  const renderAmountButtons = (index: number, isBuffer: boolean) => (
    <div className="swk-v-amounts">
      {TRANSFER_ROWS.map((row) => (
        <ButtonGroup key={row[0]} fullWidth>
          {row.map((amt) => (
            <Button
              key={amt}
              size="small"
              onClick={() => sendAction('reagentTransfer', { index, amount: amt, isBuffer })}
            >
              {amt === 'all' ? tr(lang, 'cmAll') : amt}
            </Button>
          ))}
        </ButtonGroup>
      ))}
    </div>
  );

  const inputTabContent = (
    <div className="swk-cm__pane">
      {/* Input Container */}
      <Section size="xsmall" className="swk-panel swk-cm__section">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8, minWidth: 0 }}>
            <span className="swk-panel__title">{tr(lang, 'cmInputContainer')}</span>
            {data.inputContainer && (
              <Badge size="small" variant="secondary">
                {data.inputContainer.displayName}: {data.inputContainer.currentVolume.toFixed(0)}/
                {data.inputContainer.maxVolume.toFixed(0)}u
              </Badge>
            )}
          </div>
          <Button
            size="small"
            icon="upload"
            disabled={!data.inputContainer}
            onClick={() => sendAction('ejectInput')}
          >
            {tr(lang, 'chemEjectBeaker')}
          </Button>
        </div>

        <div className="swk-cm__list">
          {!data.inputContainer ? (
            <Text as="div" variant="muted" align="center">{tr(lang, 'chemNoBeaker')}</Text>
          ) : data.inputContainer.reagents.length === 0 && data.inputContainer.entities.length === 0 ? (
            <Text as="div" variant="muted" align="center">{tr(lang, 'chemBeakerEmpty')}</Text>
          ) : (
            <>
              {data.inputContainer.entities.map((ent, idx) => (
                <div key={`in-e-${idx}`} className="swk-cm__row">
                  <span className="swk-cm__row-name">{ent.name}</span>
                  <span className="swk-mono swk-item__sub">{ent.quantity.toFixed(0)}u</span>
                </div>
              ))}
              {data.inputContainer.reagents.map((r) => (
                <div key={`in-r-${r.index}`} className="swk-cm__row">
                  <span className="swk-cm__stripe" style={{ backgroundColor: r.color }} />
                  <span className="swk-cm__row-name" title={r.name}>
                    {r.name}
                  </span>
                  <span className="swk-mono swk-cm__row-qty">{r.quantity.toFixed(1)}u</span>
                  {renderAmountButtons(r.index, false)}
                </div>
              ))}
            </>
          )}
        </div>
      </Section>

      {/* Internal Buffer */}
      <Section size="xsmall" className="swk-panel swk-cm__section">
        <div className="swk-row swk-row--between swk-row--wrap" style={{ gap: 6 }}>
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'cmBuffer')}</span>
            <Badge size="small" variant="primary">
              {data.bufferCurrentVolume.toFixed(0)}/{data.bufferMaxVolume.toFixed(0)}u
            </Badge>
          </div>
          <div className="swk-row" style={{ gap: 6 }}>
            <Button size="small" icon="sort" onClick={() => sendAction('cycleSort')}>
              {data.sortingLabel}
            </Button>
            <ButtonGroup>
              <Button
                size="small"
                variant={optMode === 'transfer' ? 'primary' : 'default'}
                selected={optMode === 'transfer'}
                onClick={() => {
                  setOptMode('transfer');
                  sendAction('setMode', { mode: 'transfer' });
                }}
              >
                {tr(lang, 'cmTransfer')}
              </Button>
              <Button
                size="small"
                variant={optMode === 'discard' ? 'danger' : 'default'}
                selected={optMode === 'discard'}
                onClick={() => {
                  setOptMode('discard');
                  sendAction('setMode', { mode: 'discard' });
                }}
              >
                {tr(lang, 'cmDiscard')}
              </Button>
            </ButtonGroup>
          </div>
        </div>

        <div className="swk-cm__list">
          {data.bufferReagents.length === 0 ? (
            <Text as="div" variant="muted" align="center">{tr(lang, 'cmBufferEmpty')}</Text>
          ) : (
            data.bufferReagents.map((r) => (
              <div key={`buf-r-${r.index}`} className="swk-cm__row">
                <span className="swk-cm__stripe" style={{ backgroundColor: r.color }} />
                <span className="swk-cm__row-name" title={r.name}>
                  {r.name}
                </span>
                <span className="swk-mono swk-cm__row-qty">{r.quantity.toFixed(1)}u</span>
                {renderAmountButtons(r.index, true)}
              </div>
            ))
          )}
        </div>
      </Section>
    </div>
  );

  const pillCountTotal = Math.max(1, data.pillTypesCount || 20);

  const outputTabContent = (
    <div className="swk-cm__pane">
      {/* Output Container */}
      <Section size="xsmall" className="swk-panel swk-v-beaker">
        <div className="swk-row swk-row--between">
          <div className="swk-row" style={{ gap: 8, minWidth: 0 }}>
            <span className="swk-panel__title">{tr(lang, 'cmOutputContainer')}</span>
            {outContainer && (
              <Badge size="small" variant="secondary">
                {outContainer.displayName}: {outContainer.currentVolume.toFixed(0)}/
                {outContainer.maxVolume.toFixed(0)}u
              </Badge>
            )}
          </div>
          <Button
            size="small"
            icon="upload"
            disabled={!outContainer}
            onClick={() => sendAction('ejectOutput')}
          >
            {tr(lang, 'chemEjectBeaker')}
          </Button>
        </div>

        <div className="swk-cm__list">
          {!outContainer ? (
            <Text as="div" variant="muted" align="center">{tr(lang, 'chemNoBeaker')}</Text>
          ) : outContainer.entities.length === 0 && outContainer.reagents.length === 0 ? (
            <Text as="div" variant="muted" align="center">{tr(lang, 'chemBeakerEmpty')}</Text>
          ) : (
            <>
              {outContainer.entities.map((ent, idx) => (
                <div key={`out-e-${idx}`} className="swk-cm__row">
                  <span className="swk-cm__row-name">{ent.name}</span>
                  <span className="swk-mono swk-item__sub">{ent.quantity.toFixed(0)}u</span>
                </div>
              ))}
              {outContainer.reagents.map((r) => (
                <div key={`out-r-${r.index}`} className="swk-cm__row">
                  <span className="swk-cm__stripe" style={{ backgroundColor: r.color }} />
                  <span className="swk-cm__row-name">{r.name}</span>
                  <span className="swk-mono swk-item__sub">{r.quantity.toFixed(1)}u</span>
                </div>
              ))}
            </>
          )}
        </div>
      </Section>

      {/* Packaging Controls */}
      <Section size="xsmall" className="swk-panel swk-grow swk-v-spread">
        <div className="swk-row swk-row--between swk-row--wrap" style={{ gap: 6 }}>
          <div className="swk-row" style={{ gap: 8 }}>
            <span className="swk-panel__title">{tr(lang, 'cmDrawSource')}</span>
            <ButtonGroup>
              <Button
                size="small"
                variant={optDrawSource === 'internal' ? 'primary' : 'default'}
                selected={optDrawSource === 'internal'}
                onClick={() => {
                  setOptDrawSource('internal');
                  sendAction('setDrawSource', { source: 'internal' });
                }}
              >
                {tr(lang, 'cmBuffer')}
              </Button>
              <Button
                size="small"
                variant={optDrawSource === 'external' ? 'primary' : 'default'}
                selected={optDrawSource === 'external'}
                onClick={() => {
                  setOptDrawSource('external');
                  sendAction('setDrawSource', { source: 'external' });
                }}
              >
                {tr(lang, 'cmBeaker')}
              </Button>
            </ButtonGroup>
          </div>
          <Badge size="small" variant="primary">
            {optDrawSource === 'internal'
              ? `${data.bufferCurrentVolume.toFixed(0)}/${data.bufferMaxVolume.toFixed(0)}u`
              : `${(data.inputContainer?.currentVolume ?? 0).toFixed(0)}u`}
          </Badge>
        </div>

        <div className="swk-row" style={{ gap: 8 }}>
          <span className="swk-item__sub swk-nowrap" style={{ minWidth: 82 }}>
            {tr(lang, 'cmLabel')}:
          </span>
          <div className="swk-grow">
            <Input
              size="small"
              value={labelText}
              placeholder={tr(lang, 'cmLabelPlaceholder')}
              onChange={(v) => setLabelText(v.slice(0, data.labelMaxLength || 50))}
            />
          </div>
        </div>

        {/* Pill Style Picker (real SS14 pills.rsi PNG sprites) */}
        <div className="swk-stack" style={{ gap: 4 }}>
          <span className="swk-item__sub">{tr(lang, 'cmPillStyle')}</span>
          <div className="swk-cm__pills">
            {Array.from({ length: pillCountTotal }, (_, i) => {
              const selected = optPillType === i;
              return (
                <Button
                  key={i}
                  size="large"
                  selected={selected}
                  title={`Pill #${i + 1}`}
                  onClick={() => {
                    setOptPillType(i);
                    sendAction('setPillType', { pillType: i });
                  }}
                >
                  <img
                    className="swk-sprite-img"
                    src={assetUrl(`/Textures/Objects/Specific/Chemistry/pills.rsi/pill${i + 1}.png`)}
                    alt={`Pill ${i + 1}`}
                    width={24}
                    height={24}
                  />
                </Button>
              );
            })}
          </div>
        </div>

        {/* Create Pills Row */}
        <div className="swk-row swk-row--between swk-row--wrap" style={{ gap: 8 }}>
          <span className="swk-panel__title" style={{ minWidth: 74 }}>
            {tr(lang, 'cmPills')}
          </span>
          <div className="swk-row" style={{ gap: 6 }}>
            <span className="swk-item__sub swk-nowrap">{tr(lang, 'cmCount')}:</span>
            <div style={{ width: 64 }}>
              <Input
                size="small"
                type="number"
                value={String(pillNumber)}
                onChange={(v) => {
                  const n = Number.parseInt(v, 10);
                  setPillNumber(Number.isFinite(n) ? Math.max(0, Math.min(pillNumberMax, n)) : 0);
                }}
              />
            </div>
            <span className="swk-item__sub swk-nowrap">{tr(lang, 'cmDosage')}:</span>
            <div style={{ width: 64 }}>
              <Input
                size="small"
                type="number"
                value={String(pillDosage)}
                onChange={(v) => {
                  const n = Number.parseInt(v, 10);
                  setPillDosage(Number.isFinite(n) ? Math.max(1, Math.min(data.pillDosageLimit || 50, n)) : 1);
                }}
              />
            </div>
            <Button
              size="small"
              variant="primary"
              icon="medication"
              disabled={!holdsEntities || pillNumber <= 0 || pillDosage <= 0}
              onClick={() =>
                sendAction('createPills', {
                  dosage: pillDosage,
                  count: pillNumber,
                  label: labelText,
                })
              }
            >
              {tr(lang, 'cmCreate')}
            </Button>
          </div>
        </div>

        {/* Create Bottle Row */}
        <div className="swk-row swk-row--between swk-row--wrap" style={{ gap: 8 }}>
          <span className="swk-panel__title" style={{ minWidth: 74 }}>
            {tr(lang, 'cmBottle')}
          </span>
          <div className="swk-row" style={{ gap: 6 }}>
            <span className="swk-item__sub swk-nowrap">{tr(lang, 'cmDosage')}:</span>
            <div style={{ width: 64 }}>
              <Input
                size="small"
                type="number"
                value={String(bottleDosage)}
                onChange={(v) => {
                  const n = Number.parseInt(v, 10);
                  setBottleDosage(Number.isFinite(n) ? Math.max(0, Math.min(bottleAmountMax, n)) : 0);
                }}
              />
            </div>
            <Button
              size="small"
              variant="primary"
              icon="science"
              disabled={!holdsReagents || bottleDosage <= 0}
              onClick={() =>
                sendAction('createBottle', {
                  dosage: bottleDosage,
                  label: labelText,
                })
              }
            >
              {tr(lang, 'cmCreate')}
            </Button>
          </div>
        </div>
      </Section>
    </div>
  );

  return (
    <Tab
      variant="underline"
      className="swk-cm-tabs"
      activeId={activeTab}
      onChange={setActiveTab}
      items={[
        {
          id: 'input',
          label: data.inputTabLabel || tr(lang, 'cmTabInput'),
          icon: 'science',
          content: inputTabContent,
        },
        {
          id: 'output',
          label: data.outputTabLabel || tr(lang, 'cmTabOutput'),
          icon: 'medication',
          content: outputTabContent,
        },
      ]}
    />
  );
}
