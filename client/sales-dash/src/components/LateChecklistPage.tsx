import React, { useCallback, useEffect, useState } from 'react';
import {
  Alert, Anchor, Badge, Button, Group, Loader, Modal, MultiSelect, Paper, Radio, Select, SimpleGrid, Stack, Table, Tabs, Text,
  TextInput, Textarea, Title,
} from '@mantine/core';
import { notifications } from '@mantine/notifications';
import Menu from './Menu';
import Pagination from './Pagination';
import ContractStatusBadge from '../shared/ContractStatusBadge';
import MobileFilterPanel from '../shared/MobileFilterPanel';
import { useResponsive } from '../hooks/useResponsive';
import { useCurrentUser } from '../contexts/CurrentUserContext';
import {
  CHANNEL_LABELS, ContactChannel, ContactResult, LATE_LEVEL_OPTIONS, LateChecklistItem, LateChecklistResponsible,
  LateChecklistStats, RESULT_LABELS, SITUATION_LABELS, formatDaysLate, lateChecklistService,
} from '../services/lateChecklistService';

const PAGE_SIZE_OPTIONS = [25, 50, 100];

const SITUATION_COLORS = { NoContact: 'gray', NoResponse: 'orange', Effective: 'green' } as const;
const OUTCOME_LABELS = { Open: 'Em aberto', Recovered: 'Recuperado', Lost: 'Perdido' } as const;

const formatDateTime = (iso: string) => new Date(iso).toLocaleString('pt-BR');
const formatDateOnly = (iso?: string | null) => (iso ? new Date(iso).toLocaleDateString('pt-BR') : '—');
const formatCurrency = (val?: number | null) =>
  val != null ? val.toLocaleString('pt-BR', { style: 'currency', currency: 'BRL' }) : '—';

const formatLastYearSummary = (count: number, months: number) =>
  `Atrasou ${count} ${count === 1 ? 'vez' : 'vezes'} no último ano (${months} ${months === 1 ? 'mês' : 'meses'})`;

const StatsPanel: React.FC<{ stats: LateChecklistStats }> = ({ stats }) => (
  <Table.ScrollContainer minWidth={680}>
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
  </Table.ScrollContainer>
);

interface ContactModalProps {
  item: LateChecklistItem | null;
  isManager: boolean;
  onClose: () => void;
  onSaved: (item: LateChecklistItem) => void;
  onOpenAssign: (item: LateChecklistItem) => void;
}

const LAST_CHANNEL_KEY = 'late_checklist_last_channel';

function readStoredOption<T extends string>(key: string, valid: readonly T[], fallback: T): T {
  try {
    const raw = localStorage.getItem(key);
    return raw && (valid as readonly string[]).includes(raw) ? (raw as T) : fallback;
  } catch {
    return fallback;
  }
}

function writeStoredOption(key: string, value: string): void {
  try {
    localStorage.setItem(key, value);
  } catch {
    // Ignore storage quota / privacy mode errors
  }
}

