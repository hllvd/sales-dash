import React from 'react';
import { fireEvent, render, screen } from '@testing-library/react';
import '@testing-library/jest-dom';
import { MantineProvider } from '@mantine/core';
import MobileFilterPanel from './MobileFilterPanel';

let mockIsMobile = false;

jest.mock('../hooks/useResponsive', () => ({
  useResponsive: () => ({
    isSmallMobile: false,
    isMobile: mockIsMobile,
    isTabletOrBelow: mockIsMobile,
  }),
}));

const renderPanel = (props: Partial<React.ComponentProps<typeof MobileFilterPanel>> = {}) =>
  render(
    <MantineProvider>
      <MobileFilterPanel activeCount={0} {...props}>
        <div data-testid="inner-filters">Filtro de Teste</div>
      </MobileFilterPanel>
    </MantineProvider>
  );

describe('MobileFilterPanel', () => {
  it('renders filter children directly on desktop without toggle button', () => {
    mockIsMobile = false;
    renderPanel({ activeCount: 2 });

    expect(screen.getByTestId('inner-filters')).toBeInTheDocument();
    expect(screen.queryByTestId('mobile-filter-toggle')).not.toBeInTheDocument();
  });

  it('renders collapsed toggle with active count badge and clear action on mobile', () => {
    mockIsMobile = true;
    const onClear = jest.fn();
    renderPanel({ activeCount: 3, onClear });

    const toggle = screen.getByTestId('mobile-filter-toggle');
    expect(toggle).toBeInTheDocument();
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(toggle).toHaveTextContent('Filtros');
    expect(toggle).toHaveTextContent('3');

    fireEvent.click(toggle);
    expect(toggle).toHaveAttribute('aria-expanded', 'true');

    const clearBtn = screen.getByTestId('mobile-filter-clear');
    fireEvent.click(clearBtn);
    expect(onClear).toHaveBeenCalledTimes(1);
  });

  it('hides clear button on mobile when activeCount is 0', () => {
    mockIsMobile = true;
    renderPanel({ activeCount: 0, onClear: jest.fn() });

    expect(screen.getByTestId('mobile-filter-toggle')).toBeInTheDocument();
    expect(screen.queryByTestId('mobile-filter-clear')).not.toBeInTheDocument();
  });
});
