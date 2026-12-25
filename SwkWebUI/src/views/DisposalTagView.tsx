import { useEffect, useState } from 'react';
import { Button, Input, Label } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface DisposalTagState {
  title: string;
  mode: 'router' | 'tagger';
  maxLength: number;
  tagsText: string;
  editable: boolean;
}

export function DisposalTagView({ data, lang }: { data: DisposalTagState; lang: SwkLang }) {
  const [text, setText] = useState(data.tagsText);

  useEffect(() => {
    setText(data.tagsText);
  }, [data.tagsText]);

  const submit = (nextText: string) => {
    const trimmed = nextText.slice(0, data.maxLength);
    setText(trimmed);
    sendAction('submit', { tag: trimmed });
  };

  const parsedTags =
    data.mode === 'router'
      ? text
          .split(',')
          .map((t) => t.trim())
          .filter(Boolean)
      : text.trim()
        ? [text.trim()]
        : [];

  const removeTag = (idx: number) => {
    const remaining = parsedTags.filter((_, i) => i !== idx);
    submit(remaining.join(', '));
  };

  return (
    <div className="swk-stack" style={{ gap: 8 }}>
      <div className="swk-panel" style={{ gap: 8 }}>
        <div className="swk-row swk-row--between">
          <span className="swk-panel__title">
            {data.mode === 'router' ? tr(lang, 'tagRouterLabel') : tr(lang, 'tagTaggerLabel')}
          </span>
          <span className="swk-mono swk-item__sub">
            {text.length} / {data.maxLength}
          </span>
        </div>

        <form
          className="swk-row"
          style={{ gap: 6 }}
          onSubmit={(e) => {
            e.preventDefault();
            if (data.editable) submit(text);
          }}
        >
          <div className="swk-grow">
            <Input
              size="small"
              value={text}
              disabled={!data.editable}
              placeholder={
                data.mode === 'router' ? tr(lang, 'tagRouterPlaceholder') : tr(lang, 'tagTaggerPlaceholder')
              }
              onChange={(raw) => setText(raw.slice(0, data.maxLength))}
            />
          </div>
          <Button
            size="small"
            disabled={!data.editable || text.length === 0}
            icon="backspace"
            onClick={() => submit('')}
          >
            {tr(lang, 'chemClear')}
          </Button>
          <Button
            size="small"
            variant="primary"
            disabled={!data.editable}
            icon="check"
            onClick={() => submit(text)}
          >
            {tr(lang, 'adminApply')}
          </Button>
        </form>

        <div className="swk-row" style={{ gap: 4, flexWrap: 'wrap', minHeight: 24 }}>
          {parsedTags.length === 0 ? (
            <span className="swk-item__sub">{tr(lang, 'tagNone')}</span>
          ) : (
            parsedTags.map((tag, idx) => (
              <span key={`${tag}-${idx}`} className="swk-tag-chip">
                <Label size="small" variant="primary" icon="label">
                  {tag}
                </Label>
                {data.mode === 'router' && data.editable && (
                  <button
                    type="button"
                    className="swk-tag-chip__del"
                    onClick={() => removeTag(idx)}
                    aria-label="Remove tag"
                  >
                    ×
                  </button>
                )}
              </span>
            ))
          )}
        </div>
      </div>
    </div>
  );
}
