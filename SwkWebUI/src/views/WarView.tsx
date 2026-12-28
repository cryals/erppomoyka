import { useState } from 'react';
import { Alert, Button, Textarea } from '@swk/components';
import { sendAction } from '../bridge';

export interface WarState {
  declared: boolean;
  possible: boolean;
  placeholder: string;
  button: string;
  status: string;
  detail: string;
}

export function WarView({ data }: { data: WarState }) {
  const [message, setMessage] = useState('');
  return (
    <div className="swk-stack">
      <Alert variant={data.declared ? 'default' : data.possible ? 'success' : 'warning'} title={data.status}>
        {data.detail}
      </Alert>
      <Textarea value={message} rows={8} onChange={setMessage} placeholder={data.placeholder} disabled={data.declared} />
      <Button fullWidth variant="danger" disabled={data.declared} onClick={() => sendAction('declare', { message })}>
        {data.button}
      </Button>
    </div>
  );
}
