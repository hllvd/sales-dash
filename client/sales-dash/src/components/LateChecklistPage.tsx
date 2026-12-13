import React, { useCallback, useEffect, useState } from 'react';
import {
  Alert, Anchor, Badge, Button, Group, Loader, Modal, MultiSelect, Paper, Select, Stack, Table, Tabs, Text,
  TextInput, Textarea, Title,
} from '@mantine/core';
import { useMediaQuery } from '@mantine/hooks';
import { notifications } from '@mantine/notifications';
import Menu from './Menu';
import Pagination from './Pagination';
import ContractStatusBadge from '../shared/ContractStatusBadge';
import { useCurrentUser } from '../contexts/CurrentUserContext';
import {
  CHANNEL_LABELS, ContactChannel, ContactResult, LATE_LEVEL_OPTIONS, LateChecklistItem, LateChecklistResponsible,
  LateChecklistStats, RESULT_LABELS, SITUATION_LABELS, formatDaysLate, lateChecklistService,
} from '../services/lateChecklistService';

const PAGE_SIZE_OPTIONS = [25, 50, 100];

const SITUATION_COLORS = { NoContact: 'gray', NoResponse: 'orange', Effective: 'green' } as const;
const OUTCOME_LABELS = { Open: 'Em aberto', Recovered: 'Recuperado', Lost: 'Perdido' } as const;

const formatDateTime = (iso: string) => new Date(iso).toLocaleString('pt-BR');

const formatLastYearSummary = (count: number, months: number) =>
  `Atrasou ${count} ${count === 1 ? 'vez' : 'vezes'} no último ano (${months} ${months === 1 ? 'mês' : 'meses'})`;

const StatsPanel: React.FC<{ stats: LateChecklistStats }> = ({ stats }) => (
  <Table striped withTableBorder data-testid="late-stats">
    <Table.Thead>
      <Table.Tr>
        <Table.Th>Consultor</Table.Th>
        <Table.Th>Atrasados</Table.Th>
        <Table.Th>Contatados</Table.Th>
        <Table.Th>Efetuados</Table.Th>
        <Table.Th>Não responderam</Table.Th>
        <Table.Th>Sem contato</Table.Th>
        <Table.Th>Recuperados</Table.Th>
      </Table.Tr>
    </Table.Thead>
    <Table.Tbody>
      {[...stats.rows, stats.total].map((row, idx, all) => (
        <Table.Tr key={row.userId ?? `${row.name}-${idx}`} fw={idx === all.length - 1 ? 700 : undefined}>
          <Table.Td>{row.name}</Table.Td>
          <Table.Td>{row.late}</Table.Td>
          <Table.Td>{row.contacted} ({row.contactedPct}%)</Table.Td>
          <Table.Td>{row.effective} ({row.effectivePct}% dos contatados)</Table.Td>
          <Table.Td>{row.noResponse} ({row.noResponsePct}% dos contatados)</Table.Td>
          <Table.Td>{row.noContact}</Table.Td>
          <Table.Td>{row.recovered} ({row.recoveredPct}%)</Table.Td>
        </Table.Tr>
      ))}
    </Table.Tbody>
  </Table>
);

interface ContactModalProps {
  item: LateChecklistItem | null;
  isManager: boolean;
  onClose: () => void;
  onSaved: (item: LateChecklistItem) => void;
  onOpenAssign: (item: LateChecklistItem) => void;
}

