import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import '@testing-library/jest-dom';
import { MantineProvider } from '@mantine/core';
import TouchInfoPopover from './TouchInfoPopover';

let mockIsMobile = false;

jest.mock('../hooks/useResponsive', () => ({
  useResponsive: () => ({
    isSmallMobile: false,
    isMobile: mockIsMobile,
    isTabletOrBelow: mockIsMobile,
  }),
}));

describe('TouchInfoPopover', () => {
  it('opens popover content on tap in mobile mode', async () => {
    mockIsMobile = true;
    render(
      <MantineProvider>
        <TouchInfoPopover content="Explicação detalhada da métrica" ariaLabel="Info métrica" />
      </MantineProvider>
    );

    const btn = screen.getByRole('button', { name: 'Info métrica' });
    fireEvent.click(btn);
    expect(await screen.findByText('Explicação detalhada da métrica')).toBeInTheDocument();
  });

  it('renders custom trigger button on desktop mode', () => {
    mockIsMobile = false;
    render(
      <MantineProvider>
        <TouchInfoPopover content="Detalhe desktop">
          <span>Ref: 15/12/2026</span>
        </TouchInfoPopover>
      </MantineProvider>
    );

    expect(screen.getByText('Ref: 15/12/2026')).toBeInTheDocument();
  });
});
