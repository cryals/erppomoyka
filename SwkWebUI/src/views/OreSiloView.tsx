import { Button, ButtonGroup, Placeholder, Section } from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';
import { MaterialPanel, type LatheState } from './LatheView';

export interface OreSiloState extends Pick<LatheState, 'materials' | 'siloLinked'> {
  clientsTitle: string;
  materialsTitle: string;
  clients: { id: string; text: string }[];
}

export function OreSiloView({ data, lang }: { data: OreSiloState; lang: SwkLang }) {
  return (
    <div className="swk-split swk-split--two swk-v-catalog">
      <Section size="xsmall" className="swk-panel">
        <span className="swk-panel__title">{data.clientsTitle}</span>
        <div className="swk-panel--scroll">
          {data.clients.length ? (
            <ButtonGroup orientation="vertical" fullWidth>
              {data.clients.map(({ id, text }) => (
                <Button key={id} title={text} onClick={() => sendAction('toggle', { id })}>
                  {text}
                </Button>
              ))}
            </ButtonGroup>
          ) : <Placeholder title={tr(lang, 'empty')} />}
        </div>
      </Section>
      <MaterialPanel data={data} title={data.materialsTitle} lang={lang} />
    </div>
  );
}
