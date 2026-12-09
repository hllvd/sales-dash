import React, { useState, useEffect, useCallback } from 'react';
import {
  Title,
  Button,
  Group,
  Text,
  TextInput,
  Textarea,
  Alert,
  Stack,
  Table,
  Modal,
  Switch,
  Loader,
  Paper,
  Badge,
  ActionIcon,
  Code,
  Tooltip,
} from '@mantine/core';
import {
  IconFlag,
  IconPlus,
  IconEdit,
  IconTrash,
  IconAlertTriangle,
  IconInfoCircle,
} from '@tabler/icons-react';
import Menu from '../Menu';
import { apiService, FeatureFlagDto } from '../../services/apiService';
import { KNOWN_FEATURE_FLAGS, KnownFeatureFlagDefinition } from '../../constants/featureFlags';
import { useFeatureFlags } from '../../contexts/FeatureFlagsContext';
import { toast } from '../../utils/toast';

const KEY_REGEX = /^[a-z0-9][a-z0-9_-]*$/;

function formatDateTime(dateStr?: string | null): string {
  if (!dateStr) return '—';
  try {
    const d = new Date(dateStr);
    if (isNaN(d.getTime())) return dateStr;
    return d.toLocaleString('pt-BR');
  } catch {
    return dateStr;
  }
}

