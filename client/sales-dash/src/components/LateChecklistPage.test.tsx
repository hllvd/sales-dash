import React from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import '@testing-library/jest-dom';
import { MantineProvider } from '@mantine/core';
import LateChecklistPage from './LateChecklistPage';
import * as svc from '../services/lateChecklistService';

jest.mock('./Menu', () => ({ children }: { children?: React.ReactNode }) => <div data-testid="menu">{children}</div>);
jest.mock('@mantine/notifications', () => ({ notifications: { show: jest.fn() } }));

let mockRole = 'user';
jest.mock('../contexts/CurrentUserContext', () => ({
  useCurrentUser: () => ({ currentUser: { role: mockRole } }),
}));

const item: svc.LateChecklistItem = {
  id: 1, contractId: 10, contractNumber: 'C-100', customerName: 'Maria', sellerName: 'João',
  lateLevel: 'Late2', openedAt: '2026-12-08T10:00:00Z', daysLate: 3, outcome: 'Open', situation: 'NoResponse',
  responsibles: [{ userId: 'u1', name: 'Ana' }],
  attempts: [{ id: 1, result: 'NoResponse', channel: 'WhatsApp', attemptedAt: '2026-12-09T10:00:00Z', userId: 'u1', userName: 'Ana', notes: 'sem retorno' }],
};

const renderPage = () => render(<MantineProvider><LateChecklistPage /></MantineProvider>);

describe('LateChecklistPage', () => {
  beforeEach(() => {
    jest.restoreAllMocks();
    jest.spyOn(svc.lateChecklistService, 'getItems').mockResolvedValue({ items: [item], totalCount: 1, page: 1, pageSize: 25 });
    jest.spyOn(svc.lateChecklistService, 'getStats').mockResolvedValue({
      rows: [{ userId: 'u1', name: 'Ana', late: 2, contacted: 1, noContact: 1, effective: 1, noResponse: 0, recovered: 0, lost: 0, contactedPct: 50, effectivePct: 100, noResponsePct: 0, recoveredPct: 0 }],
      total: { name: 'Total', late: 2, contacted: 1, noContact: 1, effective: 1, noResponse: 0, recovered: 0, lost: 0, contactedPct: 50, effectivePct: 100, noResponsePct: 0, recoveredPct: 0 },
    });
    jest.spyOn(svc.lateChecklistService, 'getAssignableUsers').mockResolvedValue([{ userId: 'u1', name: 'Ana' }]);
  });

  it('shows days late and situation for a consultant, without manager features', async () => {
    mockRole = 'user';
    renderPage();

    expect(await screen.findByText('Atrasado há 3 dias')).toBeInTheDocument();
    expect(within(screen.getByTestId('late-items')).getByText('Não respondeu')).toBeInTheDocument();
    expect(screen.queryByTestId('late-stats')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Responsáveis' })).not.toBeInTheDocument();
    expect(svc.lateChecklistService.getStats).not.toHaveBeenCalled();
  });

  it('shows stats and assignment action for managers', async () => {
    mockRole = 'admin';
    renderPage();

    await waitFor(() => expect(screen.getByTestId('late-stats')).toBeInTheDocument());
    expect(within(screen.getByTestId('late-stats')).getByText('Total')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Responsáveis' })).toBeInTheDocument();
  });
});

describe('lateChecklistService helpers', () => {
  it('formats days late', () => {
    expect(svc.formatDaysLate(0)).toBe('Atrasado desde hoje');
    expect(svc.formatDaysLate(1)).toBe('Atrasado há 1 dia');
    expect(svc.formatDaysLate(5)).toBe('Atrasado há 5 dias');
  });

  it('builds query strings skipping empty values', () => {
    expect(svc.buildQueryString({ a: 1, b: undefined, c: '', d: 'x' })).toBe('a=1&d=x');
  });
});
