import { Card, Placeholder, Table } from '@swk/components';

export interface RecruitmentMemberListState {
  organization: string;
  count: string;
  empty: string;
  nameHeader: string;
  recruiterHeader: string;
  timeHeader: string;
  members: { id: string; name: string; recruiter: string; time: string }[];
}

export function RecruitmentMemberListView({ data }: { data: RecruitmentMemberListState }) {
  return (
    <div className="swk-stack">
      <Card size="small" title={data.organization} footer={data.count}>
        {data.members.length === 0 ? (
          <Placeholder title={data.empty} />
        ) : (
          <Table
            compact
            columns={[
              { key: 'name', header: data.nameHeader },
              { key: 'recruiter', header: data.recruiterHeader },
              { key: 'time', header: data.timeHeader, align: 'right' },
            ]}
            rows={data.members}
          />
        )}
      </Card>
    </div>
  );
}
