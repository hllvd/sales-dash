import React, { useState, useEffect, useCallback, useRef } from 'react';
import { Title, Button, Table, ActionIcon, Group, Text, MultiSelect, Checkbox, Switch, Divider, Stack, Paper, SimpleGrid } from '@mantine/core';
import { IconEdit, IconTrash, IconPlus, IconUpload, IconSettings } from '@tabler/icons-react';
import './ContractsPage.css';
import Menu from './Menu';
import { useResponsive } from '../hooks/useResponsive';
import MobileFilterPanel from '../shared/MobileFilterPanel';
import ContractForm from './ContractForm';
import BulkImportModal from './BulkImportModal';
import StandardModal from '../shared/StandardModal';
import AggregationSummary from '../shared/AggregationSummary';
import HistoricProduction from '../shared/HistoricProduction';
import Pagination from './Pagination';
import ContractStatusBadge, { CONTRACT_STATUS_OPTIONS } from '../shared/ContractStatusBadge';
import ExportButton from '../shared/ExportButton';
import ExportProgressIndicator from '../shared/ExportProgressIndicator';
import { apiService, Team } from '../services/apiService';
import { useContractsContext } from '../contexts/ContractsContext';
import { useReferenceData } from '../contexts/ReferenceDataContext';
import { useFeatureFlags } from '../contexts/FeatureFlagsContext';
import { FEATURE_FLAGS } from '../constants/featureFlags';
import { toast } from '../utils/toast';
import { normalizeName } from '../utils/normalization';
import {
  Contract,
  User,
  ContractAggregation,
  getContracts,
  deleteContract,
  getUsers,
  getGroups,
} from '../services/contractService';
import { Segment, SegmentLabels, getSegmentLabel } from '../types/Segment';

const SEGMENT_FILTER_OPTIONS = [
  { value: String(Segment.Lar), label: SegmentLabels[Segment.Lar] },
  { value: String(Segment.Motores), label: SegmentLabels[Segment.Motores] },
  { value: String(Segment.Servicos), label: SegmentLabels[Segment.Servicos] },
];

interface VisibleColumns {
  contractNumber: boolean;
  user: boolean;
  team: boolean;
  matricula: boolean;
  group: boolean;
  segment: boolean;
  customer: boolean;
  totalAmount: boolean;
  status: boolean;
  startDate: boolean;
  quota: boolean;
  lastUpdated: boolean;
}

const DEFAULT_COLUMNS: VisibleColumns = {
  contractNumber: true,
  user: true,
  team: false,
  matricula: true,
  group: true,
  segment: true,
  customer: true,
  totalAmount: true,
  status: true,
  startDate: true,
  quota: false,
  lastUpdated: false,
};

