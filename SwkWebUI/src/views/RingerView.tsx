import { useEffect, useState } from 'react';
import { Button, Label } from '@swk/components';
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
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between">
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

        <div className="swk-ringer__slots">
          {notes.map((n, idx) => (
            <button
              key={idx}
              type="button"
              className={`swk-ringer__slot${activeSlot === idx ? ' is-selected' : ''}`}
              onClick={() => setActiveSlot(idx)}
            >
              <span className="swk-ringer__slot-idx">#{idx + 1}</span>
              <span className="swk-ringer__slot-note swk-mono">{n}</span>
            </button>
          ))}
        </div>
      </div>

      {/* Piano Note Pad */}
      <div className="swk-panel" style={{ gap: 8 }}>
        <span className="swk-panel__title">
          {tr(lang, 'ringerPickNote')} (#{activeSlot + 1})
        </span>
        <div className="swk-ringer__keys">
          {ALL_NOTES.map((note) => {
            const sharp = note.includes('#');
            const selected = notes[activeSlot] === note;
            return (
              <button
                key={note}
                type="button"
                className={`swk-ringer__key swk-mono${sharp ? ' is-sharp' : ''}${selected ? ' is-selected' : ''}`}
                onClick={() => pickNote(note)}
              >
                {note}
              </button>
            );
          })}
        </div>

        <div className="swk-grid-2">
          <Button
            size="small"
            fullWidth
            icon="play_arrow"
            disabled={data.active}
            onClick={() => sendAction('test')}
          >
            {tr(lang, 'ringerTest')}
          </Button>
          <Button
            size="small"
            fullWidth
            variant="primary"
            icon="save"
            disabled={saving}
            onClick={() => {
              setSaving(true);
              sendAction('set', { notes });
            }}
          >
            {tr(lang, 'ringerSave')}
          </Button>
        </div>
      </div>
    </div>
  );
}
