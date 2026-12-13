import React from 'react';
import { Modal, Title, ModalProps } from '@mantine/core';
import { useResponsive } from '../hooks/useResponsive';

interface StyledModalProps extends Omit<ModalProps, 'title'> {
  title: string;
  children: React.ReactNode;
  mobileFullScreen?: boolean;
}

/**
 * Reusable styled modal component with a premium light theme
 * Clean header + white content area + subtle shadows for maximum contrast and readability
 */
const StyledModal: React.FC<StyledModalProps> = ({
  title,
  children,
  mobileFullScreen = true,
  fullScreen,
  ...props
}) => {
  const { isMobile } = useResponsive();
  const isFullScreen = fullScreen ?? (mobileFullScreen && isMobile);

  return (
    <Modal
      {...props}
      fullScreen={isFullScreen}
      title={
        <Title order={3} style={{ color: '#1c1c1e', fontWeight: 700, fontSize: isMobile ? '1.1rem' : undefined }}>
          {title}
        </Title>
      }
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
      <div className="premium-light-form">
        {children}
      </div>
    </Modal>
  );
};

export default StyledModal;