const MULTI_SELECT_STYLES = {
  input: { minHeight: '36px' },
  pill: { maxWidth: '100%' },
  pillLabel: { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' },
};

const ContractsPage: React.FC = () => {
  const { isMobile } = useResponsive();
  // Track latest API request to prevent race conditions
  const requestCountRef = useRef(0);

  // Get context for caching
  const { setContracts: setCachedContracts, setUsers: setCachedUsers, setGroups: setCachedGroups } = useContractsContext();
  const { fetchTeams, fetchContractFilterUsers } = useReferenceData();
  const { isFeatureEnabled } = useFeatureFlags();
  const canCreateContract = isFeatureEnabled(FEATURE_FLAGS.CREATE_CONTRACT);
  
  const [contracts, setContracts] = useState<Contract[]>([]);
  const [users, setUsers] = useState<User[]>([]);
  const [teams, setTeams] = useState<Team[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [showForm, setShowForm] = useState(false);
  const [editingContract, setEditingContract] = useState<Contract | null>(null);
  const [deleteConfirm, setDeleteConfirm] = useState<number | null>(null);
  const [showImportModal, setShowImportModal] = useState(false);
  const [aggregation, setAggregation] = useState<ContractAggregation | null>(null);
  const [totalCount, setTotalCount] = useState(0);

  // Export state
  const [exportJobId, setExportJobId] = useState<string | null>(null);
  const [isExporting, setIsExporting] = useState(false);
  const exportToken = localStorage.getItem('token') || '';

  // Filters
  const [isInitializing, setIsInitializing] = useState(true);
  const [filterUserIds, setFilterUserIds] = useState<string[]>([]); // stored as string[] for Mantine MultiSelect
  const [debouncedUserIds, setDebouncedUserIds] = useState<string[]>([]);
  const [filterStartDate, setFilterStartDate] = useState('');
  const [debouncedStartDate, setDebouncedStartDate] = useState('');
  const [filterEndDate, setFilterEndDate] = useState('');
  const [debouncedEndDate, setDebouncedEndDate] = useState('');
  const [filterContractNumber, setFilterContractNumber] = useState('');
  const [debouncedContractNumber, setDebouncedContractNumber] = useState('');
  const [filterShowUnassigned, setFilterShowUnassigned] = useState<string>('all');
  const [debouncedShowUnassigned, setDebouncedShowUnassigned] = useState<string>('all');
  const [filterMatriculas, setFilterMatriculas] = useState<string[]>([]);
  const [debouncedMatriculas, setDebouncedMatriculas] = useState<string[]>([]);
  const [matriculaSearch, setMatriculaSearch] = useState('');
  const [filterTeamIds, setFilterTeamIds] = useState<string[]>([]); // stored as string[] for Mantine MultiSelect
  const [debouncedTeamIds, setDebouncedTeamIds] = useState<string[]>([]);
  const [filterStatuses, setFilterStatuses] = useState<string[]>([]);
  const [debouncedStatuses, setDebouncedStatuses] = useState<string[]>([]);
  const [filterSegments, setFilterSegments] = useState<string[]>([]);
  const [debouncedSegments, setDebouncedSegments] = useState<string[]>([]);
  const [filterCustomerName, setFilterCustomerName] = useState('');
  const [debouncedCustomerName, setDebouncedCustomerName] = useState('');

  // Settings modal and retention preference state
  const [showSettingsModal, setShowSettingsModal] = useState(false);
  const [treatUnpaidAsAwaiting, setTreatUnpaidAsAwaiting] = useState(true);
  const [includeInactiveUsers, setIncludeInactiveUsers] = useState(true);
  const [visibleColumns, setVisibleColumns] = useState<VisibleColumns>(() => {
    const saved = localStorage.getItem('contracts_visibleColumns');
    if (saved) {
      try {
        const parsed = JSON.parse(saved);
        if (parsed && typeof parsed === 'object') {
          const sanitized = { ...DEFAULT_COLUMNS };
          (Object.keys(DEFAULT_COLUMNS) as Array<keyof VisibleColumns>).forEach((key) => {
            if (typeof parsed[key] === 'boolean') {
              sanitized[key] = parsed[key];
            }
          });
          return sanitized;
        }
      } catch (e) {
        console.error('Failed to parse visible columns state:', e);
      }
    }
    return DEFAULT_COLUMNS;
  });

  const handleColumnToggle = (columnKey: keyof VisibleColumns, value: boolean) => {
    const updated = { ...visibleColumns, [columnKey]: value };
    setVisibleColumns(updated);
    localStorage.setItem('contracts_visibleColumns', JSON.stringify(updated));
  };

  // Pagination state
  const [currentPage, setCurrentPage] = useState(1);
  const [pageSize, setPageSize] = useState(() => {
    const saved = localStorage.getItem('contracts_pageSize');
    return saved ? parseInt(saved) : 100;
  });

  const loadFilters = useCallback(async () => {
    try {
      const [groupsData, teamsData] = await Promise.all([
        getGroups(),
        fetchTeams(),
      ]);
      setTeams(teamsData);
      setCachedGroups(groupsData);

      // Lazy load users in background without blocking UI
      fetchContractFilterUsers().then(usersData => {
        setUsers(usersData);
      }).catch(err => {
        console.error('Failed to load filter candidate users in background:', err);
      });
    } catch (err: any) {
      console.error('Failed to load filter options:', err);
      toast.error(err.message || 'Falha ao carregar opções de filtro');
    }
  }, [setCachedUsers, setCachedGroups, fetchTeams, fetchContractFilterUsers]);

  const loadContracts = useCallback(async () => {
    // Local date validation: block api call if end date is before start date
    if (debouncedStartDate && debouncedEndDate && debouncedEndDate < debouncedStartDate) {
      setLoading(false);
      setContracts([]);
      setAggregation(null);
      setTotalCount(0);
      return;
    }

    setLoading(true);
    setError('');
    const requestId = ++requestCountRef.current;

    try {
      const { contracts: data, aggregation: aggData, totalCount: fetchedTotalCount } = await getContracts(
        undefined, // userId
        undefined, // groupId
        debouncedStartDate || undefined,
        debouncedEndDate || undefined,
        debouncedContractNumber.trim() || undefined,
        debouncedShowUnassigned === 'unassigned' ? true : debouncedShowUnassigned === 'assigned' ? false : undefined,
        debouncedMatriculas.length > 0 ? debouncedMatriculas : undefined,
        undefined, // userEmail
        debouncedTeamIds.length > 0 ? debouncedTeamIds.map(id => parseInt(id)) : undefined,
        debouncedUserIds.length > 0 ? debouncedUserIds : undefined,
        currentPage,
        pageSize,
        debouncedStatuses.length > 0 ? debouncedStatuses : undefined,
        undefined, // awaitingPayment
        treatUnpaidAsAwaiting,
        debouncedSegments.length > 0 ? debouncedSegments.map(s => parseInt(s, 10)) : undefined,
        debouncedCustomerName.trim() || undefined
      );
      if (requestId !== requestCountRef.current) return;
      setContracts(data);
      setAggregation(aggData || null);
      setTotalCount(fetchedTotalCount);
      // Cache contracts in context
      setCachedContracts(data);
    } catch (err: any) {
      if (requestId !== requestCountRef.current) return;
      const errorMessage = err.message || 'Falha ao carregar contratos';
      setError(errorMessage);
      toast.error(errorMessage);
    } finally {
      if (requestId === requestCountRef.current) {
        setLoading(false);
      }
    }
  }, [debouncedStartDate, debouncedEndDate, debouncedContractNumber, debouncedShowUnassigned, debouncedMatriculas, debouncedTeamIds, debouncedUserIds, debouncedStatuses, debouncedSegments, debouncedCustomerName, treatUnpaidAsAwaiting, currentPage, pageSize, setCachedContracts]);

  // Load saved filters from localStorage
  useEffect(() => {
    const savedStartDate = localStorage.getItem('contracts_filterStartDate');
    if (savedStartDate) {
      setFilterStartDate(savedStartDate);
      setDebouncedStartDate(savedStartDate);
    } else {
      const d = new Date();
      d.setMonth(d.getMonth() - 15);
      const defaultDate = d.toISOString().split('T')[0]; // "YYYY-MM-DD"
      setFilterStartDate(defaultDate);
      setDebouncedStartDate(defaultDate);
      localStorage.setItem('contracts_filterStartDate', defaultDate);
    }

    const savedEndDate = localStorage.getItem('contracts_filterEndDate');
    if (savedEndDate) {
      setFilterEndDate(savedEndDate);
      setDebouncedEndDate(savedEndDate);
    } else {
      const defaultEndDate = new Date().toISOString().split('T')[0]; // "YYYY-MM-DD"
      setFilterEndDate(defaultEndDate);
      setDebouncedEndDate(defaultEndDate);
      localStorage.setItem('contracts_filterEndDate', defaultEndDate);
    }

    apiService.getUserPreferences()
      .then(res => {
        if (res.success && res.data) {
          setTreatUnpaidAsAwaiting(res.data.treatUnpaidActiveAsAwaitingPayment);
          const inc = !!res.data.includeInactiveUsersInFilter;
          setIncludeInactiveUsers(inc);
          loadFilters();
        } else {
          loadFilters();
        }
      })
      .catch(err => {
        console.error('Failed to load user preferences:', err);
        loadFilters();
      });
    setIsInitializing(false);
  }, [loadFilters]);
  
  // Debounce all filters
  useEffect(() => {
    const timer = setTimeout(() => {
      setDebouncedUserIds(filterUserIds);
      setDebouncedStartDate(filterStartDate);
      setDebouncedEndDate(filterEndDate);
      setDebouncedContractNumber(filterContractNumber.trim());
      setDebouncedShowUnassigned(filterShowUnassigned);
      setDebouncedMatriculas(filterMatriculas);
      setDebouncedTeamIds(filterTeamIds);
      setDebouncedStatuses(filterStatuses);
      setDebouncedSegments(filterSegments);
      setDebouncedCustomerName(filterCustomerName.trim());
    }, 500); // 500ms debounce for all fields

    return () => clearTimeout(timer);
  }, [filterUserIds, filterStartDate, filterEndDate, filterContractNumber, filterShowUnassigned, filterMatriculas, filterTeamIds, filterStatuses, filterSegments, filterCustomerName]);

  useEffect(() => {
    if (isInitializing) return;
    loadContracts();
  }, [isInitializing, loadContracts]);

  // Reset to page 1 when filters change (using debounced values to avoid flickering)
  useEffect(() => {
    setCurrentPage(1);
  }, [debouncedUserIds, debouncedStartDate, debouncedEndDate, debouncedContractNumber, debouncedShowUnassigned, debouncedMatriculas, debouncedTeamIds, debouncedStatuses, debouncedSegments, debouncedCustomerName]);

  // Calculate pagination
  const totalPages = Math.ceil(totalCount / pageSize);
  const paginatedContracts = contracts;

  const handlePageSizeChange = (newSize: number) => {
    setPageSize(newSize);
    setCurrentPage(1);
    localStorage.setItem('contracts_pageSize', newSize.toString());
  };

  const handleCreateClick = () => {
    setEditingContract(null);
    setShowForm(true);
  };

  const handleEditClick = (contract: Contract) => {
    setEditingContract(contract);
    setShowForm(true);
  };

  const handleDeleteClick = (id: number) => {
    setDeleteConfirm(id);
  };

  const handleDeleteConfirm = async () => {
    if (deleteConfirm === null) return;

    try {
      await deleteContract(deleteConfirm);
      setDeleteConfirm(null);
      toast.success('Contrato excluído com sucesso');
      loadContracts();
    } catch (err: any) {
      const errorMessage = err.message || 'Falha ao excluir contrato';
      setError(errorMessage);
      toast.error(errorMessage);
      setDeleteConfirm(null);
    }
  };

  const handleFormSuccess = () => {
    loadContracts();
  };

  const formatCurrency = (amount: number): string => {
    return new Intl.NumberFormat('pt-BR', {
      style: 'currency',
      currency: 'BRL',
    }).format(amount);
  };

  const formatDate = (dateString: string | null): string => {
    if (!dateString) return '-';
    const date = new Date(dateString);
    return date.toLocaleDateString('pt-BR');
  };

  const renderLastUpdated = (dateString: string | null) => {
    if (!dateString) return '-';
    const date = new Date(dateString);
    if (isNaN(date.getTime())) return '-';

    const now = new Date();
    const diffMs = now.getTime() - date.getTime();
    const diffDays = Math.floor(diffMs / (1000 * 60 * 60 * 24));

    // Color indicator:
    // red: more than 1 month (> 30 days)
    // orange: more than 2 weeks (> 14 days and <= 30 days)
    // green: less than 2 weeks (<= 14 days)
    let dotColor = '#10b981'; // green
    if (diffDays > 30) {
      dotColor = '#ef4444'; // red
    } else if (diffDays > 14) {
      dotColor = '#f59e0b'; // orange
    }

    let relativeText = 'há instantes';
    if (diffDays > 365) {
      const years = Math.floor(diffDays / 365);
      relativeText = years === 1 ? 'há 1 ano' : `há ${years} anos`;
    } else if (diffDays >= 30) {
      const months = Math.floor(diffDays / 30);
      relativeText = months === 1 ? 'há 1 mês' : `há ${months} meses`;
    } else if (diffDays >= 7) {
      const weeks = Math.floor(diffDays / 7);
      relativeText = weeks === 1 ? 'há 1 semana' : `há ${weeks} semanas`;
    } else if (diffDays >= 1) {
      relativeText = diffDays === 1 ? 'há 1 dia' : `há ${diffDays} dias`;
    } else {
      const diffHours = Math.floor(diffMs / (1000 * 60 * 60));
      if (diffHours >= 1) {
        relativeText = diffHours === 1 ? 'há 1 hora' : `há ${diffHours} horas`;
      } else {
        const diffMins = Math.floor(diffMs / (1000 * 60));
        if (diffMins >= 1) {
          relativeText = diffMins === 1 ? 'há 1 min' : `há ${diffMins} min`;
        }
      }
    }

    const fullDateStr = date.toLocaleString('pt-BR');

    return (
      <span
        title={fullDateStr}
        style={{
          display: 'inline-flex',
          alignItems: 'center',
          gap: '6px',
          cursor: 'help',
          whiteSpace: 'nowrap',
        }}
      >
        <span
          style={{
            width: '8px',
            height: '8px',
            borderRadius: '50%',
            backgroundColor: dotColor,
            display: 'inline-block',
            flexShrink: 0,
          }}
        />
        <span>{relativeText}</span>
      </span>
    );
  };



  return (
    <Menu>
      <div className="contracts-page">
          <div className="contracts-header">
            <Title order={2} size="h2">Gerenciamento de Contratos</Title>
            <div style={{ display: 'flex', gap: '10px', alignItems: 'center' }}>
              <ExportButton
                onExport={async () => {
                  if (filterStartDate && filterEndDate && filterEndDate < filterStartDate) {
                    toast.error('Data fim deve ser maior ou igual à data início');
                    return;
                  }
                  setIsExporting(true);
                  try {
                    const job = await apiService.startContractExport({
                      startDate: filterStartDate || undefined,
                      endDate: filterEndDate || undefined,
                      contractNumber: filterContractNumber.trim() || undefined,
                      showUnassigned: filterShowUnassigned === 'unassigned' ? true : filterShowUnassigned === 'assigned' ? false : undefined,
                      matriculas: filterMatriculas.length > 0 ? filterMatriculas : undefined,
                      teamIds: filterTeamIds.length > 0 ? filterTeamIds.map(id => parseInt(id, 10)) : undefined,
                      userIds: filterUserIds.length > 0 ? filterUserIds : undefined,
                      statuses: filterStatuses.length > 0 ? filterStatuses : undefined,
                      segments: filterSegments.length > 0 ? filterSegments.map(s => parseInt(s, 10)) : undefined,
                      customerName: filterCustomerName.trim() || undefined,
                    });
                    setExportJobId(job.jobId);
                  } catch (e: any) {
                    toast.error(e.message || 'Falha ao iniciar exportação');
                    setIsExporting(false);
                  }
                }}
                isExporting={isExporting}
              />
              <Button onClick={() => setShowSettingsModal(true)} variant="default" leftSection={<IconSettings size={16} />}>
                Configurações
              </Button>
              <Button onClick={() => setShowImportModal(true)} leftSection={<IconUpload size={16} />}>
                Importar
              </Button>
              {canCreateContract && (
                <Button onClick={handleCreateClick} leftSection={<IconPlus size={16} />}>
                  Criar
                </Button>
              )}
            </div>
          </div>

          <ExportProgressIndicator
            jobId={exportJobId}
            pollUrl={apiService.contractExportPollUrl.bind(apiService)}
            downloadUrl={apiService.contractExportDownloadUrl.bind(apiService)}
            token={exportToken}
            onComplete={() => { setIsExporting(false); setExportJobId(null); }}
            onError={(msg) => { toast.error(msg); setIsExporting(false); setExportJobId(null); }}
          />

          {error && <div className="contracts-error">{error}</div>}

          <MobileFilterPanel
            activeCount={
              (filterUserIds.length > 0 ? 1 : 0) +
              (filterTeamIds.length > 0 ? 1 : 0) +
              (filterMatriculas.length > 0 ? 1 : 0) +
              (filterStartDate ? 1 : 0) +
              (filterEndDate ? 1 : 0) +
              (filterContractNumber.trim() ? 1 : 0) +
              (filterShowUnassigned !== 'all' ? 1 : 0) +
              (filterStatuses.length > 0 ? 1 : 0) +
              (filterSegments.length > 0 ? 1 : 0) +
              (filterCustomerName.trim() ? 1 : 0)
            }
          >
          <div className="contracts-filters">
        <div className="filter-group">
          <label htmlFor="filterUsers">Usuários</label>
          <MultiSelect
            id="filterUsers"
            placeholder={users.length === 0 ? 'Nenhum usuário disponível' : 'Selecionar usuários...'}
            value={filterUserIds}
            onChange={setFilterUserIds}
            data={users
              .filter(u => includeInactiveUsers || u.isActive)
              .map(u => ({
                value: u.id,
                label: !u.isActive
                  ? (u.email ? `${normalizeName(u.name)} (${u.email}) (Inativo)` : `${normalizeName(u.name)} (Inativo)`)
                  : (u.email ? `${normalizeName(u.name)} (${u.email})` : normalizeName(u.name))
              }))}
            renderOption={(item) => {
              const u = users.find(user => user.id === item.option.value);
              const isInactive = u && !u.isActive;
              return (
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', width: '100%', color: isInactive ? '#dc2626' : 'inherit' }}>
                  <span>{item.option.label}</span>
                  {isInactive && (
                    <span style={{ fontSize: '11px', background: '#fee2e2', color: '#dc2626', padding: '1px 6px', borderRadius: '4px', fontWeight: 600 }}>
                      Inativo
                    </span>
                  )}
                </div>
              );
            }}
            clearable
            searchable
            styles={MULTI_SELECT_STYLES}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterShowUnassigned">Vínculo de Usuário</label>
          <select
            id="filterShowUnassigned"
            value={filterShowUnassigned}
            onChange={(e) => setFilterShowUnassigned(e.target.value)}
          >
            <option value="all">Todos</option>
            <option value="assigned">Vinculados</option>
            <option value="unassigned">Não Vinculados</option>
          </select>
        </div>

        <div className="filter-group">
          <label htmlFor="filterTeam">Equipe</label>
          <MultiSelect
            id="filterTeam"
            placeholder={teams.length === 0 ? 'Nenhum time disponível' : 'Selecionar times...'}
            value={filterTeamIds}
            onChange={setFilterTeamIds}
            data={teams.map(t => ({ value: String(t.id), label: t.name }))}
            clearable
            searchable
            styles={MULTI_SELECT_STYLES}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterMatricula">Matrícula</label>
          <MultiSelect
            id="filterMatricula"
            placeholder="Filtrar por matrícula..."
            value={filterMatriculas}
            onChange={setFilterMatriculas}
            searchValue={matriculaSearch}
            onSearchChange={setMatriculaSearch}
            data={filterMatriculas}
            onKeyDown={(e) => {
              if (e.key === 'Enter' && matriculaSearch.trim()) {
                e.preventDefault();
                const val = matriculaSearch.trim();
                if (!filterMatriculas.includes(val)) {
                  setFilterMatriculas([...filterMatriculas, val]);
                }
                setMatriculaSearch('');
              }
            }}
            clearable
            searchable
            styles={MULTI_SELECT_STYLES}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterContractNumber">Número do Contrato</label>
          <input
            type="text"
            id="filterContractNumber"
            value={filterContractNumber}
            onChange={(e) => setFilterContractNumber(e.target.value)}
            placeholder="Buscar por número..."
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterStartDate">Data Início</label>
          <input
            type="date"
            id="filterStartDate"
            value={filterStartDate}
            onChange={(e) => {
              const value = e.target.value;
              setFilterStartDate(value);
              if (value) {
                localStorage.setItem('contracts_filterStartDate', value);
              } else {
                localStorage.removeItem('contracts_filterStartDate');
              }
            }}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterEndDate">Data Fim</label>
          <input
            type="date"
            id="filterEndDate"
            value={filterEndDate}
            onChange={(e) => {
              const value = e.target.value;
              setFilterEndDate(value);
              if (value) {
                localStorage.setItem('contracts_filterEndDate', value);
              } else {
                localStorage.removeItem('contracts_filterEndDate');
              }
            }}
          />
          {filterStartDate && filterEndDate && filterEndDate < filterStartDate && (
            <span className="filter-error-msg" style={{ color: '#ef4444', fontSize: '12px', marginTop: '4px' }}>
              Data fim deve ser maior ou igual à data início
            </span>
          )}
        </div>


        <div className="filter-group">
          <label htmlFor="filterStatus">Status do Contrato</label>
          <MultiSelect
            id="filterStatus"
            placeholder="Filtrar por status..."
            value={filterStatuses}
            onChange={setFilterStatuses}
            data={(() => {
              const currentUser = JSON.parse(localStorage.getItem('user') || '{}');
              const isSuperAdmin = currentUser?.role?.toLowerCase() === 'superadmin' || currentUser?.roleName?.toLowerCase() === 'superadmin' || (currentUser?.permissions && currentUser.permissions.includes('system:superadmin'));
              return CONTRACT_STATUS_OPTIONS.filter(opt => isSuperAdmin || opt.value.toLowerCase() !== 'desistente');
            })()}
            clearable
            searchable
            styles={MULTI_SELECT_STYLES}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterSegment">Segmento</label>
          <MultiSelect
            id="filterSegment"
            placeholder="Todos"
            value={filterSegments}
            onChange={setFilterSegments}
            data={SEGMENT_FILTER_OPTIONS}
            clearable
            searchable
            styles={MULTI_SELECT_STYLES}
          />
        </div>

        <div className="filter-group">
          <label htmlFor="filterCustomerName">Cliente</label>
          <input
            type="text"
            id="filterCustomerName"
            value={filterCustomerName}
            onChange={(e) => setFilterCustomerName(e.target.value)}
            placeholder="Buscar por cliente..."
          />
        </div>

        {(filterUserIds.length > 0 || filterStartDate || filterEndDate || filterContractNumber || filterMatriculas.length > 0 || filterShowUnassigned !== 'all' || filterTeamIds.length > 0 || filterStatuses.length > 0 || filterSegments.length > 0 || filterCustomerName) && (
          <button
            className="clear-filters-btn"
            onClick={() => {
              setFilterUserIds([]);
              setDebouncedUserIds([]);
              setFilterStartDate('');
              setDebouncedStartDate('');
              setFilterEndDate('');
              setDebouncedEndDate('');
              setFilterContractNumber('');
              setDebouncedContractNumber('');
              setFilterMatriculas([]);
              setDebouncedMatriculas([]);
              setFilterShowUnassigned('all');
              setDebouncedShowUnassigned('all');
              setFilterTeamIds([]);
              setDebouncedTeamIds([]);
              setFilterStatuses([]);
              setDebouncedStatuses([]);
              setFilterSegments([]);
              setDebouncedSegments([]);
              setFilterCustomerName('');
              setDebouncedCustomerName('');
              localStorage.removeItem('contracts_filterStartDate');
              localStorage.removeItem('contracts_filterEndDate');
            }}
          >
            Limpar Filtros
          </button>
        )}
      </div>
      </MobileFilterPanel>

      {loading ? (
        <div className="contracts-loading">
          <div className="spinner"></div>
          <p>Carregando contratos...</p>
        </div>
      ) : contracts.length === 0 ? (
        <div className="contracts-empty">
          <p>Nenhum contrato encontrado.</p>
          {canCreateContract && (
            <button className="create-contract-btn" onClick={handleCreateClick}>
              Criar Primeiro Contrato
            </button>
          )}
        </div>
      ) : (
        <>
          <Pagination
            currentPage={currentPage}
            totalPages={totalPages}
            pageSize={pageSize}
            totalItems={totalCount}
            onPageChange={setCurrentPage}
            onPageSizeChange={handlePageSizeChange}
            showBottomControls={false}
          />

          {isMobile ? (
            <Stack gap="sm" mb="md" data-testid="contracts-mobile-list">
              {paginatedContracts.map((contract) => (
                <Paper key={contract.id} withBorder radius="md" p="sm" shadow="xs" style={{ backgroundColor: '#ffffff' }}>
                  <Stack gap={6}>
                    <Group justify="space-between" align="flex-start" wrap="wrap" gap="xs">
                      <Text fw={700} size="sm" c="dark">#{contract.contractNumber}</Text>
                      <ContractStatusBadge
                        status={contract.status}
                        rawStatus={contract.rawStatus}
                        isRemappedToAwaitingPayment={contract.isRemappedToAwaitingPayment}
                      />
                    </Group>
                    <Text size="sm" fw={500} c="dark" style={{ overflowWrap: 'anywhere' }}>
                      {normalizeName(contract.customerName) || 'Cliente não informado'}
                    </Text>
                    <Text size="xs" c="dimmed">
                      Consultor: {normalizeName(contract.userName) || 'Não atribuído'} {contract.teamName ? `• ${contract.teamName}` : ''}
                    </Text>
                    <SimpleGrid cols={2} spacing="xs">
                      <div>
                        <Text size="xs" c="dimmed">Valor Total</Text>
                        <Text size="sm" fw={700} c="blue.7">{formatCurrency(contract.totalAmount)}</Text>
                      </div>
                      <div>
                        <Text size="xs" c="dimmed">Data Início</Text>
                        <Text size="sm" fw={500} c="dark">{formatDate(contract.contractStartDate)}</Text>
                      </div>
                    </SimpleGrid>
                    <Group gap="xs" mt={4} style={{ borderTop: '1px solid #f3f4f6', paddingTop: 8 }}>
                      <Button
                        size="sm"
                        variant="light"
                        color="blue"
                        leftSection={<IconEdit size={16} />}
                        onClick={() => handleEditClick(contract)}
                        style={{ flex: 1, minHeight: 40 }}
                      >
                        Editar
                      </Button>
                      <Button
                        size="sm"
                        variant="light"
                        color="red"
                        leftSection={<IconTrash size={16} />}
                        onClick={() => handleDeleteClick(contract.id)}
                        style={{ flex: 1, minHeight: 40 }}
                      >
                        Excluir
                      </Button>
                    </Group>
                  </Stack>
                </Paper>
              ))}
            </Stack>
          ) : (
          <div className="contracts-table-container">
            <Table.ScrollContainer minWidth={900}>
            <Table striped highlightOnHover>
            <Table.Thead>
              <Table.Tr>
                {visibleColumns.contractNumber && <Table.Th>Número do Contrato</Table.Th>}
                {visibleColumns.user && <Table.Th>Usuário</Table.Th>}
                {visibleColumns.team && <Table.Th>Equipe</Table.Th>}
                {visibleColumns.matricula && <Table.Th>Matrícula</Table.Th>}
                {visibleColumns.group && <Table.Th>Grupo</Table.Th>}
                {visibleColumns.segment && <Table.Th>Segmento</Table.Th>}
                {visibleColumns.quota && <Table.Th>Cota</Table.Th>}
                {visibleColumns.customer && <Table.Th>Cliente</Table.Th>}
                {visibleColumns.totalAmount && <Table.Th>Valor Total</Table.Th>}
                {visibleColumns.status && <Table.Th>Status</Table.Th>}
                {visibleColumns.startDate && <Table.Th>Data Início</Table.Th>}
                {visibleColumns.lastUpdated && <Table.Th>Data da Última Atualização</Table.Th>}
                <Table.Th>Ações</Table.Th>
              </Table.Tr>
            </Table.Thead>
            <Table.Tbody>
              {paginatedContracts.map((contract) => (
                <Table.Tr key={contract.id}>
                  {visibleColumns.contractNumber && <Table.Td>{contract.contractNumber}</Table.Td>}
                  {visibleColumns.user && <Table.Td>{normalizeName(contract.userName)}</Table.Td>}
                  {visibleColumns.team && <Table.Td>{contract.teamName || '-'}</Table.Td>}
                  {visibleColumns.matricula && <Table.Td>{contract.matriculaNumber || '-'}</Table.Td>}
                  {visibleColumns.group && <Table.Td>{contract.groupName}</Table.Td>}
                  {visibleColumns.segment && <Table.Td>{contract.segmentName || getSegmentLabel(contract.segment) || '-'}</Table.Td>}
                  {visibleColumns.quota && <Table.Td>{contract.quota || '-'}</Table.Td>}
                  {visibleColumns.customer && <Table.Td>{normalizeName(contract.customerName) || '-'}</Table.Td>}
                  {visibleColumns.totalAmount && <Table.Td>{formatCurrency(contract.totalAmount)}</Table.Td>}
                  {visibleColumns.status && (
                    <Table.Td>
                      <ContractStatusBadge
                        status={contract.status}
                        rawStatus={contract.rawStatus}
                        isRemappedToAwaitingPayment={contract.isRemappedToAwaitingPayment}
                      />
                    </Table.Td>
                  )}
                  {visibleColumns.startDate && <Table.Td>{formatDate(contract.contractStartDate)}</Table.Td>}
                  {visibleColumns.lastUpdated && <Table.Td>{renderLastUpdated(contract.updatedAt)}</Table.Td>}
                  <Table.Td>
                    <Group gap="xs">
                      <ActionIcon
                        variant="subtle"
                        color="blue"
                        onClick={() => handleEditClick(contract)}
                        title="Editar"
                      >
                        <IconEdit size={16} />
                      </ActionIcon>
                      <ActionIcon
                        variant="subtle"
                        color="red"
                        onClick={() => handleDeleteClick(contract.id)}
                        title="Excluir"
                      >
                        <IconTrash size={16} />
                      </ActionIcon>
                    </Group>
                  </Table.Td>
                </Table.Tr>
              ))}
            </Table.Tbody>
          </Table>
          </Table.ScrollContainer>
        </div>
          )}

        <Pagination
          currentPage={currentPage}
          totalPages={totalPages}
          pageSize={pageSize}
          totalItems={totalCount}
          onPageChange={setCurrentPage}
          onPageSizeChange={handlePageSizeChange}
          showTopControls={false}
        />
      </>
      )}

      {/* Aggregation Summary */}
      {aggregation && totalCount > 0 && (
        <AggregationSummary
          total={aggregation?.total || 0}
          totalCancel={aggregation?.totalCancel || 0}
          totalActive={aggregation?.totalActive || 0}
          totalLate={aggregation?.totalLate || 0}
          retention={aggregation?.retention || 0}
          strictRetention={aggregation?.strictRetention || 0}
        />
      )}

      {/* Historic Production */}
      {totalCount > 0 && (
        <HistoricProduction
          startDate={filterStartDate}
          endDate={debouncedEndDate || undefined}
          showUnassigned={filterShowUnassigned === 'unassigned' ? true : filterShowUnassigned === 'assigned' ? false : undefined}
        />
      )}

      {/* Settings Modal */}
      <StandardModal
        isOpen={showSettingsModal}
        onClose={() => setShowSettingsModal(false)}
        title="Configurações"
        size="md"
        footer={
          <>
            <Button variant="default" onClick={() => {
              setVisibleColumns(DEFAULT_COLUMNS);
              localStorage.setItem('contracts_visibleColumns', JSON.stringify(DEFAULT_COLUMNS));
            }}>
              Restaurar Padrão de Colunas
            </Button>
            <Button onClick={() => setShowSettingsModal(false)}>
              Concluir
            </Button>
          </>
        }
      >
        <div>
          <Text fw={600} size="sm" mb="xs">Colunas</Text>
          <div style={{ display: 'flex', flexDirection: 'column', gap: '10px' }}>
            <Checkbox
              label="Número do Contrato"
              checked={visibleColumns.contractNumber}
              onChange={(e) => handleColumnToggle('contractNumber', e.currentTarget.checked)}
            />
            <Checkbox
              label="Usuário"
              checked={visibleColumns.user}
              onChange={(e) => handleColumnToggle('user', e.currentTarget.checked)}
            />
            <Checkbox
              label="Equipe"
              checked={visibleColumns.team}
              onChange={(e) => handleColumnToggle('team', e.currentTarget.checked)}
            />
            <Checkbox
              label="Matrícula"
              checked={visibleColumns.matricula}
              onChange={(e) => handleColumnToggle('matricula', e.currentTarget.checked)}
            />
            <Checkbox
              label="Grupo"
              checked={visibleColumns.group}
              onChange={(e) => handleColumnToggle('group', e.currentTarget.checked)}
            />
            <Checkbox
              label="Segmento"
              checked={visibleColumns.segment}
              onChange={(e) => handleColumnToggle('segment', e.currentTarget.checked)}
            />
            <Checkbox
              label="Cliente"
              checked={visibleColumns.customer}
              onChange={(e) => handleColumnToggle('customer', e.currentTarget.checked)}
            />
            <Checkbox
              label="Valor Total"
              checked={visibleColumns.totalAmount}
              onChange={(e) => handleColumnToggle('totalAmount', e.currentTarget.checked)}
            />
            <Checkbox
              label="Status"
              checked={visibleColumns.status}
              onChange={(e) => handleColumnToggle('status', e.currentTarget.checked)}
            />
            <Checkbox
              label="Data Início"
              checked={visibleColumns.startDate}
              onChange={(e) => handleColumnToggle('startDate', e.currentTarget.checked)}
            />
            <Checkbox
              label="Cota"
              checked={visibleColumns.quota}
              onChange={(e) => handleColumnToggle('quota', e.currentTarget.checked)}
            />
            <Checkbox
              label="Data da Última Atualização"
              checked={visibleColumns.lastUpdated}
              onChange={(e) => handleColumnToggle('lastUpdated', e.currentTarget.checked)}
            />
          </div>

          <Divider my="md" />

          <Text fw={600} size="sm" mb="xs">Retenção</Text>
          <Switch
            checked={treatUnpaidAsAwaiting}
            onChange={async (e) => {
              const val = e.currentTarget.checked;
              setTreatUnpaidAsAwaiting(val);
              try {
                await apiService.updateUserPreferences({ treatUnpaidActiveAsAwaitingPayment: val });
                toast.success('Preferência de retenção atualizada');
              } catch (err: any) {
                console.error('Failed to update retention preference:', err);
                toast.error(err.message || 'Falha ao salvar preferência');
                setTreatUnpaidAsAwaiting(!val);
              }
            }}
            label="Mostrar contratos como não pago, como 'Aguardando pagamento'"
            description="Esse contrato tem status NORMAL(ativo) mas ainda não foi confirmado o pagamento"
          />

          <Divider my="md" />

          <Text fw={600} size="sm" mb="xs">Filtros</Text>
          <Switch
            checked={includeInactiveUsers}
            onChange={async (e) => {
              const val = e.currentTarget.checked;
              setIncludeInactiveUsers(val);
              try {
                await apiService.updateUserPreferences({ includeInactiveUsersInFilter: val });
                toast.success('Preferência de filtro atualizada');
                loadFilters();
              } catch (err: any) {
                console.error('Failed to update filter preference:', err);
                toast.error(err.message || 'Falha ao salvar preferência');
                setIncludeInactiveUsers(!val);
              }
            }}
            label="Incluir usuários desativados no filtro Usuário"
            description="Ao ativar, você consegue visualizar e filtrar usuários desativados e ativados no filtro Usuário"
          />
        </div>
      </StandardModal>

      {showForm && (
        <ContractForm
          contract={editingContract}
          onClose={() => setShowForm(false)}
          onSuccess={handleFormSuccess}
        />
      )}

      {showImportModal && (
        <BulkImportModal
          onClose={() => setShowImportModal(false)}
          onSuccess={() => {
            setShowImportModal(false);
            loadContracts();
          }}
          templateId={3}
          title="Importar Contratos em Lote"
        />
      )}

      <StandardModal
        isOpen={deleteConfirm !== null}
        onClose={() => setDeleteConfirm(null)}
        title="Confirmar Exclusão"
        size="md"
        footer={
          <>
            <Button variant="default" onClick={() => setDeleteConfirm(null)}>
              Cancelar
            </Button>
            <Button
              color="red"
              onClick={handleDeleteConfirm}
            >
              Excluir
            </Button>
          </>
        }
      >
        <div style={{ padding: '10px 0' }}>
          <Text size="sm">Tem certeza que deseja excluir este contrato?</Text>
        </div>
      </StandardModal>
      </div>
    </Menu>
  );
};

export default ContractsPage;
