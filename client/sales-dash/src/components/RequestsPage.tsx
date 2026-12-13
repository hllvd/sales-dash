import React, { useState, useEffect } from 'react';
import {
  Title,
  Text,
  Button,
  Table,
  Badge,
  Group,
  Tabs,
  Modal,
  TextInput,
  Select,
  Textarea,
  Alert,
  LoadingOverlay,
  Card,
  Checkbox,
  Paper,
  Stack,
} from '@mantine/core';
import { notifications } from '@mantine/notifications';
import { IconCheck, IconX, IconClock, IconPlus, IconAlertCircle, IconSend, IconListCheck } from '@tabler/icons-react';
import { apiService, ApprovalRequestItem } from '../services/apiService';
import { useResponsive } from '../hooks/useResponsive';
import Menu from './Menu';
import './RequestsPage.css';

const RequestsPage: React.FC = () => {
  const { isMobile } = useResponsive();
  const [activeTab, setActiveTab] = useState<string | null>('pending');
  const [pendingRequests, setPendingRequests] = useState<ApprovalRequestItem[]>([]);
  const [myRequests, setMyRequests] = useState<ApprovalRequestItem[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [userRole, setUserRole] = useState<string>('');

  // Reject modal state
  const [rejectModalOpen, setRejectModalOpen] = useState(false);
  const [selectedRequestId, setSelectedRequestId] = useState<number | null>(null);
  const [rejectComment, setRejectComment] = useState('');
  const [rejecting, setRejecting] = useState(false);

  // Batch actions state
  const [selectedRequestIds, setSelectedRequestIds] = useState<number[]>([]);
  const [batchApproveModalOpen, setBatchApproveModalOpen] = useState(false);
  const [batchRejectModalOpen, setBatchRejectModalOpen] = useState(false);
  const [batchRejectComment, setBatchRejectComment] = useState('');
  const [batchLoading, setBatchLoading] = useState(false);

  // New Request modal state
  const [createModalOpen, setCreateModalOpen] = useState(false);
  const [requestType, setRequestType] = useState<string>('ChangeParentEmail');
  const [parentEmail, setParentEmail] = useState('');
  const [matriculaNumber, setMatriculaNumber] = useState('');
  const [teamName, setTeamName] = useState('');
  const [wantsChangeEmail, setWantsChangeEmail] = useState(false);
  const [institutionalEmail, setInstitutionalEmail] = useState('');
  const [classificationLevels, setClassificationLevels] = useState<{ id: number; name: string }[]>([]);
  const [selectedLevelId, setSelectedLevelId] = useState<string>('');
  const [startDate, setStartDate] = useState<string>(new Date().toISOString().split('T')[0]);
  const [previousActiveLevel, setPreviousActiveLevel] = useState<{ id?: number; levelId?: number; levelName?: string } | null>(null);
  const [previousEndDate, setPreviousEndDate] = useState<string>(new Date().toISOString().split('T')[0]);
  const [submitting, setSubmitting] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);

  useEffect(() => {
    if (createModalOpen && requestType === 'RequestClassificationLevel') {
      loadClassificationData();
    }
  }, [createModalOpen, requestType]);

  const loadClassificationData = async () => {
    try {
      const res = await apiService.getClassificationLevels();
      if (res.success && res.data) {
        setClassificationLevels(res.data);
      }
      const userJson = localStorage.getItem('user');
      if (userJson) {
        const user = JSON.parse(userJson);
        if (user?.id) {
          const activeRes = await apiService.getUserActiveClassification(user.id);
          if (activeRes.success && activeRes.data) {
            setPreviousActiveLevel(activeRes.data);
          } else {
            setPreviousActiveLevel(null);
          }
        }
      }
    } catch (e) {
      console.error(e);
    }
  };

  useEffect(() => {
    const userJson = localStorage.getItem('user');
    if (userJson) {
      try {
        const user = JSON.parse(userJson);
        const role = user.role || '';
        setUserRole(role);
        if (role !== 'admin' && role !== 'superadmin') {
          setActiveTab('my-requests');
        }
      } catch (e) {
        console.error(e);
      }
    }
    loadData();
  }, []);

  const loadData = async () => {
    setLoading(true);
    setError(null);
    try {
      const [pendingRes, myRes] = await Promise.all([
        apiService.getPendingApprovalRequests().catch(() => ({ success: false, data: [] })),
        apiService.getMyApprovalRequests().catch(() => ({ success: false, data: [] })),
      ]);

      if (pendingRes.success && pendingRes.data) {
        setPendingRequests(pendingRes.data);
        const validIds = new Set(pendingRes.data.map((r: ApprovalRequestItem) => r.id));
        setSelectedRequestIds((prev) => prev.filter((id) => validIds.has(id)));
      }
      if (myRes.success && myRes.data) {
        setMyRequests(myRes.data);
      }
    } catch (err: any) {
      setError(err.message || 'Erro ao carregar solicitações.');
    } finally {
      setLoading(false);
    }
  };

  const handleToggleSelect = (id: number) => {
    setSelectedRequestIds((prev) =>
      prev.includes(id) ? prev.filter((item) => item !== id) : [...prev, id]
    );
  };

  const handleToggleSelectAll = () => {
    if (selectedRequestIds.length === pendingRequests.length) {
      setSelectedRequestIds([]);
    } else {
      setSelectedRequestIds(pendingRequests.map((r) => r.id));
    }
  };

  const handleClearSelection = () => {
    setSelectedRequestIds([]);
  };

  const handleConfirmBatchApprove = async () => {
    if (selectedRequestIds.length === 0) return;
    setBatchLoading(true);
    try {
      const res = await apiService.resolveBatchApprovalRequests({
        requestIds: selectedRequestIds,
        action: 'Approved',
      });
      setBatchApproveModalOpen(false);
      setSelectedRequestIds([]);
      if (res.data) {
        const { successCount, failureCount } = res.data;
        if (failureCount === 0) {
          notifications.show({
            title: 'Sucesso',
            message: `${successCount} ${successCount === 1 ? 'solicitação aprovada' : 'solicitações aprovadas'} com sucesso.`,
            color: 'green',
          });
        } else if (successCount > 0) {
          notifications.show({
            title: 'Atenção',
            message: `${successCount} aprovadas com sucesso, mas ${failureCount} apresentaram erro.`,
            color: 'orange',
          });
        } else {
          notifications.show({
            title: 'Erro',
            message: `Falha ao aprovar ${failureCount} solicitações selecionadas.`,
            color: 'red',
          });
        }
      }
      await loadData();
    } catch (err: any) {
      notifications.show({
        title: 'Erro',
        message: err.message || 'Erro ao aprovar solicitações em lote.',
        color: 'red',
      });
    } finally {
      setBatchLoading(false);
    }
  };

  const handleConfirmBatchReject = async () => {
    if (selectedRequestIds.length === 0) return;
    setBatchLoading(true);
    try {
      const res = await apiService.resolveBatchApprovalRequests({
        requestIds: selectedRequestIds,
        action: 'Rejected',
        comment: batchRejectComment.trim() || undefined,
      });
      setBatchRejectModalOpen(false);
      setSelectedRequestIds([]);
      setBatchRejectComment('');
      if (res.data) {
        const { successCount, failureCount } = res.data;
        if (failureCount === 0) {
          notifications.show({
            title: 'Sucesso',
            message: `${successCount} ${successCount === 1 ? 'solicitação rejeitada' : 'solicitações rejeitadas'}.`,
            color: 'green',
          });
        } else if (successCount > 0) {
          notifications.show({
            title: 'Atenção',
            message: `${successCount} rejeitadas, mas ${failureCount} apresentaram erro.`,
            color: 'orange',
          });
        } else {
          notifications.show({
            title: 'Erro',
            message: `Falha ao rejeitar ${failureCount} solicitações selecionadas.`,
            color: 'red',
          });
        }
      }
      await loadData();
    } catch (err: any) {
      notifications.show({
        title: 'Erro',
        message: err.message || 'Erro ao rejeitar solicitações em lote.',
        color: 'red',
      });
    } finally {
      setBatchLoading(false);
    }
  };

  const handleApprove = async (id: number) => {
    setLoading(true);
    try {
      await apiService.resolveApprovalRequest(id, { action: 'Approved' });
      await loadData();
    } catch (err: any) {
      setError(err.message || 'Erro ao aprovar solicitação.');
    } finally {
      setLoading(false);
    }
  };

  const handleOpenRejectModal = (id: number) => {
    setSelectedRequestId(id);
    setRejectComment('');
    setRejectModalOpen(true);
  };

  const handleConfirmReject = async () => {
    if (!selectedRequestId) return;
    setRejecting(true);
    try {
      await apiService.resolveApprovalRequest(selectedRequestId, {
        action: 'Rejected',
        comment: rejectComment,
      });
      setRejectModalOpen(false);
      await loadData();
    } catch (err: any) {
      setError(err.message || 'Erro ao rejeitar solicitação.');
    } finally {
      setRejecting(false);
    }
  };

  const handleLater = async (id: number) => {
    setLoading(true);
    try {
      await apiService.resolveApprovalRequest(id, { action: 'Later' });
      await loadData();
    } catch (err: any) {
      setError(err.message || 'Erro ao adiar solicitação.');
    } finally {
      setLoading(false);
    }
  };

  const handleCreateRequest = async () => {
    setCreateError(null);
    setSubmitting(true);
    try {
      let payloadJson = '{}';
      if (requestType === 'ChangeParentEmail') {
        const trimmedEmail = parentEmail.trim();
        if (!trimmedEmail) {
          setCreateError('O e-mail do novo superior é obrigatório.');
          setSubmitting(false);
          return;
        }
        const emailRegex = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
        if (!emailRegex.test(trimmedEmail)) {
          setCreateError('Formato de e-mail inválido.');
          setSubmitting(false);
          return;
        }
        payloadJson = JSON.stringify({ newParentEmail: trimmedEmail });
      } else if (requestType === 'RequestAdminRole') {
        payloadJson = JSON.stringify({});
      } else if (requestType === 'CreateTeam') {
        const trimmedName = teamName.trim();
        if (!trimmedName) {
          setCreateError('O nome da equipe é obrigatório.');
          setSubmitting(false);
          return;
        }

        const payload: { teamName: string; newEmail?: string } = { teamName: trimmedName };

        if (wantsChangeEmail) {
          const trimmedEmail = institutionalEmail.trim().toLowerCase();
          if (!trimmedEmail) {
            setCreateError('O e-mail institucional é obrigatório quando a opção de alteração de e-mail está selecionada.');
            setSubmitting(false);
            return;
          }
          if (!/^[^@\s]+@autorizadoademicon\.com\.br$/.test(trimmedEmail)) {
            setCreateError('O e-mail institucional deve ter o domínio @autorizadoademicon.com.br.');
            setSubmitting(false);
            return;
          }
          payload.newEmail = trimmedEmail;
        }

        payloadJson = JSON.stringify(payload);
      } else if (requestType === 'RequestClassificationLevel') {
        if (!selectedLevelId) {
          setCreateError('O nível de classificação é obrigatório.');
          setSubmitting(false);
          return;
        }
        if (!startDate) {
          setCreateError('A data de início é obrigatória.');
          setSubmitting(false);
          return;
        }
        const levelObj = classificationLevels.find((l) => String(l.id) === String(selectedLevelId));
        payloadJson = JSON.stringify({
          levelId: Number(selectedLevelId),
          levelName: levelObj?.name || '',
          startDate: startDate,
          previousLevelId: previousActiveLevel?.levelId || null,
          previousLevelName: previousActiveLevel?.levelName || null,
          previousEndDate: previousActiveLevel ? (previousEndDate || startDate) : null,
        });
      } else {
        const trimmedMatricula = matriculaNumber.trim();
        if (!trimmedMatricula) {
          setCreateError('O número da matrícula é obrigatório.');
          setSubmitting(false);
          return;
        }
        if (!/^\d+$/.test(trimmedMatricula)) {
          setCreateError('A matrícula deve conter apenas números.');
          setSubmitting(false);
          return;
        }
        payloadJson = JSON.stringify({ matriculaNumber: trimmedMatricula });
      }

      await apiService.createApprovalRequest({
        requestType,
        payloadJson,
      });

      setCreateModalOpen(false);
      setParentEmail('');
      setMatriculaNumber('');
      setTeamName('');
      setWantsChangeEmail(false);
      setInstitutionalEmail('');
      setSelectedLevelId('');
      await loadData();
    } catch (err: any) {
      setCreateError(err.message || 'Erro ao criar solicitação.');
    } finally {
      setSubmitting(false);
    }
  };

  const formatRequestType = (type: string) => {
    switch (type) {
      case 'ChangeParentEmail':
        return 'Alteração de Superior (ParentEmail)';
      case 'RequestMatricula':
        return 'Nova Matrícula (Usuário)';
      case 'AdminRequestMatricula':
        return 'Criação de Matrícula (Admin / Proprietário)';
      case 'RequestAdminRole':
        return 'Solicitação de Perfil Administrador (Role Admin)';
      case 'CreateTeam':
        return 'Criar Equipe (Guimel)';
      case 'RequestClassificationLevel':
        return 'Solicitação de Nível de Classificação';
      case 'RequestContractTransfer':
        return 'Solicitação de Atribuição de Contrato';
      default:
        return type;
    }
  };

  const formatPayload = (type: string, jsonStr: string) => {
    try {
      const parsed = JSON.parse(jsonStr);
      if (type === 'ChangeParentEmail') {
        return `Novo Superior: ${parsed.newParentEmail || parsed.NewParentEmail}`;
      }
      if (type === 'RequestMatricula' || type === 'AdminRequestMatricula') {
        return `Matrícula: ${parsed.matriculaNumber || parsed.MatriculaNumber}`;
      }
      if (type === 'RequestAdminRole') {
        return 'Solicitação de perfil Administrador';
      }
      if (type === 'CreateTeam') {
        const team = parsed.teamName || parsed.TeamName;
        const newEmail = parsed.newEmail || parsed.NewEmail;
        if (newEmail) {
          return `Nome da Equipe: ${team} | Novo E-mail Institucional: ${newEmail}`;
        }
        return `Nome da Equipe: ${team}`;
      }
      if (type === 'RequestClassificationLevel') {
        const levelName = parsed.levelName || parsed.LevelName || `ID ${parsed.levelId || parsed.LevelId}`;
        const start = parsed.startDate || parsed.StartDate;
        const formattedStart = start ? new Date(start).toLocaleDateString('pt-BR') : '';
        let details = `Nível: ${levelName} | Início: ${formattedStart}`;
        if (parsed.previousLevelName || parsed.PreviousLevelName) {
          const prevName = parsed.previousLevelName || parsed.PreviousLevelName;
          const prevEnd = parsed.previousEndDate || parsed.PreviousEndDate;
          const formattedEnd = prevEnd ? new Date(prevEnd).toLocaleDateString('pt-BR') : '';
          details += ` | Nível Anterior: ${prevName} (Fim: ${formattedEnd})`;
        }
        return details;
      }
      if (type === 'RequestContractTransfer') {
        const contractNum = parsed.contractNumber || parsed.ContractNumber;
        const currentOwner = parsed.currentUserName || parsed.CurrentUserName;
        return `Contrato: ${contractNum}${currentOwner ? ` | Dono atual: ${currentOwner}` : ''}`;
      }
      return jsonStr;
    } catch {
      return jsonStr;
    }
  };

  const renderStatusBadge = (status: string) => {
    switch (status) {
      case 'Approved':
        return <Badge color="green" variant="filled">Aprovado</Badge>;
      case 'Rejected':
        return <Badge color="red" variant="filled">Rejeitado</Badge>;
      case 'Pending':
        return <Badge color="yellow" variant="filled">Pendente</Badge>;
      default:
        return <Badge color="gray">{status}</Badge>;
    }
  };

  const isApprover = userRole === 'admin' || userRole === 'superadmin';
  const showBatchSelection = pendingRequests.length > 3;

  return (
    <Menu>
      <div className="requests-container">
        <div className="requests-header">
          <div>
            <Title order={2} size="h2">
              Central de Solicitações
            </Title>
            <p className="requests-subtitle">
              Gerencie e acompanhe solicitações de alteração de dados e matrículas.
            </p>
          </div>
          <Button
            leftSection={<IconPlus size={18} />}
            color="red"
            onClick={() => setCreateModalOpen(true)}
          >
            Nova Solicitação
          </Button>
        </div>

      {error && (
        <Alert icon={<IconAlertCircle size={16} />} title="Erro" color="red" mb="md" withCloseButton onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      <Card className="requests-card" style={{ position: 'relative' }}>
        <LoadingOverlay visible={loading} />

        <Tabs value={activeTab} onChange={setActiveTab}>
          <Tabs.List mb="md">
            {isApprover && (
              <Tabs.Tab value="pending" rightSection={pendingRequests.length > 0 ? <Badge size="xs" circle color="red">{pendingRequests.length}</Badge> : null}>
                Solicitações Pendentes
              </Tabs.Tab>
            )}
            <Tabs.Tab value="my-requests">
              Minhas Solicitações
            </Tabs.Tab>
          </Tabs.List>

          {isApprover && (
            <Tabs.Panel value="pending">
              {pendingRequests.length === 0 ? (
                <Text size="sm" c="dimmed" py="xl" ta="center">
                  Nenhuma solicitação pendente para aprovação.
                </Text>
              ) : (
                <div className="requests-table-container">
                  {showBatchSelection && selectedRequestIds.length > 0 && (
                    <Paper
                      p="sm"
                      mb="md"
                      withBorder
                      style={{
                        backgroundColor: '#f8f9fa',
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        flexWrap: 'wrap',
                        gap: '8px',
                      }}
                    >
                      <Group gap="sm">
                        <IconListCheck size={18} color="#228be6" />
                        <Text size="sm" fw={500}>
                          {selectedRequestIds.length} {selectedRequestIds.length === 1 ? 'solicitação selecionada' : 'solicitações selecionadas'}
                        </Text>
                      </Group>
                      <Group gap="xs">
                        <Button
                          size="xs"
                          color="teal"
                          leftSection={<IconCheck size={14} />}
                          onClick={() => setBatchApproveModalOpen(true)}
                        >
                          Aceitar Selecionadas
                        </Button>
                        <Button
                          size="xs"
                          color="red"
                          variant="light"
                          leftSection={<IconX size={14} />}
                          onClick={() => {
                            setBatchRejectComment('');
                            setBatchRejectModalOpen(true);
                          }}
                        >
                          Rejeitar Selecionadas
                        </Button>
                        <Button
                          size="xs"
                          variant="subtle"
                          color="gray"
                          onClick={handleClearSelection}
                        >
                          Desmarcar todas
                        </Button>
                      </Group>
                    </Paper>
                  )}

                  {isMobile ? (
                    <Stack gap="sm" data-testid="requests-pending-mobile-list">
                      {pendingRequests.map((req) => (
                        <Paper key={req.id} withBorder radius="md" p="sm" shadow="xs" style={{ backgroundColor: '#ffffff' }}>
                          <Stack gap={6}>
                            <Group justify="space-between" align="flex-start" wrap="wrap" gap="xs">
                              <Group gap="xs" wrap="nowrap">
                                {showBatchSelection && (
                                  <Checkbox
                                    checked={selectedRequestIds.includes(req.id)}
                                    onChange={() => handleToggleSelect(req.id)}
                                    aria-label={`Selecionar solicitação ${req.id}`}
                                  />
                                )}
                                <div>
                                  <Text fw={600} size="sm">{req.requesterName}</Text>
                                  <Text size="xs" c="dimmed" style={{ overflowWrap: 'anywhere' }}>{req.requesterEmail}</Text>
                                </div>
                              </Group>
                              <Badge color="blue" variant="light">
                                {formatRequestType(req.requestType)}
                              </Badge>
                            </Group>
                            <Text size="sm" c="dark">
                              {formatPayload(req.requestType, req.payloadJson)}
                            </Text>
                            <Text size="xs" c="dimmed">
                              {new Date(req.createdAt).toLocaleDateString('pt-BR', {
                                day: '2-digit',
                                month: '2-digit',
                                year: 'numeric',
                                hour: '2-digit',
                                minute: '2-digit',
                              })}
                            </Text>
                            <Group gap="xs" mt={4}>
                              <Button
                                size="sm"
                                color="teal"
                                variant="light"
                                leftSection={<IconCheck size={14} />}
                                onClick={() => handleApprove(req.id)}
                                style={{ flex: 1, minHeight: 40 }}
                              >
                                Sim
                              </Button>
                              <Button
                                size="sm"
                                color="red"
                                variant="light"
                                leftSection={<IconX size={14} />}
                                onClick={() => handleOpenRejectModal(req.id)}
                                style={{ flex: 1, minHeight: 40 }}
                              >
                                Não
                              </Button>
                              <Button
                                size="sm"
                                color="gray"
                                variant="subtle"
                                leftSection={<IconClock size={14} />}
                                onClick={() => handleLater(req.id)}
                                style={{ minHeight: 40 }}
                              >
                                Depois
                              </Button>
                            </Group>
                          </Stack>
                        </Paper>
                      ))}
                    </Stack>
                  ) : (
                  <Table striped highlightOnHover>
                    <Table.Thead>
                      <Table.Tr>
                        {showBatchSelection && (
                          <Table.Th style={{ width: '40px' }}>
                            <Checkbox
                              checked={selectedRequestIds.length === pendingRequests.length && pendingRequests.length > 0}
                              indeterminate={selectedRequestIds.length > 0 && selectedRequestIds.length < pendingRequests.length}
                              onChange={handleToggleSelectAll}
                              aria-label="Selecionar todas as solicitações"
                            />
                          </Table.Th>
                        )}
                        <Table.Th>Solicitante</Table.Th>
                        <Table.Th>Tipo</Table.Th>
                        <Table.Th>Detalhes</Table.Th>
                        <Table.Th>Data</Table.Th>
                        <Table.Th style={{ textAlign: 'right', width: '250px', minWidth: '250px' }}>Ações</Table.Th>
                      </Table.Tr>
                    </Table.Thead>
                    <Table.Tbody>
                      {pendingRequests.map((req) => (
                        <Table.Tr key={req.id}>
                          {showBatchSelection && (
                            <Table.Td>
                              <Checkbox
                                checked={selectedRequestIds.includes(req.id)}
                                onChange={() => handleToggleSelect(req.id)}
                                aria-label={`Selecionar solicitação ${req.id}`}
                              />
                            </Table.Td>
                          )}
                          <Table.Td>
                            <Text fw={500} size="sm">{req.requesterName}</Text>
                            <Text size="xs" c="dimmed">{req.requesterEmail}</Text>
                          </Table.Td>
                          <Table.Td>
                            <Badge color="blue" variant="light">
                              {formatRequestType(req.requestType)}
                            </Badge>
                          </Table.Td>
                          <Table.Td>
                            <span className="payload-details">
                              {formatPayload(req.requestType, req.payloadJson)}
                            </span>
                          </Table.Td>
                          <Table.Td>
                            <Text size="xs">
                              {new Date(req.createdAt).toLocaleDateString('pt-BR', {
                                day: '2-digit',
                                month: '2-digit',
                                year: 'numeric',
                                hour: '2-digit',
                                minute: '2-digit',
                              })}
                            </Text>
                          </Table.Td>
                          <Table.Td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                            <Group justify="flex-end" gap="xs" wrap="nowrap">
                              <Button
                                size="xs"
                                color="teal"
                                variant="light"
                                leftSection={<IconCheck size={14} />}
                                onClick={() => handleApprove(req.id)}
                              >
                                Sim
                              </Button>
                              <Button
                                size="xs"
                                color="red"
                                variant="light"
                                leftSection={<IconX size={14} />}
                                onClick={() => handleOpenRejectModal(req.id)}
                              >
                                Não
                              </Button>
                              <Button
                                size="xs"
                                color="gray"
                                variant="subtle"
                                leftSection={<IconClock size={14} />}
                                onClick={() => handleLater(req.id)}
                              >
                                Depois
                              </Button>
                            </Group>
                          </Table.Td>
                        </Table.Tr>
                      ))}
                    </Table.Tbody>
                  </Table>
                  )}
                </div>
              )}
            </Tabs.Panel>
          )}

          <Tabs.Panel value="my-requests">
            {myRequests.length === 0 ? (
              <Text size="sm" c="dimmed" py="xl" ta="center">
                Você ainda não realizou nenhuma solicitação.
              </Text>
            ) : (
              <div className="requests-table-container">
                <Table striped highlightOnHover>
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th>Tipo</Table.Th>
                    <Table.Th>Detalhes</Table.Th>
                    <Table.Th>Status</Table.Th>
                    <Table.Th>Aprovador / Comentário</Table.Th>
                    <Table.Th>Data</Table.Th>
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {myRequests.map((req) => (
                    <Table.Tr key={req.id}>
                      <Table.Td>
                        <Badge color="blue" variant="light">
                          {formatRequestType(req.requestType)}
                        </Badge>
                      </Table.Td>
                      <Table.Td>
                        <span className="payload-details">
                          {formatPayload(req.requestType, req.payloadJson)}
                        </span>
                      </Table.Td>
                      <Table.Td>{renderStatusBadge(req.status)}</Table.Td>
                      <Table.Td>
                        {req.approverName && (
                          <Text size="xs" fw={500}>{req.approverName}</Text>
                        )}
                        {req.approverComment && (
                          <Text size="xs" c="dimmed">{req.approverComment}</Text>
                        )}
                        {!req.approverName && !req.approverComment && (
                          <Text size="xs" c="dimmed">-</Text>
                        )}
                      </Table.Td>
                      <Table.Td>
                        <Text size="xs">
                          {new Date(req.createdAt).toLocaleDateString('pt-BR', {
                            day: '2-digit',
                            month: '2-digit',
                            year: 'numeric',
                          })}
                        </Text>
                      </Table.Td>
                    </Table.Tr>
                  ))}
                </Table.Tbody>
              </Table>
            </div>
          )}
          </Tabs.Panel>
        </Tabs>
      </Card>

      {/* Batch Approve Modal */}
      <Modal
        opened={batchApproveModalOpen}
        onClose={() => setBatchApproveModalOpen(false)}
        title={<Title order={3} style={{ color: '#1c1c1e', fontWeight: 700 }}>Aprovar Solicitações em Massa</Title>}
        centered
      >
        <Text size="sm" mb="lg">
          Deseja aprovar as <strong>{selectedRequestIds.length}</strong> solicitações selecionadas de uma vez?
        </Text>
        <Group justify="flex-end">
          <Button variant="default" onClick={() => setBatchApproveModalOpen(false)} disabled={batchLoading}>
            Cancelar
          </Button>
          <Button color="teal" loading={batchLoading} onClick={handleConfirmBatchApprove}>
            Confirmar Aprovação
          </Button>
        </Group>
      </Modal>

      {/* Batch Reject Modal */}
      <Modal
        opened={batchRejectModalOpen}
        onClose={() => setBatchRejectModalOpen(false)}
        title={<Title order={3} style={{ color: '#1c1c1e', fontWeight: 700 }}>Rejeitar Solicitações em Massa</Title>}
        centered
      >
        <Text size="sm" mb="md">
          Deseja rejeitar as <strong>{selectedRequestIds.length}</strong> solicitações selecionadas?
        </Text>
        <Textarea
          placeholder="Motivo da rejeição em massa (opcional)"
          value={batchRejectComment}
          onChange={(e) => setBatchRejectComment(e.target.value)}
          mb="md"
        />
        <Group justify="flex-end">
          <Button variant="default" onClick={() => setBatchRejectModalOpen(false)} disabled={batchLoading}>
            Cancelar
          </Button>
          <Button color="red" loading={batchLoading} onClick={handleConfirmBatchReject}>
            Confirmar Rejeição
          </Button>
        </Group>
      </Modal>

      {/* Reject Modal */}
      <Modal
        opened={rejectModalOpen}
        onClose={() => setRejectModalOpen(false)}
        title={<Title order={3} style={{ color: '#1c1c1e', fontWeight: 700 }}>Rejeitar Solicitação</Title>}
        centered
      >
        <Text size="sm" mb="md">
          Por favor, informe um motivo para a rejeição da solicitação (opcional):
        </Text>
        <Textarea
          placeholder="Ex: Matrícula inválida ou e-mail incorreto"
          value={rejectComment}
          onChange={(e) => setRejectComment(e.target.value)}
          mb="md"
        />
        <Group justify="flex-end">
          <Button variant="default" onClick={() => setRejectModalOpen(false)}>
            Cancelar
          </Button>
          <Button color="red" loading={rejecting} onClick={handleConfirmReject}>
            Confirmar Rejeição
          </Button>
        </Group>
      </Modal>

      {/* Create Request Modal */}
      <Modal
        opened={createModalOpen}
        onClose={() => {
          setCreateModalOpen(false);
          setWantsChangeEmail(false);
          setInstitutionalEmail('');
          setCreateError(null);
        }}
        title={<Title order={3} style={{ color: '#1c1c1e', fontWeight: 700 }}>Criar Nova Solicitação</Title>}
        centered
      >
        {createError && (
          <Alert icon={<IconAlertCircle size={16} />} color="red" mb="md">
            {createError}
          </Alert>
        )}

        <Select
          label="Tipo de Solicitação"
          data={[
            { value: 'ChangeParentEmail', label: 'Alteração de Superior (E-mail)' },
            { value: 'RequestMatricula', label: 'Solicitar o uso da matrícula do gestor' },
            { value: 'CreateTeam', label: 'Eu sou Guimel agora, quero criar minha equipe' },
            ...((userRole === 'user' || userRole === 'admin')
              ? [
                  { value: 'RequestClassificationLevel', label: 'Solicitação de Nível de Classificação' },
                  { value: 'AdminRequestMatricula', label: 'Solicitação de Matrícula (Proprietário)' }
                ]
              : []),
            ...(userRole !== 'admin' && userRole !== 'superadmin'
              ? [{ value: 'RequestAdminRole', label: 'Solicitação de Perfil Administrador (Role Admin)' }]
              : []),
          ]}
          value={requestType}
          onChange={(val) => setRequestType(val || 'ChangeParentEmail')}
          mb="md"
        />

        {requestType === 'ChangeParentEmail' ? (
          <TextInput
            label="E-mail do Novo Superior"
            placeholder="superior@exemplo.com"
            required
            value={parentEmail}
            onChange={(e) => setParentEmail(e.target.value)}
            mb="md"
          />
        ) : requestType === 'RequestAdminRole' ? (
          <Text size="sm" c="dimmed" mb="md">
            Esta solicitação será enviada para aprovação do seu superior direto ou de um SuperAdmin.
          </Text>
        ) : requestType === 'CreateTeam' ? (
          <>
            <TextInput
              label="Nome da Equipe"
              placeholder="Ex: Equipe Comercial SP"
              required
              value={teamName}
              onChange={(e) => setTeamName(e.target.value)}
              mb="md"
            />
            <Checkbox
              label="Quero mudar meu email para o institucional"
              checked={wantsChangeEmail}
              onChange={(e) => setWantsChangeEmail(e.currentTarget.checked)}
              mb="md"
            />
            {wantsChangeEmail && (
              <TextInput
                label="Novo E-mail Institucional"
                placeholder="nome@autorizadoademicon.com.br"
                required
                value={institutionalEmail}
                onChange={(e) => setInstitutionalEmail(e.target.value)}
                mb="md"
              />
            )}
            <Text size="sm" c="dimmed" mb="md">
              Ao ser aprovado, a equipe será criada, você se tornará proprietário dela e seu perfil será alterado para Administrador.
              {wantsChangeEmail && ' Seu e-mail de acesso também será atualizado para o e-mail institucional informado.'}
            </Text>
          </>
        ) : requestType === 'RequestClassificationLevel' ? (
          <>
            <Select
              label="Nível de Classificação Desejado"
              placeholder="Selecione um nível"
              required
              data={classificationLevels.map((l) => ({ value: String(l.id), label: l.name }))}
              value={selectedLevelId}
              onChange={(val) => setSelectedLevelId(val || '')}
              mb="md"
            />
            <TextInput
              label="Data de Início"
              type="date"
              required
              value={startDate}
              onChange={(e) => {
                const val = e.target.value;
                setStartDate(val);
                if (previousActiveLevel) {
                  setPreviousEndDate(val);
                }
              }}
              mb="md"
            />
            {previousActiveLevel && (
              <TextInput
                label={`Data de Término do Nível Anterior (${previousActiveLevel.levelName})`}
                type="date"
                required
                value={previousEndDate}
                onChange={(e) => setPreviousEndDate(e.target.value)}
                mb="md"
              />
            )}
          </>
        ) : (
          <TextInput
            label="Número da Matrícula"
            placeholder="Ex: 123456"
            required
            value={matriculaNumber}
            onChange={(e) => setMatriculaNumber(e.target.value.replace(/\D/g, ''))}
            mb="md"
          />
        )}

        <Group justify="flex-end">
          <Button variant="default" onClick={() => setCreateModalOpen(false)}>
            Cancelar
          </Button>
          <Button color="red" leftSection={<IconSend size={16} />} loading={submitting} onClick={handleCreateRequest}>
            Enviar Solicitação
          </Button>
        </Group>
      </Modal>
    </div>
    </Menu>
  );
};

export default RequestsPage;