const ContactModal: React.FC<ContactModalProps> = ({ item, isManager, onClose, onSaved, onOpenAssign }) => {
  const [result, setResult] = useState<string | null>('Effective');
  const [channel, setChannel] = useState<string | null>('WhatsApp');
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    setResult('Effective');
    setChannel('WhatsApp');
    setNotes('');
  }, [item?.id]);

  const save = async () => {
    if (!item || !result || !channel) return;
    setSaving(true);
    try {
      const updated = await lateChecklistService.addAttempt(item.id, {
        result: result as ContactResult,
        channel: channel as ContactChannel,
        notes: notes.trim() || undefined,
      });
      notifications.show({ color: 'green', message: 'Contato registrado.' });
      setNotes('');
      onSaved(updated);
    } catch (e) {
      notifications.show({ color: 'red', message: (e as Error).message });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal opened={!!item} onClose={onClose} title={item ? `Contatos — contrato ${item.contractNumber}` : ''} size="lg">
      {item && (
        <Stack>
          <Paper withBorder p="sm" radius="sm" data-testid="contract-detail-summary">
            <Stack gap={6}>
              <Group justify="space-between" wrap="wrap">
                <Group gap="xs">
                  <ContractStatusBadge status={item.lateLevel} />
                  <Text size="sm" c="dimmed">{formatDaysLate(item.daysLate)}</Text>
                </Group>
                <Badge color={SITUATION_COLORS[item.situation]}>{SITUATION_LABELS[item.situation]}</Badge>
              </Group>
              <Text size="sm"><strong>Cliente:</strong> {item.customerName || '—'}</Text>
              <Text size="sm"><strong>Vendedor:</strong> {item.sellerName || '—'}</Text>
              <Text size="sm"><strong>Responsáveis:</strong> {item.responsibles.map((r) => r.name).join(', ') || '—'}</Text>
              <Text size="sm" fw={500} c="red.7">{formatLastYearSummary(item.lateCountLastYear, item.lateMonthsLastYear)}</Text>
              {isManager && item.outcome === 'Open' && (
                <Group justify="flex-end">
                  <Button size="xs" variant="light" onClick={() => onOpenAssign(item)}>Gerenciar responsáveis</Button>
                </Group>
              )}
            </Stack>
          </Paper>

          {item.outcome === 'Open' && (
            <Stack gap="xs" data-testid="attempt-form">
              <Group grow>
                <Select
                  label="Resultado"
                  data={Object.entries(RESULT_LABELS).map(([value, label]) => ({ value, label }))}
                  value={result}
                  onChange={setResult}
                  allowDeselect={false}
                />
                <Select
                  label="Canal"
                  data={Object.entries(CHANNEL_LABELS).map(([value, label]) => ({ value, label }))}
                  value={channel}
                  onChange={setChannel}
                  allowDeselect={false}
                />
              </Group>
              <Textarea label="Observação" value={notes} onChange={(e) => setNotes(e.currentTarget.value)} maxLength={1000} autosize minRows={2} />
              <Group justify="flex-end">
                <Button onClick={save} loading={saving} disabled={!result || !channel}>Registrar contato</Button>
              </Group>
            </Stack>
          )}
          <Title order={5}>Histórico de contatos</Title>
          {item.attempts.length === 0 ? (
            <Text size="sm" c="dimmed">Nenhum contato registrado.</Text>
          ) : (
            <Table withTableBorder>
              <Table.Thead>
                <Table.Tr>
                  <Table.Th>Data/hora</Table.Th><Table.Th>Quem</Table.Th><Table.Th>Resultado</Table.Th>
                  <Table.Th>Canal</Table.Th><Table.Th>Observação</Table.Th>
                </Table.Tr>
              </Table.Thead>
              <Table.Tbody>
                {item.attempts.map((a) => (
                  <Table.Tr key={a.id}>
                    <Table.Td>{formatDateTime(a.attemptedAt)}</Table.Td>
                    <Table.Td>{a.userName}</Table.Td>
                    <Table.Td>{RESULT_LABELS[a.result]}</Table.Td>
                    <Table.Td>{CHANNEL_LABELS[a.channel]}</Table.Td>
                    <Table.Td>{a.notes || '—'}</Table.Td>
                  </Table.Tr>
                ))}
              </Table.Tbody>
            </Table>
          )}
        </Stack>
      )}
    </Modal>
  );
};

interface AssignModalProps {
  item: LateChecklistItem | null;
  options: LateChecklistResponsible[];
  onClose: () => void;
  onSaved: (item: LateChecklistItem) => void;
}

