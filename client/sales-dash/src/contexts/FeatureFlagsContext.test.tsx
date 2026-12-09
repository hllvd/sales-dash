import React from 'react';
import { render, screen, waitFor } from '@testing-library/react';
import '@testing-library/jest-dom';
import { FeatureFlagsProvider, useFeatureFlags } from './FeatureFlagsContext';
import { apiService } from '../services/apiService';

let mockCurrentUser: any = null;

jest.mock('./CurrentUserContext', () => ({
  useCurrentUser: () => ({
    currentUser: mockCurrentUser,
    loading: false,
    error: null,
    refreshCurrentUser: jest.fn(),
  }),
}));

jest.mock('../services/apiService', () => ({
  apiService: {
    getEffectiveFeatureFlags: jest.fn(),
  },
}));

const TestConsumer: React.FC = () => {
  const { isFeatureEnabled, loading, isSuperAdmin } = useFeatureFlags();
  if (loading) return <div>loading</div>;
  return (
    <div>
      <span data-testid="superadmin">{String(isSuperAdmin)}</span>
      <span data-testid="import-wizard">{String(isFeatureEnabled('import_wizard'))}</span>
      <span data-testid="create-contract">{String(isFeatureEnabled('create_contract'))}</span>
      <span data-testid="missing-flag">{String(isFeatureEnabled('unregistered_flag'))}</span>
    </div>
  );
};

describe('FeatureFlagsContext', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    localStorage.clear();
    localStorage.setItem('token', 'fake-token');
  });

  it('returns false by default for unregistered flags and respects API values for regular users', async () => {
    mockCurrentUser = { id: 'u1', email: 'user@example.com', role: 'user' };
    (apiService.getEffectiveFeatureFlags as jest.Mock).mockResolvedValue({
      success: true,
      data: {
        import_wizard: false,
        create_contract: true,
      },
    });

    render(
      <FeatureFlagsProvider>
        <TestConsumer />
      </FeatureFlagsProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('superadmin')).toHaveTextContent('false');
    });
    expect(screen.getByTestId('import-wizard')).toHaveTextContent('false');
    expect(screen.getByTestId('create-contract')).toHaveTextContent('true');
    expect(screen.getByTestId('missing-flag')).toHaveTextContent('false');
  });

  it('bypasses feature flags and returns true for SuperAdmin', async () => {
    mockCurrentUser = { id: 'sa1', email: 'superadmin@salesapp.com', role: 'superadmin' };
    (apiService.getEffectiveFeatureFlags as jest.Mock).mockResolvedValue({
      success: true,
      data: {
        import_wizard: false,
        create_contract: false,
      },
    });

    render(
      <FeatureFlagsProvider>
        <TestConsumer />
      </FeatureFlagsProvider>
    );

    await waitFor(() => {
      expect(screen.getByTestId('superadmin')).toHaveTextContent('true');
    });
    expect(screen.getByTestId('import-wizard')).toHaveTextContent('true');
    expect(screen.getByTestId('create-contract')).toHaveTextContent('true');
    expect(screen.getByTestId('missing-flag')).toHaveTextContent('true');
  });
});
