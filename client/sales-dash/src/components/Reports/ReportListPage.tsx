import React, { useState, useEffect, useCallback, useMemo } from 'react';
import { 
  Title, 
  Button, 
  Group, 
  Text, 
  SegmentedControl, 
  TextInput, 
  Card, 
  Badge, 
  ActionIcon,
  Tooltip,
  Stack,
  Center,
  Loader
} from '@mantine/core';
import { 
  IconPlus, 
  IconSearch, 
  IconUsers, 
  IconLock, 
  IconPlayerPlay, 
  IconEdit, 
  IconTrash,
  IconCopy
} from '@tabler/icons-react';
import { useResponsive } from '../../hooks/useResponsive';
import Menu from '../Menu';
import { getReportFilters, deleteReportFilter, createReportFilter, ReportFilter } from '../../services/reportFilterService';
import StandardModal from '../../shared/StandardModal';
import { notifications } from '@mantine/notifications';

const ReportListPage: React.FC = () => {
  const { isMobile } = useResponsive();
  const [reports, setReports] = useState<ReportFilter[]>([]);
  const [loading, setLoading] = useState(true);
  const [search, setSearch] = useState('');
  const [scopeFilter, setScopeFilter] = useState('all');
  const [deleteConfirm, setDeleteConfirm] = useState<string | null>(null);
  const [currentUserRole, setCurrentUserRole] = useState<string>('');
  const [currentUserId, setCurrentUserId] = useState<string>('');
  const [currentUserEmail, setCurrentUserEmail] = useState<string>('');

  const fetchReports = useCallback(async () => {
    try {
      setLoading(true);
      const data = await getReportFilters();
      setReports(data);
    } catch (err: any) {
      notifications.show({
        title: 'Erro',
        message: err.message || 'Falha ao carregar relatórios',
        color: 'red'
      });
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    fetchReports();
    const user = JSON.parse(localStorage.getItem('user') || '{}');
    setCurrentUserRole(user.role || '');
    setCurrentUserId(user.id || '');
    setCurrentUserEmail(user.email || '');
  }, [fetchReports]);

  const handleDelete = async (id: string) => {
    try {
      await deleteReportFilter(id);
      notifications.show({ title: 'Sucesso', message: 'Relatório excluído', color: 'green' });
      setDeleteConfirm(null);
      fetchReports();
    } catch (err: any) {
      notifications.show({ title: 'Erro', message: err.message || 'Falha ao excluir relatório', color: 'red' });
    }
  };
  
  const handleClone = async (report: ReportFilter) => {
    try {
      setLoading(true);
      const cloneRequest = {
        name: `Cópia de ${report.name}`,
        description: report.description,
        scope: report.scope,
        filterConfig: report.filterConfig || { matriculas: [], emails: [], groups: [], teams: [], stores: [], pvs: [], statuses: [] },
        outputColumns: report.outputColumns || [],
        groupByEmail: report.groupByEmail,
        groupByTeam: report.groupByTeam || false,
        groupByClassification: report.groupByClassification || false,
        hideUnassignedTeams: report.hideUnassignedTeams || false,
        orderByField: report.orderByField,
        orderByDirection: report.orderByDirection
      };
      
      const newReport = await createReportFilter(cloneRequest);
      notifications.show({ title: 'Sucesso', message: 'Relatório clonado', color: 'green' });
      window.location.hash = `#/reports/${newReport.filterId}/edit`;
    } catch (err: any) {
      notifications.show({ title: 'Erro', message: err.message || 'Falha ao clonar relatório', color: 'red' });
      setLoading(false);
    }
  };

  const isMasterSuperadmin = useMemo(() => {
    const email = currentUserEmail.trim().toLowerCase();
    return email === 'superadmin@salesapp.com' || email === 'superadmin@test.com';
  }, [currentUserEmail]);

  const isSuperadmin = currentUserRole === 'superadmin' || isMasterSuperadmin;

  const filteredReports = useMemo(() => {
    const searchLower = search.trim().toLowerCase();
    return reports.filter(r => {
      const matchesSearch = !searchLower ||
                           r.name.toLowerCase().includes(searchLower) || 
                           (r.description || '').toLowerCase().includes(searchLower);
      if (!matchesSearch) return false;

      if (scopeFilter === 'shared') return r.scope === 'shared';
      if (scopeFilter === 'mine') return r.userId === currentUserId || (isMasterSuperadmin && r.scope === 'private');
      return true;
    });
  }, [reports, search, scopeFilter, currentUserId, isMasterSuperadmin]);

  const sharedReports = filteredReports.filter(r => r.scope === 'shared');
  const myReports = filteredReports.filter(r => (r.userId === currentUserId || isMasterSuperadmin) && r.scope === 'private');

  const renderReportCard = (report: ReportFilter) => {
    const isOwner = report.userId === currentUserId;
    const canEditDelete = isSuperadmin && (isOwner || isMasterSuperadmin);

    return (
      <Card key={report.filterId} shadow="sm" padding={isMobile ? 'sm' : 'lg'} radius="md" withBorder mb="md">
        <Group justify="space-between" mb="xs" wrap="wrap" gap="xs">
          <Group gap="xs" wrap="wrap" style={{ flex: 1, minWidth: 0 }}>
            {report.scope === 'shared' ? <IconUsers size={20} color="gray" /> : <IconLock size={20} color="gray" />}
            <Text fw={500} size={isMobile ? 'md' : 'lg'} style={{ overflowWrap: 'anywhere' }}>{report.name}</Text>
            <Badge color={report.scope === 'shared' ? 'blue' : 'gray'}>
              {report.scope === 'shared' ? 'Compartilhado' : 'Privado'}
            </Badge>
            {isMasterSuperadmin && !isOwner && (
              <Badge color="violet" variant="outline">
                Outro Usuário
              </Badge>
            )}
          </Group>
          
          <Group gap="xs">
            <Tooltip label="Executar Relatório">
              <ActionIcon variant="light" color="green" size={isMobile ? 'lg' : 'md'} onClick={() => window.location.hash = `#/reports/${report.filterId}/results`}>
                <IconPlayerPlay size={18} />
              </ActionIcon>
            </Tooltip>
            <Tooltip label="Clonar Relatório">
              <ActionIcon variant="light" color="gray" size={isMobile ? 'lg' : 'md'} onClick={() => handleClone(report)}>
                <IconCopy size={18} />
              </ActionIcon>
            </Tooltip>
            {canEditDelete && (
              <>
                <Tooltip label="Editar Relatório">
                  <ActionIcon variant="light" color="blue" size={isMobile ? 'lg' : 'md'} onClick={() => window.location.hash = `#/reports/${report.filterId}/edit`}>
                    <IconEdit size={18} />
                  </ActionIcon>
                </Tooltip>
                <Tooltip label="Excluir Relatório">
                  <ActionIcon variant="light" color="red" size={isMobile ? 'lg' : 'md'} onClick={() => setDeleteConfirm(report.filterId)}>
                    <IconTrash size={18} />
                  </ActionIcon>
                </Tooltip>
              </>
            )}
          </Group>
        </Group>

        <Text size="sm" c="dimmed" lineClamp={1} mb="md">
          {report.description || 'Nenhuma descrição fornecida.'}
        </Text>

        <Group justify="space-between" mt="md">
          <Text size="xs" c="dimmed">
            Criado em {new Date(report.createdAt).toLocaleDateString()} · {(report.outputColumns || []).length} {(report.outputColumns || []).length === 1 ? 'coluna' : 'colunas'}
          </Text>
        </Group>
      </Card>
    );
  };

  return (
    <Menu>
      <div style={{ padding: isMobile ? '8px' : '20px', maxWidth: '1200px', margin: '0 auto' }}>
        <Group justify="space-between" align="flex-start" mb={isMobile ? 'md' : 'xl'} wrap="wrap" gap="sm">
          <div>
            <Title order={2} size="h2">Relatórios</Title>
            <Text c="dimmed">Configurações de filtros salvos para contratos</Text>
          </div>
          {isSuperadmin && (
            <Button leftSection={<IconPlus size={16} />} fullWidth={isMobile} onClick={() => window.location.hash = '#/reports/new'}>
              Novo Relatório
            </Button>
          )}
        </Group>

        <Stack gap="sm" mb={isMobile ? 'md' : 'xl'} style={isMobile ? undefined : { flexDirection: 'row', alignItems: 'center' }}>
          <TextInput
            placeholder="Buscar relatórios..."
            leftSection={<IconSearch size={16} />}
            value={search}
            onChange={(e) => setSearch(e.currentTarget.value)}
            style={{ flex: 1, width: isMobile ? '100%' : undefined }}
          />
          <SegmentedControl
            value={scopeFilter}
            onChange={setScopeFilter}
            fullWidth={isMobile}
            data={[
              { label: 'Todos', value: 'all' },
              { label: 'Compartilhados', value: 'shared' },
              { label: 'Meus', value: 'mine' },
            ]}
          />
        </Stack>

        {loading ? (
          <Center mt="xl"><Loader /></Center>
        ) : (
          <Stack gap="xl">
            {(scopeFilter === 'all' || scopeFilter === 'shared') && (
              <section>
                <Title order={4} mb="md">Relatórios Compartilhados</Title>
                {sharedReports.length === 0 ? (
                  <Text c="dimmed" fs="italic">Nenhum relatório compartilhado encontrado.</Text>
                ) : (
                  sharedReports.map(renderReportCard)
                )}
              </section>
            )}

            {(scopeFilter === 'all' || scopeFilter === 'mine') && (
              <section>
                <Title order={4} mb="md">Meus Relatórios Privados</Title>
                {myReports.length === 0 ? (
                  <Text c="dimmed" fs="italic">Nenhum relatório privado encontrado.</Text>
                ) : (
                  myReports.map(renderReportCard)
                )}
              </section>
            )}
          </Stack>
        )}

        <StandardModal
          isOpen={deleteConfirm !== null}
          onClose={() => setDeleteConfirm(null)}
          title="Confirmar Exclusão"
          size="md"
          footer={
            <>
              <Button variant="subtle" onClick={() => setDeleteConfirm(null)}>Cancelar</Button>
              <Button color="red" onClick={() => deleteConfirm && handleDelete(deleteConfirm)}>Excluir</Button>
            </>
          }
        >
          <Text>Tem certeza que deseja excluir este relatório? Esta ação não pode ser desfeita.</Text>
        </StandardModal>
      </div>
    </Menu>
  );
};

export default ReportListPage;
