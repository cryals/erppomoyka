import { useState } from 'react';
import { tr, type DictKey } from '../i18n';
import type { SwkLang } from '../bridge';
import { Button, ButtonGroup, Label, Placeholder, Progress, Section, Tab } from '@swk/components';
import { sendAction } from '../bridge';

export interface AnomalyScannerState {
  parts: { text: string; color?: string; bold: boolean }[];
}

export function AnomalyScannerView({ data }: { data: AnomalyScannerState }) {
  return (
    <Section className="swk-panel" size="xsmall">
      <div style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', lineHeight: 1.65 }}>
        {data.parts.map((part, i) => (
          <span key={i} style={{ color: part.color, fontWeight: part.bold || part.color ? 600 : undefined }}>
            {part.text}
          </span>
        ))}
      </div>
    </Section>
  );
}

export interface NodeScannerState {
  connection: string;
  status: string | null;
  empty: string;
  ready: boolean;
  nodes: string[];
}

export function NodeScannerView({ data }: { data: NodeScannerState }) {
  return (
    <div className="swk-stack">
      <strong>{data.connection}</strong>
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--wrap">
          {data.nodes.length ? data.nodes.map(id => (
            <Label key={id} variant="highlight">{id}</Label>
          )) : <span className="swk-item__sub">{data.empty}</span>}
        </div>
      </Section>
      {data.status && <div><Label variant={data.ready ? 'success' : 'warning'}>{data.status}</Label></div>}
    </div>
  );
}

export interface ForensicScannerState {
  print: string;
  clear: string;
  canPrint: boolean;
  canClear: boolean;
  name: string;
  time?: string;
  empty: string;
  sections: { title: string; values: string[] }[];
}

export function ForensicScannerView({ data }: { data: ForensicScannerState }) {
  return (
    <div className="swk-stack" style={{ overflowWrap: 'anywhere' }}>
      <ButtonGroup fullWidth>
        <Button variant="primary" icon="print" disabled={!data.canPrint}
          onClick={() => sendAction('print')}>{data.print}</Button>
        <Button variant="danger" disabled={!data.canClear}
          onClick={() => sendAction('clear')}>{data.clear}</Button>
      </ButtonGroup>
      {data.name ? <strong>{data.name}</strong> : <Placeholder title={data.empty} />}
      {data.name && data.time && <span className="swk-item__sub">{data.time}</span>}
      {data.sections.map(section => (
        <Section size="xsmall" className="swk-panel" key={section.title}>
          <div className="swk-row">
            <span className="swk-panel__title swk-grow">{section.title}</span>
            <Label>{section.values.length}</Label>
          </div>
          {section.values.map((value, i) => <div key={i}>{value}</div>)}
        </Section>
      ))}
    </div>
  );
}

export interface GeneticsScannerState {
  revision: number;
  error: string | null;
  busy: boolean;
  canScan: boolean;
  scan: string;
  printer: boolean;
  canPrint: boolean;
  print: string;
  printSequence: string;
  heading: string;
  empty: string;
  instability: string;
  sequenceTitle: string;
  sequences: {
    number: number;
    name: string;
    label: string;
    description: string;
    instability: string;
    bases: string;
  }[];
}

export function GeneticsScannerView({ data }: { data: GeneticsScannerState }) {
  const [selected, setSelected] = useState<number>();
  const index = data.sequences.findIndex(entry => entry.number === selected);
  const current = data.sequences[index];
  const revision = data.revision;
  if (data.error) {
    return (
      <div className="swk-stack">
        <Placeholder title={data.error} />
        <Button fullWidth variant="primary" loading={data.busy} disabled={!data.canScan}
          onClick={() => sendAction('scan', { revision })}>{data.scan}</Button>
      </div>
    );
  }
  return (
    <div className="swk-stack" style={{ overflowWrap: 'anywhere' }}>
      <div className="swk-row swk-row--wrap">
        <span className="swk-panel__title swk-grow">{data.heading}</span>
        {data.printer && (
          <ButtonGroup>
            <Button icon="print" size="small" disabled={!data.canPrint}
              onClick={() => sendAction('print', { revision })}>{data.print}</Button>
            <Button size="small" disabled={!data.canPrint || !current}
              onClick={() => sendAction('printSequence', { index, revision })}>{data.printSequence}</Button>
          </ButtonGroup>
        )}
      </div>
      <div className="swk-row swk-row--wrap">
        {data.sequences.map(entry => (
          <Button key={entry.number} selected={entry.number === selected}
            onClick={() => setSelected(entry.number === selected ? undefined : entry.number)}>{entry.label}</Button>
        ))}
      </div>
      {current ? (
        <Section size="xsmall" className="swk-panel">
          <strong>{current.name}</strong>
          <div>{current.description}</div>
          <span>{data.instability} {current.instability}</span>
          <span className="swk-panel__title">{data.sequenceTitle}</span>
          <div className="swk-row swk-row--wrap">
            {Array.from(current.bases, (base, i) => (
              <Label key={i} shape="square" variant={base === 'X' ? 'default' : 'AT'.includes(base) ? 'success' : 'primary'}>
                {base}
              </Label>
            ))}
          </div>
        </Section>
      ) : <Placeholder title={data.empty} />}
    </div>
  );
}

