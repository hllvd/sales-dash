import { useMediaQuery } from '@mantine/hooks';

export const BREAKPOINTS = {
  SMALL_MOBILE: '(max-width: 30em)', // 480px
  MOBILE: '(max-width: 48em)', // 768px
  TABLET_OR_BELOW: '(max-width: 62em)', // 992px (matches AppShell navbar breakpoint="md")
} as const;

export interface ResponsiveState {
  isSmallMobile: boolean;
  isMobile: boolean;
  isTabletOrBelow: boolean;
}

/**
 * Single source of truth for responsive viewport checks across SalesApp.
 * Defaults to false on SSR/initial matchMedia fallback for deterministic desktop-first tests.
 */
export function useResponsive(): ResponsiveState {
  const isSmallMobile = useMediaQuery(BREAKPOINTS.SMALL_MOBILE, false);
  const isMobile = useMediaQuery(BREAKPOINTS.MOBILE, false);
  const isTabletOrBelow = useMediaQuery(BREAKPOINTS.TABLET_OR_BELOW, false);

  return {
    isSmallMobile: Boolean(isSmallMobile),
    isMobile: Boolean(isMobile),
    isTabletOrBelow: Boolean(isTabletOrBelow),
  };
}
