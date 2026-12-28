import { useEffect, useState } from 'react';
import { Button, Input, Select, Placeholder } from '@swk/components';
import { tr } from '../i18n';
import { sendAction, type SwkLang } from '../bridge';

export interface CameraSetupState {
  name: string;
  submit: string;
  router: boolean;
  canName: boolean;
  canSetNetwork: boolean;
  networks: { value: string; label: string }[];
  selected: string | null;
}

export function CameraSetupView({ data, lang }: { data: CameraSetupState; lang: SwkLang }) {
  const [name, setName] = useState(data.name);
  const initial = data.selected ?? data.networks[0]?.value;
  const [choice, setNetwork] = useState(initial);
  const network = data.networks.some(({ value }) => value === choice) ? choice : initial;
  useEffect(() => setName(data.name), [data.name]);
  useEffect(() => setNetwork(initial), [initial]);

  if (data.router && !data.networks.length) {
    return <Placeholder title={tr(lang, 'empty')} />;
  }

  return (
    <div className="swk-stack">
      {!data.router && (
        <form className="swk-row" onSubmit={(event) => {
          event.preventDefault();
          if (data.canName) sendAction('name', { value: name });
        }}>
          <Input className="swk-grow" disabled={!data.canName} value={name} onChange={setName} />
          <Button type="submit" variant="primary" disabled={!data.canName}>{data.submit}</Button>
        </form>
      )}
      {data.networks.length > 0 && (
        <div className="swk-row">
          <Select className="swk-grow" options={data.networks} value={network}
            disabled={!data.canSetNetwork} onChange={setNetwork} />
          <Button variant="primary" disabled={!data.canSetNetwork}
            onClick={() => sendAction('network', { value: network })}>
            {data.submit}
          </Button>
        </div>
      )}
    </div>
  );
}