const AssignModal: React.FC<AssignModalProps> = ({ item, options, onClose, onSaved }) => {
  const [selected, setSelected] = useState<string[]>([]);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    setSelected(item ? item.responsibles.map((r) => r.userId) : []);
  }, [item]);

  const save = async () => {
    if (!item) return;
    setSaving(true);
    try {
      onSaved(await lateChecklistService.setAssignments(item.id, selected));
      notifications.show({ color: 'green', message: 'Responsáveis atualizados.' });
    } catch (e) {
      notifications.show({ color: 'red', message: (e as Error).message });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal opened={!!item} onClose={onClose} title={item ? `Responsáveis — contrato ${item.contractNumber}` : ''}>
      <Stack>
        <MultiSelect
          label="Responsáveis pelo checklist"
          data={options.map((o) => ({ value: o.userId, label: o.name }))}
          value={selected}
          onChange={setSelected}
          searchable
          clearable
        />
        <Group justify="flex-end">
          <Button onClick={save} loading={saving}>Salvar</Button>
        </Group>
      </Stack>
    </Modal>
  );
};

const LateChecklistPage: React.FC = () => {
  const { currentUser } = useCurrentUser();
  const role = (currentUser?.role || '').toLowerCase();
  const isManager = role === 'admin' || role === 'superadmin';
  const isMobile = useMediaQuery('(max-width: 48em)', false);

  const [items, setItems] = useState<LateChecklistItem[]>([]);
  const [total, setTotal] = useState(0);
  const [stats, setStats] = useState<LateChecklistStats | null>(null);
  const [assignable, setAssignable] = useState<LateChecklistResponsible[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(25);
  const [level, setLevel] = useState<string | null>(null);
  const [situation, setSituation] = useState<string | null>(null);
  const [outcome, setOutcome] = useState<string | null>('Open');
  const [userId, setUserId] = useState<string | null>(null);
  const [search, setSearch] = useState('');
  const [contactItem, setContactItem] = useState<LateChecklistItem | null>(null);
  const [assignItem, setAssignItem] = useState<LateChecklistItem | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const data = await lateChecklistService.getItems({
        page, pageSize,
        level: level ?? undefined,
        situation: situation ?? undefined,
        outcome: outcome ?? 'All',
        userId: userId ?? undefined,
        search: search.trim() || undefined,
      });
      setItems(data.items);
      setTotal(data.totalCount);
      if (isManager) setStats(await lateChecklistService.getStats());
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setLoading(false);
    }
  }, [page, pageSize, level, situation, outcome, userId, search, isManager]);

  useEffect(() => {
    const handle = setTimeout(load, 300);
    return () => clearTimeout(handle);
  }, [load]);

  useEffect(() => {
    if (!isManager) return;
    lateChecklistService.getAssignableUsers().then(setAssignable).catch(() => setAssignable([]));
  }, [isManager]);

  const replaceItem = (updated: LateChecklistItem) => {
    setItems((prev) => prev.map((i) => (i.id === updated.id ? updated : i)));
    setContactItem((cur) => (cur && cur.id === updated.id ? updated : cur));
    setAssignItem(null);
    if (isManager) lateChecklistService.getStats().then(setStats).catch(() => undefined);
  };

  const resetPage = <T,>(setter: (v: T) => void) => (v: T) => { setter(v); setPage(1); };

  const checklistContent = (
    <>
      <Group mb="md" align="flex-end">
        <TextInput label="Buscar" placeholder="Contrato ou cliente" value={search} onChange={(e) => resetPage(setSearch)(e.currentTarget.value)} />
        <Select label="Estado" data={LATE_LEVEL_OPTIONS} value={level} onChange={resetPage(setLevel)} clearable placeholder="Todos" />
        <Select
          label="Situação"
          data={Object.entries(SITUATION_LABELS).map(([k, v]) => ({ value: k, label: v }))}
          value={situation} onChange={resetPage(setSituation)} clearable placeholder="Todas"
        />
        <Select
          label="Ciclo"
          data={[{ value: 'Open', label: 'Em aberto' }, { value: 'Recovered', label: 'Recuperados' }, { value: 'Lost', label: 'Perdidos' }]}
          value={outcome} onChange={resetPage(setOutcome)} clearable placeholder="Todos"
        />
        {isManager && (
          <Select
            label="Consultor" searchable clearable placeholder="Todos"
            data={assignable.map((u) => ({ value: u.userId, label: u.name }))}
            value={userId} onChange={resetPage(setUserId)}
          />
        )}
      </Group>

      {error && <Alert color="red" mb="md">{error}</Alert>}
      {loading && <Loader size="sm" />}

      <Table striped withTableBorder data-testid="late-items">
        <Table.Thead>
          <Table.Tr>
            <Table.Th>Contrato</Table.Th>
            <Table.Th>Cliente</Table.Th>
            {!isMobile && <Table.Th>Vendedor</Table.Th>}
            <Table.Th>Estado</Table.Th>
            <Table.Th>Atraso</Table.Th>
            {!isMobile && <Table.Th>Situação</Table.Th>}
            {!isMobile && <Table.Th>Responsáveis</Table.Th>}
            {!isMobile && <Table.Th>Ações</Table.Th>}
          </Table.Tr>
        </Table.Thead>
        <Table.Tbody>
          {items.map((item) => (
            <Table.Tr key={item.id}>
              <Table.Td>
                <Anchor component="button" type="button" size="sm" fw={500} onClick={() => setContactItem(item)}>
                  {item.contractNumber}
                </Anchor>
              </Table.Td>
              <Table.Td>
                <Anchor component="button" type="button" size="sm" c="inherit" onClick={() => setContactItem(item)}>
                  {item.customerName || '—'}
                </Anchor>
              </Table.Td>
              {!isMobile && <Table.Td>{item.sellerName || '—'}</Table.Td>}
              <Table.Td><ContractStatusBadge status={item.lateLevel} /></Table.Td>
              <Table.Td>
                {item.outcome === 'Open' ? formatDaysLate(item.daysLate) : OUTCOME_LABELS[item.outcome]}
              </Table.Td>
              {!isMobile && (
                <Table.Td>
                  <Badge color={SITUATION_COLORS[item.situation]}>{SITUATION_LABELS[item.situation]}</Badge>
                  {item.attempts.length > 0 && <Text size="xs" c="dimmed">{item.attempts.length} tentativa(s)</Text>}
                </Table.Td>
              )}
              {!isMobile && <Table.Td>{item.responsibles.map((r) => r.name).join(', ') || '—'}</Table.Td>}
              {!isMobile && (
                <Table.Td>
                  <Group gap="xs" wrap="nowrap">
                    <Button size="xs" onClick={() => setContactItem(item)}>Contatos</Button>
                    {isManager && item.outcome === 'Open' && (
                      <Button size="xs" variant="default" onClick={() => setAssignItem(item)}>Responsáveis</Button>
                    )}
                  </Group>
                </Table.Td>
              )}
            </Table.Tr>
          ))}
          {!loading && items.length === 0 && (
            <Table.Tr><Table.Td colSpan={isMobile ? 4 : 8}><Text c="dimmed" ta="center">Nenhum contrato encontrado.</Text></Table.Td></Table.Tr>
          )}
        </Table.Tbody>
      </Table>

      <Pagination
        currentPage={page}
        totalPages={Math.max(1, Math.ceil(total / pageSize))}
        pageSize={pageSize}
        totalItems={total}
        onPageChange={setPage}
        onPageSizeChange={(s) => { setPageSize(s); setPage(1); }}
        pageSizeOptions={PAGE_SIZE_OPTIONS}
      />
    </>
  );

  return (
    <Menu>
      <div style={{ padding: 16 }}>
        <Title order={2} mb="md">Checklist de Atrasados</Title>

        {isManager ? (
          <Tabs defaultValue="items">
            <Tabs.List mb="md">
              <Tabs.Tab value="items">Lista de Itens</Tabs.Tab>
              <Tabs.Tab value="summary">Resumo</Tabs.Tab>
            </Tabs.List>

            <Tabs.Panel value="items">{checklistContent}</Tabs.Panel>
            <Tabs.Panel value="summary">
              {stats ? (
                <Stack gap="xs">
                  <Title order={4}>Resumo por consultor (mês atual)</Title>
                  <StatsPanel stats={stats} />
                </Stack>
              ) : (
                <Loader size="sm" />
              )}
            </Tabs.Panel>
          </Tabs>
        ) : (
          checklistContent
        )}
      </div>

      <ContactModal
        item={contactItem}
        isManager={isManager}
        onClose={() => setContactItem(null)}
        onSaved={replaceItem}
        onOpenAssign={(it) => setAssignItem(it)}
      />
      <AssignModal item={assignItem} options={assignable} onClose={() => setAssignItem(null)} onSaved={replaceItem} />
    </Menu>
  );
};

export default LateChecklistPage;