interface PlantReading {
  text: string;
  value?: number;
  max?: number;
  danger?: boolean;
  tone?: 'heading' | 'danger' | 'success';
}

type PlantKey = Extract<DictKey, `plant_${string}`>;

export interface PlantAnalyzerState {
  mode: number;
  busy: boolean;
  entry: number;
  gene: number;
  empty: string;
  tabs: string[];
  report?: PlantReading[];
  target?: string;
  plant?: string;
  genetics?: string;
  traits?: Record<string, string | null>;
  mutations?: string[];
  subtypes?: string[];
  genes?: string[];
  bank?: { kind: string; name: string; value: string; foreign?: boolean; divisor?: string }[];
}

export function PlantAnalyzerView({ data, lang }: { data: PlantAnalyzerState; lang: SwkLang }) {
  const label = (name: string) => tr(lang, ('plant_' + name) as PlantKey);
  const selected = data.bank?.[data.entry];
  return (
    <div className="swk-stack" style={{ overflowWrap: 'anywhere' }}>
      <Tab activeId={String(data.mode)} items={data.tabs.map((text, i) => ({
        id: String(i), label: text, disabled: data.busy, content: null,
      }))} onChange={id => sendAction('mode', { index: Number(id) })} />
      {data.target && <strong>{data.target}</strong>}
      {data.report?.map((row, i) => (
        <div key={i}>
          {row.tone === 'heading' ? <strong className="swk-panel__title">{row.text}</strong>
            : row.tone ? <Label variant={row.tone}>{row.text}</Label> : <span>{row.text}</span>}
          {!!row.max && <Progress value={row.value ?? 0} max={row.max} variant={row.danger ? 'danger' : 'primary'} />}
        </div>
      ))}
      {!data.plant && !data.target && data.mode < 2 && <Placeholder title={data.empty} />}
      {data.plant && data.plant !== data.target && <strong>{data.plant}</strong>}
      {data.traits && (
        <Section size="xsmall" className="swk-panel">
          <span className="swk-panel__title">{data.genetics}</span>
          {Object.entries(data.traits).map(([key, value]) => (
            <div className="swk-row swk-row--wrap" key={key}>
              <span className="swk-grow">{label(key)}</span>
              <strong>{value || '−'}</strong>
            </div>
          ))}
        </Section>
      )}
      {data.mutations && (
        <Section size="xsmall" className="swk-panel">
          <span className="swk-panel__title">{data.tabs[1]}</span>
          <div>{data.mutations.join(', ') || '−'}</div>
          <span className="swk-panel__title">{label('subtypes')}</span>
          <div>{data.subtypes?.join(', ') || '−'}</div>
        </Section>
      )}
      {data.genes && (
        <ButtonGroup orientation="vertical" fullWidth>
          {data.genes.map((gene, index) => (
            <Button key={index} selected={index === data.gene} disabled={data.busy}
              onClick={() => sendAction('gene', { index })}>{gene}</Button>
          ))}
        </ButtonGroup>
      )}
      {data.bank && (
        <>
          <Button variant="danger" disabled={!selected || data.busy} title={selected?.name}
            onClick={() => sendAction('delete', { index: data.entry })}>
            {label('delete')}{selected ? ' · ' + selected.name : ''}
          </Button>
          {!data.bank.length && <Placeholder title={tr(lang, 'empty')} />}
          {data.bank.map((entry, index) => (
            <div className="swk-stack" key={index}>
              {entry.kind !== data.bank?.[index - 1]?.kind && <span className="swk-panel__title">{label(entry.kind)}</span>}
              <Button fullWidth selected={index === data.entry} disabled={data.busy}
                onClick={() => sendAction('entry', { index })}>
                {entry.name}{entry.foreign ? ' · ' + label('foreign') : ''} · {entry.value}
              </Button>
              {entry.divisor && <span className="swk-item__sub">{label('divisor')} {entry.divisor}</span>}
            </div>
          ))}
        </>
      )}
    </div>
  );
}
