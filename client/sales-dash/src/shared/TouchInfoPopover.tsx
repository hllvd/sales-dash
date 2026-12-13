import React, { useState } from 'react';
import { ActionIcon, Popover, Text, Tooltip } from '@mantine/core';
import { IconInfoCircle } from '@tabler/icons-react';
import { useResponsive } from '../hooks/useResponsive';

export interface TouchInfoPopoverProps {
  /** Explanatory text or React node shown in tooltip (desktop) / popover (mobile) */
  content: React.ReactNode;
  /** Optional custom trigger element; defaults to an accessible info icon button */
  children?: React.ReactNode;
  /** Accessible label for the default icon button */
  ariaLabel?: string;
  /** Max width of tooltip/popover */
  width?: number;
}

/**
 * Touch-friendly replacement for hover-only Tooltips.
 * Uses a Mantine Tooltip on desktop and a tap-to-open Popover on mobile.
 */
export const TouchInfoPopover: React.FC<TouchInfoPopoverProps> = ({
  content,
  children,
  ariaLabel = 'Mais informações',
  width = 280,
}) => {
  const { isMobile } = useResponsive();
  const [opened, setOpened] = useState(false);

  const defaultTrigger = (
    <ActionIcon
      variant="subtle"
      color="gray"
      size="md"
      aria-label={ariaLabel}
      onClick={(e) => {
        e.stopPropagation();
        setOpened((prev) => !prev);
      }}
      style={{ minWidth: 32, minHeight: 32 }}
    >
      <IconInfoCircle size={16} />
    </ActionIcon>
  );

  if (isMobile) {
    return (
      <Popover
        opened={opened}
        onChange={setOpened}
        width={width}
        position="bottom"
        withArrow
        shadow="md"
        middlewares={{ flip: true, shift: { padding: 12 } }}
      >
        <Popover.Target>
          {children ? (
            <span
              role="button"
              tabIndex={0}
              onClick={(e) => {
                e.stopPropagation();
                setOpened((prev) => !prev);
              }}
              onKeyDown={(e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  setOpened((prev) => !prev);
                }
              }}
              style={{ display: 'inline-flex', alignItems: 'center', cursor: 'pointer' }}
            >
              {children}
            </span>
          ) : (
            defaultTrigger
          )}
        </Popover.Target>
        <Popover.Dropdown style={{ maxWidth: 'calc(100vw - 32px)' }}>
          {typeof content === 'string' ? (
            <Text size="sm" c="dark">
              {content}
            </Text>
          ) : (
            content
          )}
        </Popover.Dropdown>
      </Popover>
    );
  }

  return (
    <Tooltip
      label={content}
      multiline
      w={width}
      withArrow
      events={{ hover: true, focus: true, touch: true }}
    >
      {children ? (
        <span style={{ display: 'inline-flex', alignItems: 'center' }}>{children}</span>
      ) : (
        defaultTrigger
      )}
    </Tooltip>
  );
};

export default TouchInfoPopover;
