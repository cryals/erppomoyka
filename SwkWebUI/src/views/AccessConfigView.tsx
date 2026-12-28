import { useEffect, useMemo, useState } from 'react';
import { Alert, Button, ButtonGroup, Label, Search, Section, Placeholder } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface AccessLevelItem {
  id: string;
  name: string;
  selected: boolean;
  disabled: boolean;
}

export interface AccessConfigState {
  title: string;
  mode: 'door' | 'overrider';
  showPrivilegedIdGrid: boolean;
  privilegedIdName: string;
  isPrivilegedIdPresent: boolean;
  privilegedButtonLabel: string;
  targetLabel: string;
  targetLabelColor: string;
  missingHeader: string;
  missingText: string;
  levels: AccessLevelItem[];
}

export function AccessConfigView({ data, lang }: { data: AccessConfigState; lang: SwkLang }) {
  const [query, setQuery] = useState('');
  const [selectedSet, setSelectedSet] = useState<Set<string>>(
    () => new Set(data.levels.filter((l) => l.selected).map((l) => l.id)),
  );

  useEffect(() => {
    setSelectedSet(new Set(data.levels.filter((l) => l.selected).map((l) => l.id)));
  }, [data.levels]);

  const filteredLevels = useMemo(() => {
    const q = query.trim().toLowerCase();
    if (!q) return data.levels;
    return data.levels.filter(
      (l) => l.name.toLowerCase().includes(q) || l.id.toLowerCase().includes(q),
    );
  }, [data.levels, query]);

  const anyEditable = useMemo(() => data.levels.some((l) => !l.disabled), [data.levels]);

  const commitSet = (next: Set<string>) => {
    setSelectedSet(next);
    sendAction('setAccess', { ids: Array.from(next) });
  };

  const toggleLevel = (id: string) => {
    const next = new Set(selectedSet);
    if (next.has(id)) next.delete(id);
    else next.add(id);
    commitSet(next);
  };

  const selectAllEditable = () => {
    const next = new Set(selectedSet);
    for (const l of data.levels) {
      if (!l.disabled) next.add(l.id);
    }
    commitSet(next);
  };

  const clearAllEditable = () => {
    const next = new Set(selectedSet);
    for (const l of data.levels) {
      if (!l.disabled) next.delete(l.id);
    }
    commitSet(next);
  };

  return (
    <div className="swk-stack" style={{ gap: 8, height: '100%', minHeight: 0 }}>
      {data.mode === 'overrider' && (
        <Section size="xsmall" className="swk-panel">
          {data.showPrivilegedIdGrid && (
            <div className="swk-row swk-row--between" style={{ gap: 8 }}>
              <div className="swk-row" style={{ gap: 6, minWidth: 0 }}>
                <span className="swk-panel__title">{tr(lang, 'accessPrivId')}</span>
                <Label
                  size="small"
                  variant={data.isPrivilegedIdPresent ? 'success' : 'default'}
                  icon="badge"
                >
                  {data.privilegedIdName || tr(lang, 'empty')}
                </Label>
              </div>
              <Button
                size="small"
                variant={data.isPrivilegedIdPresent ? 'danger' : 'primary'}
                icon={data.isPrivilegedIdPresent ? 'eject' : 'login'}
                onClick={() => sendAction('togglePrivilegedId')}
              >
                {data.privilegedButtonLabel}
              </Button>
            </div>
          )}

          {data.targetLabel && (
            <div className="swk-row swk-row--between" style={{ gap: 8 }}>
              <span className="swk-item__sub">{tr(lang, 'accessTarget')}</span>
              <span className="swk-mono" style={{ color: data.targetLabelColor, fontWeight: 600 }}>
                {data.targetLabel}
              </span>
            </div>
          )}

          {data.missingText && (
            <Alert variant="warning">
              <strong>{data.missingHeader}</strong> {data.missingText}
            </Alert>
          )}
        </Section>
      )}

      <Section size="xsmall" className="swk-panel swk-grow">
        <div className="swk-row swk-row--between" style={{ gap: 8 }}>
          <div className="swk-row" style={{ gap: 6 }}>
            <span className="swk-panel__title">{tr(lang, 'accessLevels')}</span>
            <span className="swk-mono swk-item__sub">
              {selectedSet.size} / {data.levels.length}
            </span>
          </div>
          <ButtonGroup>
            <Button size="small" disabled={!anyEditable} onClick={selectAllEditable}>
              {tr(lang, 'accessSelectAll')}
            </Button>
            <Button size="small" disabled={!anyEditable || selectedSet.size === 0} onClick={clearAllEditable}>
              {tr(lang, 'accessClearAll')}
            </Button>
          </ButtonGroup>
        </div>

        <Search
          className="swk-v-search-full"
          placeholder={tr(lang, 'searchPlaceholder')}
          value={query}
          onChange={setQuery}
        />

        <div className="swk-access__grid">
          {filteredLevels.length === 0 ? (
            <Placeholder className="swk-v-empty-grid" title={tr(lang, 'empty')} />
          ) : (
            filteredLevels.map((level) => {
              const active = selectedSet.has(level.id);
              return (
                <Button
                  key={level.id}
                  size="small"
                  disabled={level.disabled}
                  selected={active}
                  onClick={() => toggleLevel(level.id)}
                  title={level.name}
                >
                  {level.name}
                </Button>
              );
            })
          )}
        </div>
      </Section>
    </div>
  );
}
