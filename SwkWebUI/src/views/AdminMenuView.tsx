import { useEffect, useMemo, useState } from 'react';
import {
  Badge,
  Button,
  ButtonGroup,
  Checkbox,
  Input,
  Label,
  Placeholder,
  Search,
  Select,
  Tab,
  Table,
  type TabItem,
  type TableColumn,
} from '@swk/components';
import { sendAction, type SwkLang } from '../bridge';
import { tr } from '../i18n';

export interface AdminActionButton {
  id: string;
  label: string;
  icon: string;
  allowed: boolean;
  dangerous?: boolean;
}

export interface AdminPlayerRow {
  username: string;
  character: string;
  identity: string;
  job: string;
  role: string;
  roleColor: string;
  antag: boolean;
  connected: boolean;
  playtime: string;
  netEntity: string;
}

export interface AdminObjectRow {
  name: string;
  entity: string;
}

export interface AdminServerState {
  oocEnabled: boolean;
  loocEnabled: boolean;
  deadChatEnabled: boolean;
  canShutdown: boolean;
  canToggleChat: boolean;
  afkTime: string;
  adminAfkTime: string;
  afkConfirmTimeout: string;
}

export interface AdminPanicState {
  enabled: boolean;
  disableWithAdmins: boolean;
  enableWithoutAdmins: boolean;
  countDeadminned: boolean;
  showReason: boolean;
  minAccountAge: number;
  minOverallMinutes: number;
  canPanicBunker: boolean;
}

export interface AdminMenuState {
  title: string;
  playerCount: number;
  overlayEnabled: boolean;
  showDisconnected: boolean;
  objectType: 'grids' | 'maps' | 'stations';
  adminActions: AdminActionButton[];
  adminbusActions: AdminActionButton[];
  atmosActions: AdminActionButton[];
  roundActions: AdminActionButton[];
  server: AdminServerState;
  panic: AdminPanicState;
  players: AdminPlayerRow[];
  objects: AdminObjectRow[];
  canTeleport: boolean;
  canDelete: boolean;
}

interface PlayerTableRow extends AdminPlayerRow {
  id: string;
}

interface ObjectTableRow extends AdminObjectRow {
  id: string;
}

