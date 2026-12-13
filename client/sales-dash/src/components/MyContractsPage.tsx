import React, { useState, useEffect, useCallback, useMemo, useRef } from 'react';
import { Title, Button, Table, TextInput, Select, Alert, Badge, MultiSelect, Paper, Stack, Group, Text, SimpleGrid } from '@mantine/core';
import { notifications } from '@mantine/notifications';
import { normalizeNumber, normalizeName } from '../utils/normalization';
import { useResponsive } from '../hooks/useResponsive';
import MobileFilterPanel from '../shared/MobileFilterPanel';
import './MyContractsPage.css';
import Menu from './Menu';
import StandardModal from '../shared/StandardModal';
import InfoHelper from '../shared/InfoHelper';
import FormField from './FormField';
import AggregationSummary from '../shared/AggregationSummary';
import HistoricProduction from '../shared/HistoricProduction';
import ContractStatusBadge from '../shared/ContractStatusBadge';
import ExportButton from '../shared/ExportButton';
import ExportProgressIndicator from '../shared/ExportProgressIndicator';
import Pagination from './Pagination';
import {
  Contract,
  ContractAggregation,
  getUserContracts,
  getContractByNumber,
  assignContract,
  registerPendingClaim,
  getMyPendingClaims,
  getPendingClaimsByMatricula,
  deletePendingClaim,
  PendingClaimResponse
} from '../services/contractService';
import { apiService, UserMatricula } from '../services/apiService';
import { useCurrentUser } from '../contexts/CurrentUserContext';
import { getSegmentLabel } from '../types/Segment';

