import { useEffect, useState } from 'react';
import { Alert, Button, Select, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface VoteTypeOption {
  id: number;
  key: string;
  label: string;
  available: boolean;
  timeoutText: string;
  isVotekick: boolean;
}

export interface VoteCallState {
  title: string;
  types: VoteTypeOption[];
  isAllowedVotekick: boolean;
  notTrustedText: string;
  players: { id: string; name: string }[];
  reasons: { id: string; label: string }[];
}

export function VoteCallView({ data, lang }: { data: VoteCallState; lang: SwkLang }) {
  const [selectedTypeId, setSelectedTypeId] = useState<string>(() =>
    String(data.types[0]?.id ?? 0),
  );
  const [selectedPlayer, setSelectedPlayer] = useState<string>('');
  const [selectedReason, setSelectedReason] = useState<string>('');

  const activeType =
    data.types.find((t) => String(t.id) === selectedTypeId) ?? data.types[0];

  useEffect(() => {
    if (data.players.length > 0 && !data.players.some((p) => p.id === selectedPlayer)) {
      setSelectedPlayer(data.players[0].id);
    }
  }, [data.players, selectedPlayer]);

  useEffect(() => {
    if (data.reasons.length > 0 && !data.reasons.some((r) => r.id === selectedReason)) {
      setSelectedReason(data.reasons[0].id);
    }
  }, [data.reasons, selectedReason]);

  const isVotekick = Boolean(activeType?.isVotekick);
  const canCreate =
    Boolean(activeType?.available) &&
    (!isVotekick || (data.isAllowedVotekick && Boolean(selectedPlayer) && Boolean(selectedReason)));

  return (
    <div className="swk-stack">
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{tr(lang, 'voteType')}</span>
        <Select
          value={String(activeType?.id ?? 0)}
          options={data.types.map((t) => ({ value: String(t.id), label: t.label }))}
          onChange={(val) => {
            setSelectedTypeId(val);
            sendAction('selectType', { typeId: Number.parseInt(val, 10) });
          }}
        />
      </Section>

      {activeType && !activeType.available && activeType.timeoutText && (
        <Alert variant="warning" icon="timer">
          {activeType.timeoutText}
        </Alert>
      )}

      {isVotekick && !data.isAllowedVotekick && data.notTrustedText && (
        <Alert variant="danger" icon="shield">
          {data.notTrustedText}
        </Alert>
      )}

      {isVotekick && data.isAllowedVotekick && (
        <Section size="xsmall" className="swk-panel">
          <span className="swk-panel__title">{tr(lang, 'votePlayer')}</span>
          <div className="swk-row">
            <div className="swk-grow">
              <Select
                value={selectedPlayer}
                options={data.players.map((p) => ({ value: p.id, label: p.name }))}
                onChange={setSelectedPlayer}
              />
            </div>
            <Button
              size="medium"
              variant="secondary"
              icon="visibility"
              disabled={!selectedPlayer}
              onClick={() => sendAction('follow', { userId: selectedPlayer })}
            >
              {tr(lang, 'voteFollow')}
            </Button>
          </div>

          <span className="swk-panel__title" style={{ marginTop: 4 }}>
            {tr(lang, 'voteReason')}
          </span>
          <Select
            value={selectedReason}
            options={data.reasons.map((r) => ({ value: r.id, label: r.label }))}
            onChange={setSelectedReason}
          />
        </Section>
      )}

      {isVotekick && (
        <Alert variant="warning" icon="warning">
          {tr(lang, 'voteWarning')}
        </Alert>
      )}

      <Button
        size="large"
        variant="primary"
        icon="check_circle"
        fullWidth
        disabled={!canCreate}
        onClick={() =>
          sendAction('createVote', {
            typeId: activeType?.id ?? 0,
            playerId: isVotekick ? selectedPlayer : '',
            reasonId: isVotekick ? selectedReason : '',
          })
        }
      >
        {tr(lang, 'voteCreate')}
      </Button>
    </div>
  );
}