const ContactModal: React.FC<ContactModalProps> = ({ item, isManager, onClose, onSaved, onOpenAssign }) => {
  const { isMobile } = useResponsive();
  const [result, setResult] = useState<ContactResult | ''>('');
  const [channel, setChannel] = useState<ContactChannel>(() =>
    readStoredOption(LAST_CHANNEL_KEY, ['WhatsApp', 'Call', 'Email'] as const, 'WhatsApp')
  );
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    setResult('');
    setNotes('');
  }, [item?.id]);

  const handleResultChange = (value: string) => {
    setResult(value as ContactResult);
  };

  const handleChannelChange = (value: string) => {
    const next = value as ContactChannel;
    setChannel(next);
    writeStoredOption(LAST_CHANNEL_KEY, next);
  };

  const save = async () => {
    if (!item || !result) return;
    setSaving(true);
    try {
      const updated = await lateChecklistService.addAttempt(item.id, {
        result,
        channel,
        notes: notes.trim() || undefined,
      });
      notifications.show({ color: 'green', message: 'Contato registrado.' });
      setResult('');
      setNotes('');
      onSaved(updated);
    } catch (e) {
      notifications.show({ color: 'red', message: (e as Error).message });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal
      opened={!!item}
      onClose={onClose}
      fullScreen={isMobile}
      title={item ? <Text span fw={700} style={{ color: '#1c1c1e' }}>{`Contatos — contrato ${item.contractNumber}`}</Text> : ''}
      size="lg"
    >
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
              {item.customerDocument && <Text size="sm"><strong>CPF / CNPJ:</strong> {item.customerDocument}</Text>}
              {item.customerPhone && (
                <Text size="sm">
                  <strong>Telefone:</strong>{' '}
                  <Anchor href={`tel:${item.customerPhone.replace(/\D/g, '')}`}>{item.customerPhone}</Anchor>
                </Text>
              )}
              {item.customerEmail && (
                <Text size="sm">
                  <strong>E-mail:</strong>{' '}
                  <Anchor href={`mailto:${item.customerEmail}`}>{item.customerEmail}</Anchor>
                </Text>
              )}
              {(item.customerCity || item.customerState) && (
                <Text size="sm">
                  <strong>Cidade / Estado:</strong> {[item.customerCity, item.customerState].filter(Boolean).join(' - ')}
                </Text>
              )}
              {(item.paidInstallments != null || item.installmentAmount != null || item.nextDueDate || item.lastPaymentDate) && (
                <Group gap="md" wrap="wrap">
                  {item.paidInstallments != null && <Text size="sm"><strong>Parcelas pagas:</strong> {item.paidInstallments}</Text>}
                  {item.installmentAmount != null && <Text size="sm"><strong>Valor parcela:</strong> {formatCurrency(item.installmentAmount)}</Text>}
                  {item.nextDueDate && <Text size="sm"><strong>Próx. vencimento:</strong> {formatDateOnly(item.nextDueDate)}</Text>}
                  {item.lastPaymentDate && <Text size="sm"><strong>Últ. pagamento:</strong> {formatDateOnly(item.lastPaymentDate)}</Text>}
                </Group>
              )}
              <Text size="sm"><strong>Vendedor:</strong> {item.sellerName || '—'}</Text>
              <Text size="sm"><strong>Responsáveis:</strong> {item.responsibles.map((r) => r.name).join(', ') || '—'}</Text>
              <Text size="sm" fw={500} c="red.7">{formatLastYearSummary(item.lateCountLastYear, item.lateMonthsLastYear)}</Text>
              {isManager && item.outcome === 'Open' && (
                <Group justify="flex-end">
                  <Button size="sm" variant="light" fullWidth={isMobile} onClick={() => onOpenAssign(item)}>Gerenciar responsáveis</Button>
                </Group>
              )}
            </Stack>
          </Paper>

          {item.outcome === 'Open' && (
            <Paper withBorder p="sm" radius="sm" data-testid="attempt-form">
              <Stack gap="sm">
                <Radio.Group label="Resultado" withAsterisk value={result} onChange={handleResultChange}>
                  <Group mt={6} gap="lg" wrap="wrap">
                    {Object.entries(RESULT_LABELS).map(([value, label]) => (
                      <Radio key={value} value={value} label={label} />
                    ))}
                  </Group>
                </Radio.Group>
                <Radio.Group label="Canal" value={channel} onChange={handleChannelChange}>
                  <Group mt={6} gap="lg" wrap="wrap">
                    {Object.entries(CHANNEL_LABELS).map(([value, label]) => (
                      <Radio key={value} value={value} label={label} />
                    ))}
                  </Group>
                </Radio.Group>
                <Textarea label="Observação" value={notes} onChange={(e) => setNotes(e.currentTarget.value)} maxLength={1000} autosize minRows={2} />
                <Group justify="flex-end">
                  <Button onClick={save} loading={saving} disabled={!result} fullWidth={isMobile}>Registrar contato</Button>
                </Group>
              </Stack>
            </Paper>
          )}
          <Title order={5} style={{ color: '#1c1c1e' }}>Histórico de contatos</Title>
          {item.attempts.length === 0 ? (
            <Text size="sm" c="dimmed">Nenhum contato registrado.</Text>
          ) : isMobile ? (
            <Stack gap="xs">
              {item.attempts.map((a) => (
                <Paper key={a.id} withBorder p="xs" radius="sm">
                  <Group justify="space-between" wrap="wrap" gap={4}>
                    <Text size="xs" fw={600}>{a.userName}</Text>
                    <Text size="xs" c="dimmed">{formatDateTime(a.attemptedAt)}</Text>
                  </Group>
                  <Group gap="xs" mt={4} wrap="wrap">
                    <Badge size="xs" variant="light">{RESULT_LABELS[a.result]}</Badge>
                    <Badge size="xs" variant="outline">{CHANNEL_LABELS[a.channel]}</Badge>
                  </Group>
                  {a.notes && <Text size="sm" mt={4}>{a.notes}</Text>}
                </Paper>
              ))}
            </Stack>
          ) : (
            <Table.ScrollContainer minWidth={480}>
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
            </Table.ScrollContainer>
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
  const { isMobile } = useResponsive();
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
    <Modal
      opened={!!item}
      onClose={onClose}
      fullScreen={isMobile}
      title={item ? <Text span fw={700} style={{ color: '#1c1c1e' }}>{`Responsáveis — contrato ${item.contractNumber}`}</Text> : ''}
    >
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
          <Button onClick={save} loading={saving} fullWidth={isMobile}>Salvar</Button>
        </Group>
      </Stack>
    </Modal>
  );
};

const LateChecklistPage: React.FC = () => {
  const { currentUser } = useCurrentUser();
  const role = (currentUser?.role || '').toLowerCase();
  const isManager = role === 'admin' || role === 'superadmin';
  const { isMobile } = useResponsive();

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
  const [userLink, setUserLink] = useState<string>('assigned');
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
        outcome: 'Open',
        userLink,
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
  }, [page, pageSize, level, situation, userLink, userId, search, isManager]);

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

  const activeFilterCount =
    (search.trim() ? 1 : 0) +
    (level ? 1 : 0) +
    (situation ? 1 : 0) +
    (userLink !== 'assigned' ? 1 : 0) +
    (userId ? 1 : 0);

  const handleClearFilters = () => {
    setSearch('');
    setLevel(null);
    setSituation(null);
    setUserLink('assigned');
    setUserId(null);
    setPage(1);
  };

  const checklistContent = (
    <>
      <MobileFilterPanel activeCount={activeFilterCount} onClear={handleClearFilters}>
        <SimpleGrid cols={{ base: 1, sm: 2, md: isManager ? 5 : 4 }} spacing="sm" mb={isMobile ? 0 : 'md'}>
          <TextInput label="Buscar" placeholder="Contrato ou cliente" value={search} onChange={(e) => resetPage(setSearch)(e.currentTarget.value)} />
          <Select label="Estado" data={LATE_LEVEL_OPTIONS} value={level} onChange={resetPage(setLevel)} clearable placeholder="Todos" />
          <Select
            label="Situação"
            data={Object.entries(SITUATION_LABELS).map(([k, v]) => ({ value: k, label: v }))}
            value={situation} onChange={resetPage(setSituation)} clearable placeholder="Todas"
          />
          <Select
            label="Vínculo de Usuário"
            data={[
              { value: 'all', label: 'Todos' },
              { value: 'assigned', label: 'Vinculados' },
              { value: 'unassigned', label: 'Não Vinculados' },
            ]}
            value={userLink}
            onChange={(v) => resetPage(setUserLink)(v || 'assigned')}
            allowDeselect={false}
          />
          {isManager && (
            <Select
              label="Consultor" searchable clearable placeholder="Todos"
              data={assignable.map((u) => ({ value: u.userId, label: u.name }))}
              value={userId} onChange={resetPage(setUserId)}
            />
          )}
        </SimpleGrid>
      </MobileFilterPanel>

      {error && <Alert color="red" mb="md">{error}</Alert>}
      {loading && <Loader size="sm" />}

      {isMobile ? (
        <Stack gap="sm" data-testid="late-items">
          {items.map((item) => (
            <Paper
              key={item.id}
              withBorder
              radius="md"
              p="sm"
              shadow="xs"
              style={{ backgroundColor: '#ffffff', cursor: 'pointer' }}
              onClick={() => setContactItem(item)}
            >
              <Stack gap={6}>
                <Group justify="space-between" align="center" wrap="wrap" gap="xs">
                  <Anchor
                    component="button"
                    type="button"
                    size="sm"
                    fw={700}
                    onClick={(e) => { e.stopPropagation(); setContactItem(item); }}
                    style={{ minHeight: 32, display: 'inline-flex', alignItems: 'center' }}
                  >
                    {item.contractNumber}
                  </Anchor>
                  <ContractStatusBadge status={item.lateLevel} />
                </Group>
                <Text size="sm" fw={500} c="dark" style={{ overflowWrap: 'anywhere' }}>
                  {item.customerName || '—'}
                </Text>
                <Group justify="space-between" align="center" wrap="wrap" gap="xs">
                  <Text size="xs" c="red.7" fw={600}>
                    {item.outcome === 'Open' ? formatDaysLate(item.daysLate) : OUTCOME_LABELS[item.outcome]}
                  </Text>
                  <Badge color={SITUATION_COLORS[item.situation]} size="sm">
                    {SITUATION_LABELS[item.situation]}
                  </Badge>
                </Group>
                <Group gap="xs" mt={4}>
                  <Button
                    size="sm"
                    style={{ flex: 1, minHeight: 40 }}
                    onClick={(e) => { e.stopPropagation(); setContactItem(item); }}
                  >
                    Contatos {item.attempts.length > 0 ? `(${item.attempts.length})` : ''}
                  </Button>
                  {isManager && item.outcome === 'Open' && (
                    <Button
                      size="sm"
                      variant="default"
                      style={{ flex: 1, minHeight: 40 }}
                      onClick={(e) => { e.stopPropagation(); setAssignItem(item); }}
                    >
                      Responsáveis
                    </Button>
                  )}
                </Group>
              </Stack>
            </Paper>
          ))}
          {!loading && items.length === 0 && (
            <Paper withBorder radius="md" p="lg">
              <Text c="dimmed" ta="center">Nenhum contrato encontrado.</Text>
            </Paper>
          )}
        </Stack>
      ) : (
        <Table.ScrollContainer minWidth={720}>
          <Table striped withTableBorder data-testid="late-items">
            <Table.Thead>
              <Table.Tr>
                <Table.Th>Contrato</Table.Th>
                <Table.Th>Cliente</Table.Th>
                <Table.Th>Vendedor</Table.Th>
                <Table.Th>Estado</Table.Th>
                <Table.Th>Atraso</Table.Th>
                <Table.Th>Situação</Table.Th>
                <Table.Th>Responsáveis</Table.Th>
                <Table.Th>Ações</Table.Th>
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
                  <Table.Td>{item.sellerName || '—'}</Table.Td>
                  <Table.Td><ContractStatusBadge status={item.lateLevel} /></Table.Td>
                  <Table.Td>
                    {item.outcome === 'Open' ? formatDaysLate(item.daysLate) : OUTCOME_LABELS[item.outcome]}
                  </Table.Td>
                  <Table.Td>
                    <Badge color={SITUATION_COLORS[item.situation]}>{SITUATION_LABELS[item.situation]}</Badge>
                    {item.attempts.length > 0 && <Text size="xs" c="dimmed">{item.attempts.length} tentativa(s)</Text>}
                  </Table.Td>
                  <Table.Td>{item.responsibles.map((r) => r.name).join(', ') || '—'}</Table.Td>
                  <Table.Td>
                    <Group gap="xs" wrap="nowrap">
                      <Button size="xs" onClick={() => setContactItem(item)}>Contatos</Button>
                      {isManager && item.outcome === 'Open' && (
                        <Button size="xs" variant="default" onClick={() => setAssignItem(item)}>Responsáveis</Button>
                      )}
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
              {!loading && items.length === 0 && (
                <Table.Tr><Table.Td colSpan={8}><Text c="dimmed" ta="center">Nenhum contrato encontrado.</Text></Table.Td></Table.Tr>
              )}
            </Table.Tbody>
          </Table>
        </Table.ScrollContainer>
      )}

      <div style={{ marginTop: 12 }}>
        <Pagination
          currentPage={page}
          totalPages={Math.max(1, Math.ceil(total / pageSize))}
          pageSize={pageSize}
          totalItems={total}
          onPageChange={setPage}
          onPageSizeChange={(s) => { setPageSize(s); setPage(1); }}
          pageSizeOptions={PAGE_SIZE_OPTIONS}
          showBottomControls={false}
        />
      </div>
    </>
  );

  return (
    <Menu>
      <div style={{ padding: isMobile ? 8 : 16 }}>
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
