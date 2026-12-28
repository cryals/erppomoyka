import { useEffect, useState } from 'react';
import { Button, ButtonGroup, Label, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface RingerState {
  title: string;
  active: boolean;
  notes: string[];
}

const ALL_NOTES = ['C', 'C#', 'D', 'D#', 'E', 'F', 'F#', 'G', 'G#', 'A', 'A#', 'B'];

export function RingerView({ data, lang }: { data: RingerState; lang: SwkLang }) {
  const [notes, setNotes] = useState<string[]>(() =>
    data.notes.length === 6 ? [...data.notes] : ['A', 'A', 'A', 'A', 'A', 'A'],
  );
  const [activeSlot, setActiveSlot] = useState(0);
  const [saving, setSaving] = useState(false);
  const melody = data.notes.join(',');

  useEffect(() => {
    const savedNotes = melody.split(',');
    if (savedNotes.length === 6) {
      setNotes(savedNotes);
    }
  }, [melody]);

  useEffect(() => {
    if (!saving) return;
    const timeout = window.setTimeout(() => setSaving(false), 333);
    return () => window.clearTimeout(timeout);
  }, [saving]);

  const isDirty = notes.some((n, i) => n !== (data.notes[i] ?? 'A'));

  const pickNote = (note: string) => {
    const next = [...notes];
    next[activeSlot] = note;
    setNotes(next);
    setActiveSlot((prev) => (prev + 1) % 6);
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      {/* 6-Note Sequence */}
      <Section size="xsmall" className="swk-panel">
        <div className="swk-row swk-row--between swk-row--wrap">
          <span className="swk-panel__title">{tr(lang, 'ringerMelody')}</span>
          <div className="swk-row" style={{ gap: 6 }}>
            {data.active && (
              <Label size="small" variant="success" icon="volume_up">
                {tr(lang, 'ringerPlaying')}
              </Label>
            )}
            {isDirty && (
              <Label size="small" variant="warning">
                {tr(lang, 'ringerUnsaved')}
              </Label>
            )}
          </div>
        </div>

        <ButtonGroup fullWidth>
          {notes.map((note, idx) => (
            <Button key={idx} size="medium" selected={activeSlot === idx} onClick={() => setActiveSlot(idx)}>
              <span className="swk-ringer__note">
                <small>#{idx + 1}</small>
                <span className="swk-mono">{note}</span>
              </span>
            </Button>
          ))}
        </ButtonGroup>
      </Section>

      {/* Piano Note Pad */}
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">
          {tr(lang, 'ringerPickNote')} (#{activeSlot + 1})
        </span>
        {[ALL_NOTES.slice(0, 6), ALL_NOTES.slice(6)].map((row) => (
          <ButtonGroup key={row[0]} fullWidth>
            {row.map((note) => (
              <Button
                key={note}
                size="small"
                variant={note.includes('#') ? 'secondary' : 'default'}
                selected={notes[activeSlot] === note}
                onClick={() => pickNote(note)}
              >
                {note}
              </Button>
            ))}
          </ButtonGroup>
        ))}

        <ButtonGroup fullWidth>
          <Button
            size="small"
            icon="play_arrow"
            disabled={data.active}
            onClick={() => sendAction('test')}
          >
            {tr(lang, 'ringerTest')}
          </Button>
          <Button
            size="small"
            variant="primary"
            icon="save"
            loading={saving}
            onClick={() => {
              setSaving(true);
              sendAction('set', { notes });
            }}
          >
            {tr(lang, 'ringerSave')}
          </Button>
        </ButtonGroup>
      </Section>
    </div>
  );
}
