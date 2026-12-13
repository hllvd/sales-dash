import React from 'react';
import { Modal, Title, Group } from '@mantine/core';
import { useResponsive } from '../hooks/useResponsive';

interface StandardModalProps {
  isOpen: boolean;
  onClose: () => void;
  title: string;
  children: React.ReactNode;
  footer?: React.ReactNode;
  size?: 'sm' | 'md' | 'lg' | 'xl';
  className?: string; // Optional class for the body/form container
  headerActions?: React.ReactNode; // Optional actions to place in the header next to close button
  mobileFullScreen?: boolean;
}

const StandardModal: React.FC<StandardModalProps> = ({
  isOpen,
  onClose,
  title,
  children,
  footer,
  size = 'md',
  className = 'premium-light-form',
  headerActions,
  mobileFullScreen = true,
}) => {
  const { isMobile } = useResponsive();
  const isFullScreen = mobileFullScreen && isMobile;

  return (
    <Modal
      opened={isOpen}
      onClose={onClose}
      fullScreen={isFullScreen}
      title={
        <Group justify="space-between" wrap="wrap" gap="xs" style={{ width: '100%' }}>
          <Title order={3} style={{ color: '#1c1c1e', fontWeight: 700, fontSize: isMobile ? '1.1rem' : undefined }}>
            {title}
          </Title>
          {headerActions && <div style={{ marginRight: isMobile ? '0' : '16px' }}>{headerActions}</div>}
        </Group>
      }
      size={size}
      styles={{
        content: {
          border: isFullScreen ? 'none' : '1px solid #e9ecef',
          borderRadius: isFullScreen ? 0 : '12px',
          boxShadow: isFullScreen ? 'none' : '0 10px 40px rgba(0, 0, 0, 0.08)',
          backgroundColor: '#ffffff',
        },
        header: {
          borderBottom: '1px solid #f3f4f6',
          paddingBottom: '12px',
          marginBottom: isMobile ? '12px' : '16px',
          backgroundColor: '#ffffff',
        },
        body: {
          backgroundColor: '#ffffff',
          color: '#1c1c1e',
          padding: isMobile ? '16px' : '24px',
        }
      }}
    >
      <div className={className}>
        {children}
        
        {footer && (
          <Group
            justify="flex-end"
            mt="xl"
            className="mobile-modal-footer"
            style={{ 
              paddingTop: '16px', 
              borderTop: '1px solid #f3f4f6',
              marginTop: isMobile ? '16px' : '24px'
            }}
          >
            {footer}
          </Group>
        )}
      </div>
    </Modal>
  );
};

export default StandardModal;
