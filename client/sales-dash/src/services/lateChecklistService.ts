import config from '../config';
import { authenticatedFetch, getAuthHeaders } from '../utils/httpInterceptor';

const API = `${config.apiUrl}/late-checklist`;

export type ContactResult = 'Effective' | 'NoResponse';
export type ContactChannel = 'WhatsApp' | 'Call' | 'Email';
export type ContactSituation = 'NoContact' | 'NoResponse' | 'Effective';
export type ChecklistOutcome = 'Open' | 'Recovered' | 'Lost';

export interface LateChecklistAttempt {
  id: number;
  result: ContactResult;
  channel: ContactChannel;
  attemptedAt: string;
  userId: string;
  userName: string;
  notes?: string | null;
}

export interface LateChecklistResponsible {
  userId: string;
  name: string;
}

export interface LateChecklistItem {
  id: number;
  contractId: number;
  contractNumber: string;
  customerName?: string | null;
  customerEmail?: string | null;
  customerPhone?: string | null;
  customerDocument?: string | null;
  customerCity?: string | null;
  customerState?: string | null;
  paidInstallments?: number | null;
  nextDueDate?: string | null;
  installmentAmount?: number | null;
  lastPaymentDate?: string | null;
  sellerName?: string | null;
  lateLevel: string;
  openedAt: string;
  daysLate: number;
  outcome: ChecklistOutcome;
  situation: ContactSituation;
  lateCountLastYear: number;
  lateMonthsLastYear: number;
  closedAt?: string | null;
  responsibles: LateChecklistResponsible[];
  attempts: LateChecklistAttempt[];
}

export interface LateChecklistPage {
  items: LateChecklistItem[];
  totalCount: number;
  page: number;
  pageSize: number;
}

export interface LateChecklistQuery {
  level?: string;
  outcome?: string;
  situation?: string;
  userLink?: string;
  userId?: string;
  search?: string;
  page: number;
  pageSize: number;
}

export interface LateChecklistStatsRow {
  userId?: string | null;
  name: string;
  late: number;
  contacted: number;
  noContact: number;
  effective: number;
  noResponse: number;
  recovered: number;
  lost: number;
  contactedPct: number;
  effectivePct: number;
  noResponsePct: number;
  recoveredPct: number;
}

export interface LateChecklistStats {
  rows: LateChecklistStatsRow[];
  total: LateChecklistStatsRow;
}

interface Envelope<T> {
  success: boolean;
  data?: T;
  message?: string;
}

async function unwrap<T>(response: Response, fallback: string): Promise<T> {
  const body: Envelope<T> | null = await response.json().catch(() => null);
  if (!response.ok || !body?.success || body.data === undefined) {
    throw new Error(body?.message || fallback);
  }
  return body.data;
}

export function buildQueryString(query: Record<string, string | number | undefined>): string {
  const params = new URLSearchParams();
  Object.entries(query).forEach(([key, value]) => {
    if (value !== undefined && value !== '') params.append(key, String(value));
  });
  return params.toString();
}

export const lateChecklistService = {
  async getItems(query: LateChecklistQuery): Promise<LateChecklistPage> {
    const qs = buildQueryString({ ...query });
    const response = await authenticatedFetch(`${API}?${qs}`, { headers: getAuthHeaders() });
    return unwrap(response, 'Falha ao carregar o checklist.');
  },

  async addAttempt(itemId: number, payload: { result: ContactResult; channel: ContactChannel; notes?: string }): Promise<LateChecklistItem> {
    const response = await authenticatedFetch(`${API}/${itemId}/attempts`, {
      method: 'POST',
      headers: { ...getAuthHeaders(), 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    });
    return unwrap(response, 'Falha ao registrar o contato.');
  },

  async setAssignments(itemId: number, userIds: string[]): Promise<LateChecklistItem> {
    const response = await authenticatedFetch(`${API}/${itemId}/assignments`, {
      method: 'PUT',
      headers: { ...getAuthHeaders(), 'Content-Type': 'application/json' },
      body: JSON.stringify({ userIds }),
    });
    return unwrap(response, 'Falha ao atualizar responsáveis.');
  },

  async getAssignableUsers(): Promise<LateChecklistResponsible[]> {
    const response = await authenticatedFetch(`${API}/assignable-users`, { headers: getAuthHeaders() });
    return unwrap(response, 'Falha ao carregar usuários.');
  },

  async getStats(from?: string, to?: string): Promise<LateChecklistStats> {
    const qs = buildQueryString({ from, to });
    const response = await authenticatedFetch(`${API}/stats${qs ? `?${qs}` : ''}`, { headers: getAuthHeaders() });
    return unwrap(response, 'Falha ao carregar estatísticas.');
  },
};

export const LATE_LEVEL_OPTIONS = [
  { value: 'Late1', label: 'Atrasado 1' },
  { value: 'Late2', label: 'Atrasado 2' },
  { value: 'Late3', label: 'Atrasado 3' },
];

export const SITUATION_LABELS: Record<ContactSituation, string> = {
  NoContact: 'Sem contato',
  NoResponse: 'Não respondeu',
  Effective: 'Contato efetuado',
};

export const CHANNEL_LABELS: Record<ContactChannel, string> = {
  WhatsApp: 'WhatsApp',
  Call: 'Chamada',
  Email: 'E-mail',
};

export const RESULT_LABELS: Record<ContactResult, string> = {
  Effective: 'Contato efetuado',
  NoResponse: 'Não responde',
};

export function formatDaysLate(days: number): string {
  if (days <= 0) return 'Atrasado desde hoje';
  return `Atrasado há ${days} ${days === 1 ? 'dia' : 'dias'}`;
}