const MULTI_SELECT_STYLES = {
  input: { minHeight: '36px' },
  pill: { maxWidth: '100%' },
  pillLabel: { overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' },
};

const MyContractsPage: React.FC = () => {
  const { currentUser, refreshCurrentUser } = useCurrentUser();
  const { isMobile } = useResponsive();
  // Track latest API request to prevent race conditions
  const requestCountRef = useRef(0);

  const [contracts, setContracts] = useState<Contract[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [aggregation, setAggregation] = useState<ContractAggregation | null>(null);
  const [showAssignModal, setShowAssignModal] = useState(false);
  const [showHelperModal, setShowHelperModal] = useState(false);

  // Pagination state
  const [currentPage, setCurrentPage] = useState<number>(1);
  const [pageSize, setPageSize] = useState<number>(() => {
    const saved = localStorage.getItem('myContracts_pageSize');
    return saved ? parseInt(saved, 10) : 100;
  });
  const [totalCount, setTotalCount] = useState<number>(0);
  const totalPages = Math.ceil(totalCount / pageSize);

  const handlePageSizeChange = (newSize: number) => {
    setPageSize(newSize);
    setCurrentPage(1);
    localStorage.setItem('myContracts_pageSize', newSize.toString());
  };

  // Export state
  const [exportJobId, setExportJobId] = useState<string | null>(null);
  const [isExporting, setIsExporting] = useState(false);
  const exportToken = localStorage.getItem('token') || '';

  // Date filter state
  const [startDate, setStartDate] = useState<string>('');
  const [endDate, setEndDate] = useState<string>('');
  const [filterMatriculas, setFilterMatriculas] = useState<string[]>([]);

  // Team filter state — always resets to "Todos" (empty) on mount
  const [filterTeamIds, setFilterTeamIds] = useState<string[]>([]);
  const [myTeams, setMyTeams] = useState<Array<{ value: string; label: string }>>([]);

  // Active matricula options from currentUser
  const matriculaSelectData = useMemo(() => {
    const user = currentUser || JSON.parse(localStorage.getItem('user') || '{}');
    const raw: any[] = user?.activeMatriculas || [];
    const now = new Date();
    const active = raw.filter(m => (m.status === 'active' || m.isActive !== false) && (!m.endDate || new Date(m.endDate) > now));
    const optionMap = new Map<string, string>();
    active
      .sort((a, b) => (b.isOwner ? 1 : 0) - (a.isOwner ? 1 : 0))
      .forEach(m => {
        optionMap.set(m.matriculaNumber, m.isOwner ? `${m.matriculaNumber} (Titular)` : m.matriculaNumber);
      });
    // Ensure any persisted values are also in the options so Mantine renders them
    filterMatriculas.forEach(val => {
      if (!optionMap.has(val)) {
        optionMap.set(val, val);
      }
    });
    return Array.from(optionMap.entries()).map(([value, label]) => ({ value, label }));
  }, [currentUser, filterMatriculas]);

  const [isRefreshing, setIsRefreshing] = useState(false);

  // Contract assignment state
  const [contractNumber, setContractNumber] = useState('');
  const [retrievedContract, setRetrievedContract] = useState<Contract | null>(null);
  const [assignLoading, setAssignLoading] = useState(false);
  const [assignError, setAssignError] = useState('');
  const [isAlreadyClaimed, setIsAlreadyClaimed] = useState(false);
  const [userMatriculas, setUserMatriculas] = useState<UserMatricula[]>([]);
  const [selectedMatricula, setSelectedMatricula] = useState<string>('');

  const [pendingClaims, setPendingClaims] = useState<PendingClaimResponse[]>([]);
  const [matriculaPendingClaims, setMatriculaPendingClaims] = useState<PendingClaimResponse[]>([]);
  const [contractNotYetImported, setContractNotYetImported] = useState(false);

  const isAssignedToOther = useMemo(() => {
    return Boolean(retrievedContract?.userId && currentUser?.id && retrievedContract.userId !== currentUser.id);
  }, [retrievedContract, currentUser]);

  const isAssignedToMe = useMemo(() => {
    return Boolean(retrievedContract?.userId && currentUser?.id && retrievedContract.userId === currentUser.id);
  }, [retrievedContract, currentUser]);

  const loadMyContracts = useCallback(async () => {
    setLoading(true);
    setError('');
    const requestId = ++requestCountRef.current;

    try {
      // Get current user ID (prefer fresh context)
      const user = currentUser || JSON.parse(localStorage.getItem('user') || '{}');
      const userId = user.id;

      if (!userId) {
        setError('Usuário não autenticado');
        return;
      }

      // Load contracts for current user with date, team, and matriculas filters
      const teamIdsAsNumbers = filterTeamIds.map(id => parseInt(id, 10));
      const { contracts: data, aggregation: aggData, totalCount: fetchedTotalCount } = await getUserContracts(
        userId,
        startDate || undefined,
        endDate || undefined,
        undefined,
        teamIdsAsNumbers.length > 0 ? teamIdsAsNumbers : undefined,
        filterMatriculas.length > 0 ? filterMatriculas : undefined,
        undefined,
        currentPage,
        pageSize
      );
      if (requestId !== requestCountRef.current) return;
      setContracts(data);
      setAggregation(aggData || null);
      setTotalCount(fetchedTotalCount);
    } catch (err: any) {
      if (requestId !== requestCountRef.current) return;
      setError(err.message || 'Falha ao carregar contratos');
    } finally {
      if (requestId === requestCountRef.current) {
        setLoading(false);
      }
    }
  }, [startDate, endDate, filterMatriculas, filterTeamIds, currentUser, currentPage, pageSize]);

  // Reset to page 1 when filters change
  useEffect(() => {
    setCurrentPage(1);
  }, [startDate, endDate, filterMatriculas, filterTeamIds]);

  // Load saved date and matriculas filters from localStorage
  useEffect(() => {
    const savedStart = localStorage.getItem('myContracts_startDate');
    const savedEnd = localStorage.getItem('myContracts_endDate');
    const savedMatriculas = localStorage.getItem('myContracts_matriculas');
    if (savedStart) setStartDate(savedStart);
    if (savedEnd) setEndDate(savedEnd);
    if (savedMatriculas) {
      try {
        const parsed = JSON.parse(savedMatriculas);
        if (Array.isArray(parsed)) setFilterMatriculas(parsed);
      } catch (e) {
        console.error('Failed to parse myContracts_matriculas:', e);
      }
    } else {
      const savedMatricula = localStorage.getItem('myContracts_matricula');
      if (savedMatricula) setFilterMatriculas([savedMatricula]);
    }
  }, []);

  const handleMatriculasChange = (vals: string[]) => {
    setFilterMatriculas(vals);
    if (vals.length > 0) {
      localStorage.setItem('myContracts_matriculas', JSON.stringify(vals));
    } else {
      localStorage.removeItem('myContracts_matriculas');
      localStorage.removeItem('myContracts_matricula');
    }
  };

  // Load the current user's team history (for the Equipe filter options)
  useEffect(() => {
    apiService.getMyTeams()
      .then(res => {
        if (res.success && res.data) {
          setMyTeams(res.data.map(t => ({ value: String(t.id), label: t.name })));
        }
      })
      .catch(err => console.error('Failed to load my teams:', err));
  }, []);

  const loadPendingClaims = useCallback(async () => {
    try {
      const myClaims = await getMyPendingClaims();
      setPendingClaims(myClaims);

      const user = currentUser || JSON.parse(localStorage.getItem('user') || '{}');
      if (user && user.isMatriculaOwner && user.activeMatriculas) {
        const activeOwnedMatriculas = user.activeMatriculas.filter((m: any) => m.isOwner);
        const claimsArrays = await Promise.all(
          activeOwnedMatriculas.map((m: any) => getPendingClaimsByMatricula(m.matriculaId))
        );
        const allMatriculaClaims = claimsArrays.flat();
        setMatriculaPendingClaims(allMatriculaClaims);
      }
    } catch (err) {
      console.error("Failed to load pending claims", err);
    }
  }, [currentUser]);

  useEffect(() => {
    loadMyContracts();
  }, [loadMyContracts]);

  useEffect(() => {
    loadPendingClaims();
  }, [loadPendingClaims]);

  const handleNewClick = async () => {
    setContractNumber('');
    setRetrievedContract(null);
    setAssignError('');
    setSelectedMatricula('');
    setIsAlreadyClaimed(false);

    // Read matriculas from the fresh context, with a fallback to localStorage.
    try {
      const user = currentUser || JSON.parse(localStorage.getItem('user') || '{}');
      const rawMatriculas: any[] = user.activeMatriculas || [];
      const now = new Date();
      const activeMatriculas = rawMatriculas
        .filter(m => m.isActive !== false && (!m.endDate || new Date(m.endDate) > now))
        .sort((a, b) => new Date(b.startDate).getTime() - new Date(a.startDate).getTime());

      setUserMatriculas(activeMatriculas as any);

      if (activeMatriculas.length === 1) {
        setSelectedMatricula(activeMatriculas[0].matriculaNumber);
      } else {
        const ownedMatricula = activeMatriculas.find(m => m.isOwner);
        setSelectedMatricula(ownedMatricula ? ownedMatricula.matriculaNumber : '');
      }
      setShowAssignModal(true);
    } catch (err) {
      console.error("Failed to load user matriculas", err);
      setShowAssignModal(true);
    }
  };

  const handleCancelClaim = async (claimId: number) => {
    if (!window.confirm('Tem certeza que deseja cancelar esta solicitação?')) return;

    try {
      await deletePendingClaim(claimId);
      notifications.show({
        title: 'Sucesso',
        message: 'Solicitação cancelada com sucesso.',
        color: 'green',
      });
      loadPendingClaims();
    } catch (err: any) {
      notifications.show({
        title: 'Erro',
        message: err.message || 'Falha ao cancelar solicitação.',
        color: 'red',
      });
    }
  };

  const handleRetrieveContract = async () => {
    const normalizedContractNumber = normalizeNumber(contractNumber);
    if (!normalizedContractNumber) {
      setAssignError('Por favor, insira um número de contrato');
      return;
    }

    setAssignLoading(true);
    setAssignError('');

    try {
      const contract = await getContractByNumber(normalizedContractNumber);
      setRetrievedContract(contract);
      setContractNotYetImported(false);

      // Auto-select matricula if it matches one of the user's matriculas
      if (contract.matriculaNumber) {
        const matchingMatricula = userMatriculas.find(m => m.matriculaNumber === contract.matriculaNumber);
        if (matchingMatricula) {
          setSelectedMatricula(matchingMatricula.matriculaNumber);
        }
      }
    } catch (err: any) {
      if (err.notFoundYet) {
        setAssignError('');
        setContractNotYetImported(true);
        if (err.alreadyClaimed) {
          setAssignError(err.message);
          setIsAlreadyClaimed(true);
        }
      } else {
        setAssignError(err.message || 'Contrato não encontrado');
        setContractNotYetImported(false);
      }
      setRetrievedContract(null);
    } finally {
      setAssignLoading(false);
    }
  };

  const handleConfirmAssignment = async () => {
    if (!contractNumber.trim()) return;

    if (contractNotYetImported && userMatriculas.length > 1 && !selectedMatricula) {
      setAssignError('Por favor, selecione uma matrícula');
      return;
    }

    setAssignLoading(true);
    setAssignError('');
    const normalizedContractNumber = normalizeNumber(contractNumber);

    try {
      // Resolve the ID of the selected matricula
      const selectedMatriculaObj = userMatriculas.find(m => m.matriculaNumber === selectedMatricula);

      if (contractNotYetImported) {
        if (!selectedMatriculaObj) {
          setAssignError('Matrícula é obrigatória para registrar interesse.');
          setAssignLoading(false);
          return;
        }
        await registerPendingClaim(normalizedContractNumber, selectedMatriculaObj.id);
        loadPendingClaims();
      } else {
        await assignContract(
          normalizedContractNumber,
          selectedMatricula || undefined,
          selectedMatriculaObj?.id
        );
      }

      setShowAssignModal(false);
      setContractNumber('');
      setRetrievedContract(null);
      setContractNotYetImported(false);
      setSelectedMatricula('');
      loadMyContracts(); // Refresh the list
    } catch (err: any) {
      setAssignError(err.message || 'Falha ao atribuir contrato');
    } finally {
      setAssignLoading(false);
    }
  };

  const handleRequestTransfer = async () => {
    if (!retrievedContract) return;

    setAssignLoading(true);
    setAssignError('');
    try {
      await apiService.createApprovalRequest({
        requestType: 'RequestContractTransfer',
        payloadJson: JSON.stringify({
          contractNumber: retrievedContract.contractNumber,
          contractId: retrievedContract.id,
          currentUserId: retrievedContract.userId,
          currentUserName: retrievedContract.userName,
        }),
      });

      notifications.show({
        title: 'Solicitação enviada',
        message: 'Solicitação de atribuição enviada com sucesso! Aguardando aprovação do seu superior ou do dono da matrícula.',
        color: 'green',
      });

      setShowAssignModal(false);
      setContractNumber('');
      setRetrievedContract(null);
      setContractNotYetImported(false);
      setSelectedMatricula('');
    } catch (err: any) {
      setAssignError(err.message || 'Falha ao solicitar atribuição');
    } finally {
      setAssignLoading(false);
    }
  };

  const handleStartDateChange = (value: string) => {
    setStartDate(value);
    if (value) {
      localStorage.setItem('myContracts_startDate', value);
    } else {
      localStorage.removeItem('myContracts_startDate');
    }
  };

  const handleEndDateChange = (value: string) => {
    setEndDate(value);
    if (value) {
      localStorage.setItem('myContracts_endDate', value);
    } else {
      localStorage.removeItem('myContracts_endDate');
    }
  };

  const handleClearFilters = () => {
    setStartDate('');
    setEndDate('');
    setFilterMatriculas([]);
    setFilterTeamIds([]);
    setCurrentPage(1);
    localStorage.removeItem('myContracts_startDate');
    localStorage.removeItem('myContracts_endDate');
    localStorage.removeItem('myContracts_matriculas');
    localStorage.removeItem('myContracts_matricula');
    // Reload without filters
    setTimeout(() => loadMyContracts(), 0);
  };

  const handleRefreshAll = async () => {
    setIsRefreshing(true);
    try {
      await Promise.all([
        refreshCurrentUser ? refreshCurrentUser() : Promise.resolve(),
        apiService.getMyTeams().then(res => {
          if (res.success && res.data) {
            setMyTeams(res.data.map(t => ({ value: String(t.id), label: t.name })));
          }
        }),
        loadPendingClaims(),
        loadMyContracts(),
      ]);
      notifications.show({
        title: 'Atualizado',
        message: 'Dados atualizados com sucesso',
        color: 'green',
      });
    } catch (err: any) {
      console.error('Failed to refresh data:', err);
      notifications.show({
        title: 'Erro',
        message: err.message || 'Falha ao atualizar dados',
        color: 'red',
      });
    } finally {
      setIsRefreshing(false);
    }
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



  const helperContent = (
    <div className="info-helper-card">
      <div className="info-helper-card-icon">
        <svg width="20" height="20" viewBox="0 0 24 24" fill="white" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
          <polygon points="5 3 19 12 5 21 5 3"></polygon>
        </svg>
      </div>
      <div className="info-helper-card-body">
        <h4>Tutorial em vídeo disponível</h4>
        <p>Aprenda como solicitar ou atribuir um contrato à sua matrícula passo a passo.</p>
        <button className="info-helper-btn" onClick={() => setShowHelperModal(true)}>
          Assistir tutorial
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" style={{ marginLeft: "4px" }}>
            <line x1="7" y1="17" x2="17" y2="7"></line>
            <polyline points="7 7 17 7 17 17"></polyline>
          </svg>
        </button>
      </div>
    </div>
  );

  const activeFilterCount =
    (startDate ? 1 : 0) +
    (endDate ? 1 : 0) +
    (filterMatriculas.length > 0 ? 1 : 0) +
    (filterTeamIds.length > 0 ? 1 : 0);

  return (
    <Menu>
      <div className="my-contracts-page">
        <div className="my-contracts-header">
          <Title order={2} size="h2">Meus Contratos</Title>
          <div className="header-actions">
            {isMobile && (
              <Button
                onClick={handleNewClick}
                leftSection="+"
                fullWidth
                size="md"
                className="mobile-primary-cta"
              >
                Novo
              </Button>
            )}
            <InfoHelper label="Como Atribuir um contrato?">
              {helperContent}
            </InfoHelper>
            <Button
              onClick={handleRefreshAll}
              loading={isRefreshing}
              variant="default"
              leftSection="🔄"
            >
              Atualizar
            </Button>
            <ExportButton
              onExport={async () => {
                setIsExporting(true);
                try {
                  const teamIdsForExport = filterTeamIds.length > 0
                    ? filterTeamIds.map(id => parseInt(id, 10))
                    : undefined;
                  const job = await apiService.startMyContractExport({
                    startDate: startDate || undefined,
                    endDate: endDate || undefined,
                    teamIds: teamIdsForExport,
                    matriculas: filterMatriculas.length > 0 ? filterMatriculas : undefined,
                  });
                  setExportJobId(job.jobId);
                } catch (e: any) {
                  setError(e.message || 'Falha ao iniciar exportação');
                  setIsExporting(false);
                }
              }}
              isExporting={isExporting}
            />
            {!isMobile && (
              <Button onClick={handleNewClick} leftSection="+">
                Novo
              </Button>
            )}
          </div>
        </div>

        <ExportProgressIndicator
          jobId={exportJobId}
          pollUrl={apiService.myContractExportPollUrl.bind(apiService)}
          downloadUrl={apiService.myContractExportDownloadUrl.bind(apiService)}
          token={exportToken}
          onComplete={() => { setIsExporting(false); setExportJobId(null); }}
          onError={(msg) => { setError(msg); setIsExporting(false); setExportJobId(null); }}
        />

        {error && <div className="my-contracts-error">{error}</div>}

        {/* Filters (collapsible on mobile so KPIs & contracts stay above the fold) */}
        <MobileFilterPanel
          activeCount={activeFilterCount}
          onClear={handleClearFilters}
          label="Filtros"
        >
          <div className="date-filters">
            <div className="filter-group">
              <label htmlFor="startDate">Data Início:</label>
              <input
                id="startDate"
                type="date"
                value={startDate}
                onChange={(e) => handleStartDateChange(e.target.value)}
              />
            </div>
            <div className="filter-group">
              <label htmlFor="endDate">Data Fim:</label>
              <input
                id="endDate"
                type="date"
                value={endDate}
                onChange={(e) => handleEndDateChange(e.target.value)}
              />
            </div>
            <div className="filter-group">
              <label htmlFor="matriculaFilter">Filtrar por matrícula:</label>
              <MultiSelect
                id="matriculaFilter"
                placeholder={matriculaSelectData.length === 0 ? 'Nenhuma matrícula disponível' : 'Selecionar matrículas...'}
                value={filterMatriculas}
                onChange={handleMatriculasChange}
                data={matriculaSelectData}
                clearable
                searchable
                styles={MULTI_SELECT_STYLES}
              />
            </div>
            {myTeams.length > 0 && (
              <div className="filter-group">
                <label>Equipe:</label>
                <MultiSelect
                  placeholder="Todos"
                  value={filterTeamIds}
                  onChange={setFilterTeamIds}
                  data={myTeams}
                  clearable
                  searchable
                  styles={MULTI_SELECT_STYLES}
                />
              </div>
            )}
            <div className="filter-actions">
              {(startDate || endDate || filterMatriculas.length > 0 || filterTeamIds.length > 0) && (
                <Button onClick={handleClearFilters} variant="subtle" size="sm">
                  Limpar Filtros
                </Button>
              )}
            </div>
          </div>
        </MobileFilterPanel>

        {/* On mobile, show KPI Summary above the contracts list for immediate visibility */}
        {isMobile && aggregation && contracts.length > 0 && (
          <AggregationSummary
            total={aggregation?.total || 0}
            totalCancel={aggregation?.totalCancel || 0}
            totalActive={aggregation?.totalActive || 0}
            totalLate={aggregation?.totalLate || 0}
            retention={aggregation?.retention || 0}
            strictRetention={aggregation?.strictRetention || 0}
          />
        )}

        {loading ? (
          <div className="my-contracts-loading">
            <div className="spinner"></div>
            <p>Carregando contratos...</p>
          </div>
        ) : contracts.length === 0 ? (
          <div className="my-contracts-empty">
            {startDate || endDate || filterMatriculas.length > 0 || filterTeamIds.length > 0 ? (
              <>
                <p>Nenhum contrato correspondente aos filtros aplicados foi encontrado. Você pode limpar os filtros para tentar novamente.</p>
                <Button onClick={handleClearFilters}>
                  Limpar Filtros
                </Button>
              </>
            ) : (
              <>
                <p>Você ainda não possui contratos atribuídos.</p>
                <Button onClick={handleNewClick}>
                  Atribuir Primeiro Contrato
                </Button>
              </>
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
              <Stack gap="sm" mb="md" data-testid="my-contracts-mobile-list">
                {contracts.map((contract) => (
                  <Paper key={contract.id} withBorder radius="md" p="sm" shadow="xs" style={{ backgroundColor: '#ffffff' }}>
                    <Stack gap={6}>
                      <Group justify="space-between" align="flex-start" wrap="wrap" gap="xs">
                        <Text fw={700} size="sm" c="dark">
                          #{contract.contractNumber}
                        </Text>
                        <ContractStatusBadge
                          status={contract.status}
                          rawStatus={contract.rawStatus}
                          isRemappedToAwaitingPayment={contract.isRemappedToAwaitingPayment}
                        />
                      </Group>
                      <Text size="sm" fw={500} c="dark" style={{ overflowWrap: 'anywhere' }}>
                        {normalizeName(contract.customerName) || 'Cliente não informado'}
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
                      <Text size="xs" c="dimmed" style={{ borderTop: '1px solid #f3f4f6', paddingTop: 6 }}>
                        Matrícula: {contract.matriculaNumber || '-'} • Grupo: {contract.groupName || '-'} • {contract.segmentName || getSegmentLabel(contract.segment) || '-'}
                      </Text>
                    </Stack>
                  </Paper>
                ))}
              </Stack>
            ) : (
              <div className="my-contracts-table-container">
                <Table.ScrollContainer minWidth={800}>
                  <Table striped highlightOnHover>
                    <Table.Thead>
                      <Table.Tr>
                        <Table.Th>Número do Contrato</Table.Th>
                        <Table.Th>Cliente</Table.Th>
                        <Table.Th>Matrícula</Table.Th>
                        <Table.Th>Grupo</Table.Th>
                        <Table.Th>Segmento</Table.Th>
                        <Table.Th>Valor Total</Table.Th>
                        <Table.Th>Status</Table.Th>
                        <Table.Th>Data Início</Table.Th>
                      </Table.Tr>
                    </Table.Thead>
                    <Table.Tbody>
                      {contracts.map((contract) => (
                        <Table.Tr key={contract.id}>
                          <Table.Td>{contract.contractNumber}</Table.Td>
                          <Table.Td>{normalizeName(contract.customerName) || '-'}</Table.Td>
                          <Table.Td>{contract.matriculaNumber || '-'}</Table.Td>
                          <Table.Td>{contract.groupName}</Table.Td>
                          <Table.Td>{contract.segmentName || getSegmentLabel(contract.segment) || '-'}</Table.Td>
                          <Table.Td>{formatCurrency(contract.totalAmount)}</Table.Td>
                          <Table.Td>
                            <ContractStatusBadge
                              status={contract.status}
                              rawStatus={contract.rawStatus}
                              isRemappedToAwaitingPayment={contract.isRemappedToAwaitingPayment}
                            />
                          </Table.Td>
                          <Table.Td>{formatDate(contract.contractStartDate)}</Table.Td>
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
        {/* Aggregation Summary (desktop position) */}
        {!isMobile && aggregation && contracts.length > 0 && (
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
        {contracts.length > 0 && (
          <HistoricProduction
            startDate={startDate}
            endDate={endDate}
            userId={currentUser?.id || JSON.parse(localStorage.getItem('user') || '{}').id}
          />
        )}

        {/* Pending Claims Section */}
        {pendingClaims.length > 0 && (
          <div style={{ marginTop: '2rem' }}>
            <Title order={3} size="h3" style={{ marginBottom: '1rem', display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: '0.5rem' }}>
              📋 Contratos Solicitados <Badge color="orange" variant="light">Aguardando importação</Badge>
            </Title>
            {isMobile ? (
              <Stack gap="xs">
                {pendingClaims.map(claim => (
                  <Paper key={claim.id} withBorder radius="md" p="sm" style={{ backgroundColor: '#ffffff' }}>
                    <Group justify="space-between" align="center" wrap="wrap" gap="xs">
                      <div>
                        <Text fw={700} size="sm" c="dark">#{claim.contractNumber}</Text>
                        <Text size="xs" c="dimmed">
                          Matrícula: {claim.matriculaNumber} • {new Date(claim.claimedAt).toLocaleDateString('pt-BR')}
                        </Text>
                      </div>
                      <Button
                        variant="subtle"
                        color="red"
                        size="sm"
                        onClick={() => handleCancelClaim(claim.id)}
                      >
                        Cancelar
                      </Button>
                    </Group>
                  </Paper>
                ))}
              </Stack>
            ) : (
              <Table.ScrollContainer minWidth={600}>
                <Table striped highlightOnHover>
                  <Table.Thead>
                    <Table.Tr>
                      <Table.Th>Nº Contrato</Table.Th>
                      <Table.Th>Matrícula</Table.Th>
                      <Table.Th>Solicitado em</Table.Th>
                      <Table.Th style={{ width: '100px' }}>Ações</Table.Th>
                    </Table.Tr>
                  </Table.Thead>
                  <Table.Tbody>
                    {pendingClaims.map(claim => (
                      <Table.Tr key={claim.id}>
                        <Table.Td>{claim.contractNumber}</Table.Td>
                        <Table.Td>{claim.matriculaNumber}</Table.Td>
                        <Table.Td>{new Date(claim.claimedAt).toLocaleDateString('pt-BR')}</Table.Td>
                        <Table.Td>
                          <Button
                            variant="subtle"
                            color="red"
                            size="xs"
                            onClick={() => handleCancelClaim(claim.id)}
                          >
                            Cancelar
                          </Button>
                        </Table.Td>
                      </Table.Tr>
                    ))}
                  </Table.Tbody>
                </Table>
              </Table.ScrollContainer>
            )}
          </div>
        )}

        {/* Matricula Owner Alert Section */}
        {matriculaPendingClaims.length > 0 && (
          <div style={{ marginTop: '2rem' }}>
            <Alert color="orange" title="Atenção Proprietário" mb="md">
              Existem usuários que solicitaram a atribuição de contratos vinculados às suas matrículas, mas os contratos ainda não foram encontrados no sistema. Por favor, importe o arquivo o quanto antes para atribuí-los automaticamente.
            </Alert>
            {isMobile ? (
              <Stack gap="xs">
                {matriculaPendingClaims.map(claim => (
                  <Paper key={claim.id} withBorder radius="md" p="sm" style={{ backgroundColor: '#ffffff' }}>
                    <Stack gap={4}>
                      <Text fw={700} size="sm" c="dark">#{claim.contractNumber}</Text>
                      <Text size="sm" c="dark">{normalizeName(claim.userName)}</Text>
                      <Text size="xs" c="dimmed" style={{ overflowWrap: 'anywhere' }}>{claim.userEmail}</Text>
                      <Text size="xs" c="dimmed">
                        Sua Matrícula: {claim.matriculaNumber} • {new Date(claim.claimedAt).toLocaleDateString('pt-BR')}
                      </Text>
                    </Stack>
                  </Paper>
                ))}
              </Stack>
            ) : (
              <Table.ScrollContainer minWidth={650}>
                <Table striped highlightOnHover>
                  <Table.Thead>
                    <Table.Tr>
                      <Table.Th>Nº Contrato</Table.Th>
                      <Table.Th>Usuário Solicitante</Table.Th>
                      <Table.Th>Email do Usuário</Table.Th>
                      <Table.Th>Sua Matrícula</Table.Th>
                      <Table.Th>Solicitado em</Table.Th>
                    </Table.Tr>
                  </Table.Thead>
                  <Table.Tbody>
                    {matriculaPendingClaims.map(claim => (
                      <Table.Tr key={claim.id}>
                        <Table.Td>{claim.contractNumber}</Table.Td>
                        <Table.Td>{normalizeName(claim.userName)}</Table.Td>
                        <Table.Td>{claim.userEmail}</Table.Td>
                        <Table.Td>{claim.matriculaNumber}</Table.Td>
                        <Table.Td>{new Date(claim.claimedAt).toLocaleDateString('pt-BR')}</Table.Td>
                      </Table.Tr>
                    ))}
                  </Table.Tbody>
                </Table>
              </Table.ScrollContainer>
            )}
          </div>
        )}
      </div>

      {/* Assignment Modal */}
      <StandardModal
        isOpen={showAssignModal}
        onClose={() => {
          setShowAssignModal(false);
          setContractNotYetImported(false);
          setContractNumber('');
          setAssignError('');
          setIsAlreadyClaimed(false);
        }}
        title="Atribuir Contrato"
        size="md"
        footer={
          !retrievedContract && !contractNotYetImported ? (
            <>
              <button
                className="btn-cancel"
                onClick={() => {
                  setShowAssignModal(false);
                  setContractNotYetImported(false);
                  setContractNumber('');
                }}
                disabled={assignLoading}
              >
                Cancelar
              </button>
              <button
                className="btn-submit"
                onClick={handleRetrieveContract}
                disabled={!contractNumber.trim() || assignLoading}
              >
                {assignLoading ? 'Buscando...' : 'Buscar Contrato'}
              </button>
            </>
          ) : (
            <>
              <button
                className="btn-cancel"
                onClick={() => {
                  setRetrievedContract(null);
                  setContractNotYetImported(false);
                  setAssignError('');
                  setIsAlreadyClaimed(false);
                }}
                disabled={assignLoading}
              >
                Voltar
              </button>
              {isAssignedToOther ? (
                <button
                  className="btn-submit"
                  onClick={handleRequestTransfer}
                  disabled={assignLoading}
                >
                  {assignLoading ? 'Solicitando...' : 'Solicitar Atribuição'}
                </button>
              ) : isAssignedToMe ? (
                <button
                  className="btn-submit"
                  disabled
                  style={{ opacity: 0.6, cursor: 'not-allowed' }}
                >
                  Já Atribuído
                </button>
              ) : (
                <button
                  className="btn-submit"
                  onClick={handleConfirmAssignment}
                  disabled={assignLoading || (userMatriculas.length > 1 && !selectedMatricula) || isAlreadyClaimed}
                >
                  {assignLoading ? 'Processando...' : (contractNotYetImported ? 'Registrar Interesse' : 'Confirmar Atribuição')}
                </button>
              )}
            </>
          )
        }
      >
        {assignError && <div style={{ color: '#fa5252', marginBottom: '1rem', fontSize: '14px' }}>{assignError}</div>}

        {!retrievedContract && !contractNotYetImported ? (
          <FormField label="Número do Contrato" required labelColor="#333">
            <TextInput
              required
              value={contractNumber}
              onChange={(e) => setContractNumber(e.target.value)}
              placeholder="Digite o número do contrato"
              onKeyPress={(e) => {
                if (e.key === 'Enter') {
                  handleRetrieveContract();
                }
              }}
            />
          </FormField>
        ) : (
          <>
            {isAssignedToOther && (
              <Alert color="yellow" title="Contrato já atribuído" mb="md">
                Este contrato já está atribuído a {retrievedContract?.userName || 'outro consultor'}. Você pode solicitar a atribuição para você mesmo. A aprovação será realizada pelo seu superior ou pelo titular da matrícula.
              </Alert>
            )}
            {isAssignedToMe && (
              <Alert color="blue" title="Contrato atribuído a você" mb="md">
                Este contrato já está atribuído ao seu usuário.
              </Alert>
            )}
            {retrievedContract && (
              <div style={{ marginBottom: '1.5rem' }}>
                <h3 style={{ color: '#111827', marginBottom: '1rem', fontSize: '16px', fontWeight: 600 }}>Detalhes do Contrato</h3>
                <div style={{ display: 'flex', flexDirection: 'column', gap: '0.8rem' }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', borderBottom: '1px solid #f3f4f6', paddingBottom: '0.6rem' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Número:</span>
                    <span style={{ color: '#111827', fontSize: '14px', fontWeight: 500 }}>{retrievedContract.contractNumber}</span>
                  </div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', borderBottom: '1px solid #f3f4f6', paddingBottom: '0.6rem' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Cliente:</span>
                    <span style={{ color: '#111827', fontSize: '14px', fontWeight: 500 }}>{normalizeName(retrievedContract.customerName) || '-'}</span>
                  </div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', borderBottom: '1px solid #f3f4f6', paddingBottom: '0.6rem' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Grupo:</span>
                    <span style={{ color: '#111827', fontSize: '14px', fontWeight: 500 }}>{retrievedContract.groupName}</span>
                  </div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', borderBottom: '1px solid #f3f4f6', paddingBottom: '0.6rem' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Valor Total:</span>
                    <span style={{ color: '#111827', fontSize: '14px', fontWeight: 500 }}>{formatCurrency(retrievedContract.totalAmount)}</span>
                  </div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', borderBottom: '1px solid #f3f4f6', paddingBottom: '0.6rem' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Status:</span>
                    <ContractStatusBadge
                      status={retrievedContract.status}
                      rawStatus={retrievedContract.rawStatus}
                      isRemappedToAwaitingPayment={retrievedContract.isRemappedToAwaitingPayment}
                    />
                  </div>
                  <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                    <span style={{ color: '#6b7280', fontSize: '13px' }}>Data Início:</span>
                    <span style={{ color: '#111827', fontSize: '14px', fontWeight: 500 }}>{formatDate(retrievedContract.contractStartDate)}</span>
                  </div>
                </div>
              </div>
            )}
          </>
        )}

        <>
          {contractNotYetImported && (
            <Alert color="blue" title="Contrato não encontrado" mb="md">
              Este contrato ainda não foi importado para o sistema. Você pode registrar seu interesse e ele será atribuído automaticamente à sua matrícula quando for importado.
            </Alert>
          )}
          {/* Matricula Selection (only for new assignments or unimported contracts) */}
          {(contractNotYetImported || (retrievedContract && !isAssignedToOther)) && userMatriculas.length >= 1 && (
            <FormField
              label={`Matrícula ${userMatriculas.length > 1 ? '(Selecione)' : ''}`}
              description={
                userMatriculas.length === 1
                  ? `A matrícula identifica você como vendedor responsável pelo contrato ${contractNumber || retrievedContract?.contractNumber || ''}.`
                  : `Selecione a matrícula que identifica você como vendedor responsável pelo contrato ${contractNumber || retrievedContract?.contractNumber || ''}.`
              }
            >
              {userMatriculas.length === 1 ? (
                <TextInput
                  value={`${userMatriculas[0].matriculaNumber} (${new Date(userMatriculas[0].startDate).toLocaleDateString('pt-BR')})`}
                  readOnly
                  disabled
                />
              ) : (
                <Select
                  placeholder="Selecione uma matrícula..."
                  value={selectedMatricula}
                  onChange={(value) => {
                    setSelectedMatricula(value || '');
                    setAssignError('');
                  }}
                  comboboxProps={{ zIndex: 2000 }}
                  data={userMatriculas.map((m) => ({
                    value: m.matriculaNumber,
                    label: `${m.matriculaNumber} - ${new Date(m.startDate).toLocaleDateString('pt-BR')}${m.endDate ? ` até ${new Date(m.endDate).toLocaleDateString('pt-BR')}` : ''
                      }${m.isOwner ? ' (Proprietário)' : ''}`
                  }))}
                />
              )}
            </FormField>
          )}
        </>
      </StandardModal>

      {/* Helper Video Modal */}
      <StandardModal
        isOpen={showHelperModal}
        onClose={() => setShowHelperModal(false)}
        title="Como Solicitar ou Atribuir um Contrato"
        size="lg"
      >
        <div style={{ position: 'relative', paddingBottom: '56.25%', height: 0, overflow: 'hidden', borderRadius: '8px' }}>
          <iframe
            src="https://www.youtube.com/embed/bKLTbMfP6Po"
            style={{ position: 'absolute', top: 0, left: 0, width: '100%', height: '100%' }}
            frameBorder="0"
            allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture"
            allowFullScreen
            title="Tutorial de Atribuição de Contratos"
          ></iframe>
        </div>
      </StandardModal>

    </Menu>
  );
};

export default MyContractsPage;