export function AdminMenuView({ data, lang }: { data: AdminMenuState; lang: SwkLang }) {
  const [activeTab, setActiveTab] = useState('admin');
  const [armedAction, setArmedAction] = useState<string | null>(null);
  const [playerQuery, setPlayerQuery] = useState('');
  const [objectQuery, setObjectQuery] = useState('');

  const [afkTime, setAfkTime] = useState(data.server.afkTime);
  const [adminAfkTime, setAdminAfkTime] = useState(data.server.adminAfkTime);
  const [afkConfirm, setAfkConfirm] = useState(data.server.afkConfirmTimeout);
  const [minAccAge, setMinAccAge] = useState(String(data.panic.minAccountAge));
  const [minOverall, setMinOverall] = useState(String(data.panic.minOverallMinutes));

  useEffect(() => {
    setAfkTime(data.server.afkTime);
    setAdminAfkTime(data.server.adminAfkTime);
    setAfkConfirm(data.server.afkConfirmTimeout);
  }, [data.server.afkTime, data.server.adminAfkTime, data.server.afkConfirmTimeout]);

  useEffect(() => {
    setMinAccAge(String(data.panic.minAccountAge));
    setMinOverall(String(data.panic.minOverallMinutes));
  }, [data.panic.minAccountAge, data.panic.minOverallMinutes]);

  useEffect(() => {
    if (!armedAction) return;
    const t = window.setTimeout(() => setArmedAction(null), 4000);
    return () => window.clearTimeout(t);
  }, [armedAction]);

  const filteredPlayers: PlayerTableRow[] = useMemo(() => {
    const q = playerQuery.trim().toLowerCase();
    return data.players
      .filter((p) => {
        if (!data.showDisconnected && !p.connected) return false;
        if (!q) return true;
        return (
          p.username.toLowerCase().includes(q) ||
          p.character.toLowerCase().includes(q) ||
          p.job.toLowerCase().includes(q) ||
          p.role.toLowerCase().includes(q)
        );
      })
      .map((p, idx) => ({ ...p, id: `${p.username}-${p.netEntity}-${idx}` }));
  }, [data.players, data.showDisconnected, playerQuery]);

  const filteredObjects: ObjectTableRow[] = useMemo(() => {
    const q = objectQuery.trim().toLowerCase();
    return data.objects
      .filter((o) => !q || o.name.toLowerCase().includes(q) || o.entity.toLowerCase().includes(q))
      .map((o) => ({ ...o, id: o.entity }));
  }, [data.objects, objectQuery]);

  const triggerAction = (btn: AdminActionButton) => {
    if (!btn.allowed) return;
    if (btn.dangerous && armedAction !== btn.id) {
      setArmedAction(btn.id);
      return;
    }
    setArmedAction(null);
    sendAction('action', { id: btn.id });
  };

  const renderActionGrid = (actions: AdminActionButton[]) => (
    <div className="swk-admin-actions">
      {actions.map((btn) => {
        const isArmed = armedAction === btn.id;
        return (
          <Button
            key={btn.id}
            size="medium"
            variant={btn.dangerous ? 'danger' : isArmed ? 'danger' : 'default'}
            icon={btn.icon}
            fullWidth
            disabled={!btn.allowed}
            title={btn.allowed ? btn.label : tr(lang, 'adminNoPerm')}
            onClick={() => triggerAction(btn)}
          >
            {isArmed ? tr(lang, 'adminConfirmDanger') : btn.label}
          </Button>
        );
      })}
    </div>
  );

  const playerColumns: TableColumn<PlayerTableRow>[] = [
    {
      key: 'username',
      header: tr(lang, 'adminColUser'),
      sortable: true,
      render: (_, p) => (
        <span className="swk-mono" style={{ opacity: p.connected ? 1 : 0.55 }}>
          {p.username}
        </span>
      ),
    },
    {
      key: 'character',
      header: tr(lang, 'adminColChar'),
      sortable: true,
      render: (_, p) => (
        <span style={{ color: p.antag && p.roleColor ? p.roleColor : undefined }}>
          {p.character}
          {p.identity && p.identity !== p.character ? ` [${p.identity}]` : ''}
        </span>
      ),
    },
    { key: 'job', header: tr(lang, 'adminColJob'), sortable: true },
    {
      key: 'role',
      header: tr(lang, 'adminColRole'),
      sortable: true,
      render: (_, p) => <span style={{ color: p.roleColor || undefined }}>{p.role}</span>,
    },
    {
      key: 'playtime',
      header: tr(lang, 'adminColTime'),
      align: 'right',
      render: (_, p) => <span className="swk-mono">{p.playtime}</span>,
    },
    {
      key: 'netEntity',
      header: tr(lang, 'adminColActions'),
      align: 'right',
      render: (_, p) =>
        p.netEntity ? (
          <ButtonGroup>
            <Button
              size="small"
              variant="secondary"
              onClick={() => sendAction('playerVV', { entity: p.netEntity })}
            >
              VV
            </Button>
            <Button
              size="small"
              variant="default"
              onClick={() => sendAction('playerVerbs', { entity: p.netEntity })}
            >
              {tr(lang, 'adminVerbs')}
            </Button>
          </ButtonGroup>
        ) : null,
    },
  ];

  const objectColumns: TableColumn<ObjectTableRow>[] = [
    { key: 'name', header: 'Name', sortable: true },
    {
      key: 'entity',
      header: 'Entity ID',
      sortable: true,
      render: (_, o) => <span className="swk-mono">{o.entity}</span>,
    },
    {
      key: 'id',
      header: tr(lang, 'adminColActions'),
      align: 'right',
      render: (_, o) => (
        <ButtonGroup>
          <Button
            size="small"
            variant="secondary"
            onClick={() => sendAction('objectVV', { entity: o.entity })}
          >
            VV
          </Button>
          <Button
            size="small"
            variant="primary"
            disabled={!data.canTeleport}
            onClick={() =>
              sendAction('objectTeleport', {
                entity: o.entity,
                objectType: data.objectType,
              })
            }
          >
            {tr(lang, 'adminTeleport')}
          </Button>
          <Button
            size="small"
            variant="danger"
            disabled={!data.canDelete}
            onClick={() => sendAction('objectDelete', { entity: o.entity })}
          >
            {tr(lang, 'adminDelete')}
          </Button>
        </ButtonGroup>
      ),
    },
  ];

  const tabItems: TabItem[] = [
    {
      id: 'admin',
      label: tr(lang, 'adminTabsAdmin'),
      icon: 'shield',
      content: renderActionGrid(data.adminActions),
    },
    {
      id: 'adminbus',
      label: tr(lang, 'adminTabsAdminbus'),
      icon: 'build',
      content: renderActionGrid(data.adminbusActions),
    },
    {
      id: 'atmos',
      label: tr(lang, 'adminTabsAtmos'),
      icon: 'sensors',
      content: renderActionGrid(data.atmosActions),
    },
    {
      id: 'round',
      label: tr(lang, 'adminTabsRound'),
      icon: 'play_arrow',
      content: renderActionGrid(data.roundActions),
    },
    {
      id: 'server',
      label: tr(lang, 'adminTabsServer'),
      icon: 'terminal',
      content: (
        <div className="swk-stack">
          <div className="swk-row swk-row--wrap">
            <Button
              variant="danger"
              icon="power_settings_new"
              disabled={!data.server.canShutdown}
              onClick={() => {
                if (armedAction !== 'shutdown') {
                  setArmedAction('shutdown');
                  return;
                }
                setArmedAction(null);
                sendAction('action', { id: 'shutdown' });
              }}
            >
              {armedAction === 'shutdown' ? tr(lang, 'adminConfirmDanger') : 'Shutdown'}
            </Button>
            <ButtonGroup fullWidth>
              <Button
                size="small"
                variant={data.server.oocEnabled ? 'primary' : 'default'}
                selected={data.server.oocEnabled}
                icon="chat"
                disabled={!data.server.canToggleChat}
                onClick={() => sendAction('action', { id: 'toggle_ooc' })}
              >
                OOC: {data.server.oocEnabled ? 'ON' : 'OFF'}
              </Button>
              <Button
                size="small"
                variant={data.server.loocEnabled ? 'primary' : 'default'}
                selected={data.server.loocEnabled}
                icon="chat"
                disabled={!data.server.canToggleChat}
                onClick={() => sendAction('action', { id: 'toggle_looc' })}
              >
                LOOC: {data.server.loocEnabled ? 'ON' : 'OFF'}
              </Button>
              <Button
                size="small"
                variant={data.server.deadChatEnabled ? 'primary' : 'default'}
                selected={data.server.deadChatEnabled}
                icon="chat"
                disabled={!data.server.canToggleChat}
                onClick={() => sendAction('action', { id: 'toggle_deadchat' })}
              >
                DeadChat: {data.server.deadChatEnabled ? 'ON' : 'OFF'}
              </Button>
            </ButtonGroup>
          </div>

          <span className="swk-panel__title" style={{ marginTop: 6 }}>
            {tr(lang, 'adminAfkTimers')}
          </span>

          <div className="swk-v-list">
            {[
              { key: 'afk.time', label: 'AFK Time', value: afkTime, set: setAfkTime },
              { key: 'afk.admin_time', label: 'Admin AFK Time', value: adminAfkTime, set: setAdminAfkTime },
              { key: 'afk.confirm_timeout', label: 'AFK Confirm Timeout', value: afkConfirm, set: setAfkConfirm },
            ].map((row) => (
              <div key={row.key} className="swk-item">
                <span className="swk-item__name" style={{ minWidth: 160 }}>
                  {row.label}
                </span>
                <div className="swk-row">
                  <div style={{ width: 96 }}>
                    <Input size="small" value={row.value} onChange={row.set} />
                  </div>
                  <Button
                    size="small"
                    variant="primary"
                    onClick={() => sendAction('setServerCvar', { key: row.key, value: row.value })}
                  >
                    {tr(lang, 'adminApply')}
                  </Button>
                </div>
              </div>
            ))}
          </div>
        </div>
      ),
    },
    {
      id: 'panic',
      label: tr(lang, 'adminTabsPanic'),
      icon: 'lock',
      content: (
        <div className="swk-stack">
          <div className="swk-row swk-row--between">
            <div className="swk-row">
              <span className="swk-panel__title">{tr(lang, 'adminPanicStatus')}</span>
              <Label variant={data.panic.enabled ? 'danger' : 'success'} icon="shield">
                {data.panic.enabled
                  ? tr(lang, 'adminPanicEnabled')
                  : tr(lang, 'adminPanicDisabled')}
              </Label>
            </div>
            <Button
              variant={data.panic.enabled ? 'danger' : 'primary'}
              icon="lock"
              disabled={!data.panic.canPanicBunker}
              onClick={() => sendAction('action', { id: 'panic_toggle' })}
            >
              {data.panic.enabled
                ? tr(lang, 'adminPanicEnabled')
                : tr(lang, 'adminPanicDisabled')}
            </Button>
          </div>

          <ButtonGroup orientation="vertical" fullWidth>
            <Button
              size="small"
              variant={data.panic.disableWithAdmins ? 'primary' : 'default'}
              selected={data.panic.disableWithAdmins}
              disabled={!data.panic.canPanicBunker}
              onClick={() => sendAction('action', { id: 'panic_disable_with_admins' })}
            >
              Auto-disable with admins
            </Button>
            <Button
              size="small"
              variant={data.panic.enableWithoutAdmins ? 'primary' : 'default'}
              selected={data.panic.enableWithoutAdmins}
              disabled={!data.panic.canPanicBunker}
              onClick={() => sendAction('action', { id: 'panic_enable_without_admins' })}
            >
              Auto-enable without admins
            </Button>
            <Button
              size="small"
              variant={data.panic.countDeadminned ? 'primary' : 'default'}
              selected={data.panic.countDeadminned}
              disabled={!data.panic.canPanicBunker}
              onClick={() => sendAction('action', { id: 'panic_count_deadminned' })}
            >
              Count deadminned
            </Button>
            <Button
              size="small"
              variant={data.panic.showReason ? 'primary' : 'default'}
              selected={data.panic.showReason}
              disabled={!data.panic.canPanicBunker}
              onClick={() => sendAction('action', { id: 'panic_show_reason' })}
            >
              Show reason
            </Button>
          </ButtonGroup>

          <div className="swk-v-list">
            <div className="swk-item">
              <span className="swk-item__name">Min account age (min)</span>
              <div className="swk-row">
                <div style={{ width: 96 }}>
                  <Input size="small" value={minAccAge} onChange={setMinAccAge} />
                </div>
                <Button
                  size="small"
                  variant="primary"
                  disabled={!data.panic.canPanicBunker}
                  onClick={() => sendAction('setPanicAccountAge', { value: minAccAge })}
                >
                  {tr(lang, 'adminApply')}
                </Button>
              </div>
            </div>
            <div className="swk-item">
              <span className="swk-item__name">Min overall playtime (min)</span>
              <div className="swk-row">
                <div style={{ width: 96 }}>
                  <Input size="small" value={minOverall} onChange={setMinOverall} />
                </div>
                <Button
                  size="small"
                  variant="primary"
                  disabled={!data.panic.canPanicBunker}
                  onClick={() => sendAction('setPanicOverallMinutes', { value: minOverall })}
                >
                  {tr(lang, 'adminApply')}
                </Button>
              </div>
            </div>
          </div>
        </div>
      ),
    },
    {
      id: 'players',
      label: tr(lang, 'adminTabsPlayers'),
      icon: 'person',
      badge: data.playerCount,
      content: (
        <div className="swk-stack">
          <div className="swk-row swk-row--wrap swk-row--between">
            <Search
              value={playerQuery}
              placeholder={tr(lang, 'searchPlaceholder')}
              onChange={setPlayerQuery}
              className="swk-grow"
            />
            <div className="swk-row">
              <Badge variant="primary">
                {tr(lang, 'adminPlayersCount')}: {data.playerCount}
              </Badge>
              <Checkbox
                label={tr(lang, 'adminAntagOverlay')}
                checked={data.overlayEnabled}
                onChange={(checked) => sendAction('toggleOverlay', { enabled: checked })}
              />
              <Checkbox
                label={tr(lang, 'adminShowDisconnected')}
                checked={data.showDisconnected}
                onChange={(checked) => sendAction('toggleDisconnected', { enabled: checked })}
              />
            </div>
          </div>

          {filteredPlayers.length === 0 ? (
            <Placeholder title={tr(lang, 'empty')} />
          ) : (
            <Table columns={playerColumns} rows={filteredPlayers} compact striped hover />
          )}
        </div>
      ),
    },
    {
      id: 'objects',
      label: tr(lang, 'adminTabsObjects'),
      icon: 'layers',
      content: (
        <div className="swk-stack">
          <div className="swk-row swk-row--wrap">
            <div style={{ width: 150 }}>
              <Select
                size="small"
                value={data.objectType}
                options={[
                  { value: 'grids', label: 'Grids' },
                  { value: 'maps', label: 'Maps' },
                  { value: 'stations', label: 'Stations' },
                ]}
                onChange={(val) => sendAction('refreshObjects', { objectType: val })}
              />
            </div>
            <Search
              value={objectQuery}
              placeholder={tr(lang, 'searchPlaceholder')}
              onChange={setObjectQuery}
              className="swk-grow"
            />
            <Button
              size="small"
              variant="secondary"
              icon="refresh"
              onClick={() => sendAction('refreshObjects', { objectType: data.objectType })}
            >
              {tr(lang, 'adminRefresh')}
            </Button>
          </div>

          {filteredObjects.length === 0 ? (
            <Placeholder title={tr(lang, 'empty')} />
          ) : (
            <Table columns={objectColumns} rows={filteredObjects} compact striped hover />
          )}
        </div>
      ),
    },
  ];

  return (
    <Tab
      className="swk-admin-tabs"
      variant="underline"
      align="left"
      items={tabItems}
      activeId={activeTab}
      onChange={(id) => {
        setActiveTab(id);
        setArmedAction(null);
        if (id === 'objects') {
          sendAction('refreshObjects', { objectType: data.objectType });
        }
      }}
    />
  );
}