export const FeatureFlagsTool: React.FC = () => {
  const { refreshFeatureFlags } = useFeatureFlags();
  const [flags, setFlags] = useState<FeatureFlagDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [togglingId, setTogglingId] = useState<number | null>(null);

  // Create/Edit Modal
  const [modalOpened, setModalOpened] = useState(false);
  const [editingFlag, setEditingFlag] = useState<FeatureFlagDto | null>(null);
  const [formKey, setFormKey] = useState('');
  const [formName, setFormName] = useState('');
  const [formDescription, setFormDescription] = useState('');
  const [formIsEnabled, setFormIsEnabled] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  // Delete Confirmation Modal
  const [flagToDelete, setFlagToDelete] = useState<FeatureFlagDto | null>(null);
  const [deleting, setDeleting] = useState(false);

  const loadFlags = useCallback(async () => {
    try {
      setLoading(true);
      setError(null);
      const response = await apiService.getAdminFeatureFlags();
      if (response.success && response.data) {
        setFlags(response.data);
      } else {
        setError(response.message || 'Erro ao carregar feature flags');
      }
    } catch (err: any) {
      setError(err.message || 'Erro ao carregar feature flags');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadFlags();
  }, [loadFlags]);

  const openCreateModal = (preset?: KnownFeatureFlagDefinition) => {
    setEditingFlag(null);
    setFormKey(preset?.key || '');
    setFormName(preset?.name || '');
    setFormDescription(preset?.description || '');
    setFormIsEnabled(false);
    setFormError(null);
    setModalOpened(true);
  };

  const openEditModal = (flag: FeatureFlagDto) => {
    setEditingFlag(flag);
    setFormKey(flag.key);
    setFormName(flag.name);
    setFormDescription(flag.description || '');
    setFormIsEnabled(flag.isEnabled);
    setFormError(null);
    setModalOpened(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setFormError(null);

    const normalizedKey = formKey.trim().toLowerCase();
    const trimmedName = formName.trim();

    if (!editingFlag) {
      if (!normalizedKey) {
        setFormError('A chave é obrigatória.');
        return;
      }
      if (!KEY_REGEX.test(normalizedKey)) {
        setFormError('A chave deve conter apenas letras minúsculas, números, "-" ou "_" e começar com letra ou número.');
        return;
      }
    }

    if (!trimmedName) {
      setFormError('O nome é obrigatório.');
      return;
    }

    try {
      setSaving(true);
      if (editingFlag) {
        const res = await apiService.updateFeatureFlag(editingFlag.id, {
          name: trimmedName,
          description: formDescription.trim() || null,
          isEnabled: formIsEnabled,
        });
        if (!res.success) {
          throw new Error(res.message || 'Erro ao atualizar feature flag');
        }
        toast.success('Feature flag atualizada com sucesso!');
      } else {
        const res = await apiService.createFeatureFlag({
          key: normalizedKey,
          name: trimmedName,
          description: formDescription.trim() || null,
          isEnabled: formIsEnabled,
        });
        if (!res.success) {
          throw new Error(res.message || 'Erro ao criar feature flag');
        }
        toast.success('Feature flag criada com sucesso!');
      }

      setModalOpened(false);
      await Promise.all([loadFlags(), refreshFeatureFlags()]);
    } catch (err: any) {
      setFormError(err.message || 'Falha ao salvar feature flag');
    } finally {
      setSaving(false);
    }
  };

  const handleToggle = async (flag: FeatureFlagDto) => {
    try {
      setTogglingId(flag.id);
      const res = await apiService.toggleFeatureFlag(flag.id);
      if (res.success && res.data) {
        setFlags((prev) => prev.map((f) => (f.id === flag.id ? res.data! : f)));
        await refreshFeatureFlags();
        toast.success(
          `Flag "${flag.name}" ${res.data.isEnabled ? 'ativada' : 'desativada'}.`
        );
      }
    } catch (err: any) {
      toast.error(err.message || 'Erro ao alternar feature flag');
    } finally {
      setTogglingId(null);
    }
  };

  const handleDeleteConfirm = async () => {
    if (!flagToDelete) return;
    try {
      setDeleting(true);
      const res = await apiService.deleteFeatureFlag(flagToDelete.id);
      if (!res.success) {
        throw new Error(res.message || 'Erro ao remover feature flag');
      }
      toast.success(`Feature flag "${flagToDelete.name}" removida.`);
      setFlagToDelete(null);
      await Promise.all([loadFlags(), refreshFeatureFlags()]);
    } catch (err: any) {
      toast.error(err.message || 'Erro ao remover feature flag');
    } finally {
      setDeleting(false);
    }
  };

  const existingKeys = new Set(flags.map((f) => f.key));
  const missingKnownFlags = KNOWN_FEATURE_FLAGS.filter((k) => !existingKeys.has(k.key));
  const enabledCount = flags.filter((f) => f.isEnabled).length;

  return (
    <Menu>
      <div style={{ maxWidth: '1200px', margin: '0 auto', padding: '24px 16px' }}>
        <Stack gap="lg">
          <Group justify="space-between" align="flex-start">
            <div>
              <Group gap="xs" align="center">
                <IconFlag size={26} color="#dc2626" />
                <Title order={2}>Feature Flags</Title>
                <Badge color="blue" variant="light" size="lg">
                  {enabledCount} ativa{enabledCount === 1 ? '' : 's'} / {flags.length} total
                </Badge>
              </Group>
              <Text c="dimmed" size="sm" mt="xs">
                Controle global de funcionalidades do sistema. Flags não cadastradas permanecem desativadas (false) por padrão.
              </Text>
            </div>

            <Button leftSection={<IconPlus size={16} />} onClick={() => openCreateModal()}>
              Nova Feature Flag
            </Button>
          </Group>

          <Alert icon={<IconInfoCircle size={16} />} color="blue" variant="light">
            O SuperAdmin sempre visualiza todas as funcionalidades independentemente do estado das flags.
            As configurações abaixo controlam a visibilidade para os demais usuários em nível global.
          </Alert>

          {missingKnownFlags.length > 0 && (
            <Paper withBorder p="md" radius="md">
              <Stack gap="xs">
                <Text fw={600} size="sm">
                  Chaves reconhecidas pelo sistema ainda não cadastradas:
                </Text>
                <Group gap="xs">
                  {missingKnownFlags.map((preset) => (
                    <Button
                      key={preset.key}
                      size="xs"
                      variant="light"
                      leftSection={<IconPlus size={14} />}
                      onClick={() => openCreateModal(preset)}
                    >
                      Cadastrar {preset.key} ({preset.name})
                    </Button>
                  ))}
                </Group>
              </Stack>
            </Paper>
          )}

          {error && (
            <Alert icon={<IconAlertTriangle size={16} />} title="Erro" color="red">
              {error}
            </Alert>
          )}

          <Paper withBorder radius="md" p="md">
            {loading ? (
              <Group justify="center" py="xl">
                <Loader size="md" />
              </Group>
            ) : flags.length === 0 ? (
              <Stack align="center" py="xl" gap="xs">
                <Text c="dimmed" fw={500}>
                  Nenhuma feature flag cadastrada no momento.
                </Text>
                <Text c="dimmed" size="sm">
                  Todas as funcionalidades protegidas por feature flags estão desativadas por padrão para usuários comuns.
                </Text>
                <Button mt="sm" leftSection={<IconPlus size={16} />} onClick={() => openCreateModal()}>
                  Criar primeira flag
                </Button>
              </Stack>
            ) : (
              <Table striped highlightOnHover verticalSpacing="sm">
                <Table.Thead>
                  <Table.Tr>
                    <Table.Th>Chave</Table.Th>
                    <Table.Th>Nome</Table.Th>
                    <Table.Th>Descrição</Table.Th>
                    <Table.Th>Status Global</Table.Th>
                    <Table.Th>Atualizado em</Table.Th>
                    <Table.Th style={{ textAlign: 'right' }}>Ações</Table.Th>
                  </Table.Tr>
                </Table.Thead>
                <Table.Tbody>
                  {flags.map((flag) => (
                    <Table.Tr key={flag.id}>
                      <Table.Td>
                        <Code>{flag.key}</Code>
                      </Table.Td>
                      <Table.Td>
                        <Text fw={500} size="sm">
                          {flag.name}
                        </Text>
                      </Table.Td>
                      <Table.Td>
                        <Text size="sm" c="dimmed">
                          {flag.description || '—'}
                        </Text>
                      </Table.Td>
                      <Table.Td>
                        <Group gap="xs">
                          <Switch
                            checked={flag.isEnabled}
                            disabled={togglingId === flag.id}
                            onChange={() => handleToggle(flag)}
                            aria-label={`Alternar ${flag.key}`}
                          />
                          <Badge color={flag.isEnabled ? 'green' : 'gray'} variant="light">
                            {flag.isEnabled ? 'Ativa' : 'Inativa'}
                          </Badge>
                        </Group>
                      </Table.Td>
                      <Table.Td>
                        <Text size="xs" c="dimmed">
                          {formatDateTime(flag.updatedAt)}
                        </Text>
                      </Table.Td>
                      <Table.Td>
                        <Group gap="xs" justify="flex-end">
                          <Tooltip label="Editar">
                            <ActionIcon
                              variant="subtle"
                              color="blue"
                              onClick={() => openEditModal(flag)}
                              aria-label={`Editar ${flag.key}`}
                            >
                              <IconEdit size={16} />
                            </ActionIcon>
                          </Tooltip>
                          <Tooltip label="Excluir">
                            <ActionIcon
                              variant="subtle"
                              color="red"
                              onClick={() => setFlagToDelete(flag)}
                              aria-label={`Excluir ${flag.key}`}
                            >
                              <IconTrash size={16} />
                            </ActionIcon>
                          </Tooltip>
                        </Group>
                      </Table.Td>
                    </Table.Tr>
                  ))}
                </Table.Tbody>
              </Table>
            )}
          </Paper>
        </Stack>
      </div>

      {/* Create / Edit Modal */}
      <Modal
        opened={modalOpened}
        onClose={() => setModalOpened(false)}
        title={editingFlag ? `Editar Feature Flag: ${editingFlag.key}` : 'Nova Feature Flag'}
      >
        <form onSubmit={handleSave}>
          <Stack gap="md">
            {formError && (
              <Alert icon={<IconAlertTriangle size={16} />} color="red">
                {formError}
              </Alert>
            )}

            <TextInput
              label="Chave (Key)"
              placeholder="ex: import_wizard"
              description="Identificador único em minúsculas, números, '-' ou '_'."
              value={formKey}
              onChange={(e) => setFormKey(e.currentTarget.value)}
              disabled={Boolean(editingFlag)}
              required
            />

            <TextInput
              label="Nome"
              placeholder="ex: Assistente de Importação"
              value={formName}
              onChange={(e) => setFormName(e.currentTarget.value)}
              required
            />

            <Textarea
              label="Descrição"
              placeholder="Descreva o que esta flag controla..."
              value={formDescription}
              onChange={(e) => setFormDescription(e.currentTarget.value)}
              minRows={2}
            />

            <Switch
              label="Ativada globalmente"
              checked={formIsEnabled}
              onChange={(e) => setFormIsEnabled(e.currentTarget.checked)}
            />

            <Group justify="flex-end" mt="sm">
              <Button variant="default" onClick={() => setModalOpened(false)} disabled={saving}>
                Cancelar
              </Button>
              <Button type="submit" loading={saving}>
                {editingFlag ? 'Salvar Alterações' : 'Criar Flag'}
              </Button>
            </Group>
          </Stack>
        </form>
      </Modal>

      {/* Delete Confirmation Modal */}
      <Modal
        opened={Boolean(flagToDelete)}
        onClose={() => setFlagToDelete(null)}
        title="Excluir Feature Flag"
      >
        <Stack gap="md">
          <Text size="sm">
            Tem certeza que deseja excluir a feature flag <Code>{flagToDelete?.key}</Code> ({flagToDelete?.name})?
            Após a exclusão, ela voltará ao padrão desativado (false) caso o código ainda a verifique.
          </Text>
          <Group justify="flex-end">
            <Button variant="default" onClick={() => setFlagToDelete(null)} disabled={deleting}>
              Cancelar
            </Button>
            <Button color="red" onClick={handleDeleteConfirm} loading={deleting}>
              Excluir
            </Button>
          </Group>
        </Stack>
      </Modal>
    </Menu>
  );
};

export default FeatureFlagsTool;
