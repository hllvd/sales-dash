import React, { useState } from 'react';
import { Badge, Button, Collapse, Group, Paper } from '@mantine/core';
import { IconAdjustmentsHorizontal, IconChevronDown, IconChevronUp, IconX } from '@tabler/icons-react';
import { useResponsive } from '../hooks/useResponsive';

export interface MobileFilterPanelProps {
  /** Number of currently active filters to show as a badge on mobile */
  activeCount: number;
  /** Optional quick clear action shown next to the toggle button when activeCount > 0 */
  onClear?: () => void;
  /** Optional custom toggle button label */
  label?: string;
  /** Start expanded on mobile (defaults to false so content stays above the fold) */
  defaultExpandedMobile?: boolean;
  children: React.ReactNode;
}

/**
 * Renders filter controls inline on desktop, and inside a compact collapsible
 * panel on mobile (<= 768px) so primary content stays above the fold.
 */
export const MobileFilterPanel: React.FC<MobileFilterPanelProps> = ({
  activeCount,
  onClear,
  label = 'Filtros',
  defaultExpandedMobile = false,
  children,
}) => {
  const { isMobile } = useResponsive();
  const [expanded, setExpanded] = useState(defaultExpandedMobile);

  if (!isMobile) {
    return <>{children}</>;
  }

  return (
    <div className="mobile-filter-panel" data-testid="mobile-filter-panel" style={{ marginBottom: 14 }}>
      <Group gap="xs" wrap="nowrap" style={{ width: '100%' }}>
        <Button
          variant="default"
          onClick={() => setExpanded((prev) => !prev)}
          leftSection={<IconAdjustmentsHorizontal size={18} />}
          rightSection={expanded ? <IconChevronUp size={16} /> : <IconChevronDown size={16} />}
          style={{ flex: 1, minHeight: 42 }}
          aria-expanded={expanded}
          data-testid="mobile-filter-toggle"
        >
          <Group gap={6} wrap="nowrap">
            <span>{label}</span>
            {activeCount > 0 && (
              <Badge size="sm" circle color="red" variant="filled">
                {activeCount}
              </Badge>
            )}
          </Group>
        </Button>

        {activeCount > 0 && onClear && (
          <Button
            variant="subtle"
            color="gray"
            onClick={onClear}
            leftSection={<IconX size={16} />}
            style={{ minHeight: 42 }}
            data-testid="mobile-filter-clear"
          >
            Limpar
          </Button>
        )}
      </Group>

      <Collapse in={expanded}>
        <Paper withBorder radius="md" p="sm" mt="xs" style={{ backgroundColor: '#ffffff' }}>
          {children}
        </Paper>
      </Collapse>
    </div>
  );
};

export default MobileFilterPanel;
