import React from 'react';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import '@testing-library/jest-dom';
import { MantineProvider } from '@mantine/core';
import LateChecklistPage from './LateChecklistPage';
import * as svc from '../services/lateChecklistService';

jest.mock('./Menu', () => ({ children }: { children?: React.ReactNode }) => <div data-testid="menu">{children}</div>);
jest.mock('@mantine/notifications', () => ({ notifications: { show: jest.fn() } }));

let mockRole = 'user';
let mockIsMobile = false;
jest.mock('../contexts/CurrentUserContext', () => ({
  useCurrentUser: () => ({ currentUser: { role: mockRole } }),
}));
jest.mock('../hooks/useResponsive', () => ({
  useResponsive: () => ({
    isSmallMobile: false,
    isMobile: mockIsMobile,
    isTabletOrBelow: mockIsMobile,
  }),
}));

const item: svc.LateChecklistItem = {
  id: 1, contractId: 10, contractNumber: 'C-100', customerName: 'Maria',
  customerEmail: 'maria@example.com', customerPhone: '(11) 99999-1234', customerDocument: '123.456.789-00',
  customerCity: 'São Paulo', customerState: 'SP', paidInstallments: 5, installmentAmount: 1250.5,
  sellerName: 'João',
  lateLevel: 'Late2', openedAt: '2026-12-08T10:00:00Z', daysLate: 3, outcome: 'Open', situation: 'NoResponse',
  lateCountLastYear: 2, lateMonthsLastYear: 3,
  responsibles: [{ userId: 'u1', name: 'Ana' }],
  attempts: [{ id: 1, result: 'NoResponse', channel: 'WhatsApp', attemptedAt: '2026-12-09T10:00:00Z', userId: 'u1', userName: 'Ana', notes: 'sem retorno' }],
};

const renderPage = () => render(<MantineProvider><LateChecklistPage /></MantineProvider>);

describe('LateChecklistPage', () => {
  beforeEach(() => {
    mockIsMobile = false;
    jest.restoreAllMocks();
    jest.spyOn(svc.lateChecklistService, 'getItems').mockResolvedValue({ items: [item], totalCount: 1, page: 1, pageSize: 25 });
    jest.spyOn(svc.lateChecklistService, 'getStats').mockResolvedValue({
      rows: [{ userId: 'u1', name: 'Ana', late: 2, contacted: 1, noContact: 1, effective: 1, noResponse: 0, recovered: 0, lost: 0, contactedPct: 50, effectivePct: 100, noResponsePct: 0, recoveredPct: 0 }],
      total: { name: 'Total', late: 2, contacted: 1, noContact: 1, effective: 1, noResponse: 0, recovered: 0, lost: 0, contactedPct: 50, effectivePct: 100, noResponsePct: 0, recoveredPct: 0 },
    });
    jest.spyOn(svc.lateChecklistService, 'getAssignableUsers').mockResolvedValue([{ userId: 'u1', name: 'Ana' }]);
  });

  it('shows Portuguese status, days late, and clicking contract opens detail modal with last-year summary', async () => {
    mockRole = 'user';
    renderPage();

    expect(await screen.findByText('Atrasado há 3 dias')).toBeInTheDocument();
    const table = screen.getByTestId('late-items');
    expect(within(table).getByText('Atrasado 2')).toBeInTheDocument();
    expect(within(table).getByText('Não respondeu')).toBeInTheDocument();
    expect(screen.queryByRole('tab', { name: 'Resumo' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Responsáveis' })).not.toBeInTheDocument();
    expect(svc.lateChecklistService.getStats).not.toHaveBeenCalled();

    expect(screen.getByRole('textbox', { name: 'Vínculo de Usuário' })).toHaveValue('Vinculados');
    expect(svc.lateChecklistService.getItems).toHaveBeenCalledWith(expect.objectContaining({ userLink: 'assigned', outcome: 'Open' }));

    fireEvent.click(within(table).getByRole('button', { name: 'C-100' }));
    expect(await screen.findByText(/Atrasou 2 vezes no último ano \(3 meses\)/)).toBeInTheDocument();
    expect(screen.getByText('(11) 99999-1234')).toBeInTheDocument();
    expect(screen.getByText('maria@example.com')).toBeInTheDocument();
    expect(screen.getByText('123.456.789-00')).toBeInTheDocument();
    expect(screen.getByText(/São Paulo - SP/)).toBeInTheDocument();

    // Resultado has no default and is required; Canal persists in localStorage
    const submitBtn = screen.getByRole('button', { name: 'Registrar contato' });
    expect(submitBtn).toBeDisabled();
    fireEvent.click(screen.getByRole('radio', { name: 'Não responde' }));
    expect(submitBtn).not.toBeDisabled();
    fireEvent.click(screen.getByRole('radio', { name: 'Chamada' }));
    expect(localStorage.getItem('late_checklist_last_channel')).toBe('Call');
  });

  it('shows Lista de Itens and Resumo tabs for managers', async () => {
    mockRole = 'admin';
    renderPage();

    expect(await screen.findByRole('tab', { name: 'Lista de Itens' })).toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'Responsáveis' })).toBeInTheDocument();
    const resumoTab = screen.getByRole('tab', { name: 'Resumo' });
    expect(resumoTab).toBeInTheDocument();

    fireEvent.click(resumoTab);
    await waitFor(() => expect(screen.getByTestId('late-stats')).toBeInTheDocument());
    expect(within(screen.getByTestId('late-stats')).getByText('Total')).toBeInTheDocument();
  });

  it('renders mobile cards and collapsible filter panel on mobile viewport', async () => {
    mockRole = 'user';
    mockIsMobile = true;
    renderPage();

    expect(await screen.findByTestId('mobile-filter-toggle')).toBeInTheDocument();
    const list = screen.getByTestId('late-items');
    expect(list.tagName).not.toBe('TABLE');
    expect(await within(list).findByText('Maria')).toBeInTheDocument();
    expect(within(list).getByRole('button', { name: /Contatos/ })).toBeInTheDocument();

    fireEvent.click(within(list).getByRole('button', { name: /Contatos/ }));
    expect(await screen.findByText(/Atrasou 2 vezes no último ano/)).toBeInTheDocument();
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
