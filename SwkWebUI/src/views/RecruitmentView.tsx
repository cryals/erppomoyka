import { Alert, Button, ButtonGroup, Card, DescriptionList } from '@swk/components';
import { sendAction } from '../bridge';

export interface RecruitmentState {
  invitation: string;
  organizationLabel: string;
  organization: string;
  implantLabel: string;
  implant: string;
  warning: string;
  description: string;
  accept: string;
  decline: string;
}

export function RecruitmentView({ data }: { data: RecruitmentState }) {
  return (
    <div className="swk-stack">
      <Card size="small" title={data.invitation}>
        <DescriptionList
          divider
          items={[
            { term: data.organizationLabel, description: data.organization },
            { term: data.implantLabel, description: data.implant },
          ]}
        />
      </Card>
      <Alert variant="warning" title={data.warning}>{data.description}</Alert>
      <ButtonGroup fullWidth>
        <Button variant="primary" onClick={() => sendAction('accept')}>{data.accept}</Button>
        <Button variant="danger" onClick={() => sendAction('decline')}>{data.decline}</Button>
      </ButtonGroup>
    </div>
  );
}
