import React, { createContext, useContext, useState, useEffect, useCallback, ReactNode } from 'react';
import { apiService } from '../services/apiService';
import { useCurrentUser } from './CurrentUserContext';

interface FeatureFlagsContextType {
  flags: Record<string, boolean>;
  loading: boolean;
  isSuperAdmin: boolean;
  isFeatureEnabled: (key: string) => boolean;
  refreshFeatureFlags: () => Promise<void>;
}

const FeatureFlagsContext = createContext<FeatureFlagsContextType | undefined>(undefined);

function checkIsSuperAdmin(email?: string | null, role?: string | null): boolean {
  const normalizedEmail = (email || '').toLowerCase();
  const normalizedRole = (role || '').toLowerCase();
  return (
    normalizedEmail === 'superadmin@salesapp.com' ||
    normalizedEmail === 'superadmin@test.com' ||
    normalizedRole === 'superadmin'
  );
}

export const FeatureFlagsProvider: React.FC<{ children: ReactNode }> = ({ children }) => {
  const { currentUser } = useCurrentUser();
  const [flags, setFlags] = useState<Record<string, boolean>>({});
  const [loading, setLoading] = useState<boolean>(true);

  const isSuperAdmin = React.useMemo(() => {
    if (currentUser) {
      return checkIsSuperAdmin(currentUser.email, currentUser.role);
    }
    try {
      const stored = localStorage.getItem('user');
      if (stored) {
        const parsed = JSON.parse(stored);
        return checkIsSuperAdmin(parsed?.email, parsed?.role);
      }
    } catch {
      // ignore invalid JSON in localStorage
    }
    return false;
  }, [currentUser]);

  const refreshFeatureFlags = useCallback(async () => {
    const token = localStorage.getItem('token');
    if (!token) {
      setFlags({});
      setLoading(false);
      return;
    }

    try {
      setLoading(true);
      const response = await apiService.getEffectiveFeatureFlags();
      if (response.success && response.data) {
        setFlags(response.data);
      }
    } catch (err) {
      console.error('Failed to load feature flags:', err);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    refreshFeatureFlags();
  }, [refreshFeatureFlags, currentUser?.id]);

  const isFeatureEnabled = useCallback(
    (key: string): boolean => {
      if (isSuperAdmin) {
        return true;
      }
      return Boolean(flags[key]);
    },
    [flags, isSuperAdmin]
  );

  return (
    <FeatureFlagsContext.Provider
      value={{
        flags,
        loading,
        isSuperAdmin,
        isFeatureEnabled,
        refreshFeatureFlags,
      }}
    >
      {children}
    </FeatureFlagsContext.Provider>
  );
};

export const useFeatureFlags = () => {
  const context = useContext(FeatureFlagsContext);
  if (!context) {
    throw new Error('useFeatureFlags must be used within a FeatureFlagsProvider');
  }
  return context;
};
