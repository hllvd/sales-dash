import React from 'react';
import { Modal, Title } from '@mantine/core';
import { UserProfile } from './UserProfile';
import { useResponsive } from '../../hooks/useResponsive';

interface UserProfileModalProps {
  userId: string | null;
  opened: boolean;
  onClose: () => void;
}

export const UserProfileModal: React.FC<UserProfileModalProps> = ({ userId, opened, onClose }) => {
  const { isMobile } = useResponsive();
  if (!userId) return null;

  return (
    <Modal
      opened={opened}
      onClose={onClose}
      fullScreen={isMobile}
      title={<Title order={3} style={{ color: '#1c1c1e', fontWeight: 700 }}>Perfil do Usuário</Title>}
      size="85%"
      centered={!isMobile}
      overlayProps={{
        opacity: 0,
        blur: 0,
      }}
      styles={{
        content: {
          border: isMobile ? 'none' : '1px solid #e9ecef',
          borderRadius: isMobile ? 0 : '12px',
          boxShadow: isMobile ? 'none' : '0 10px 40px rgba(0, 0, 0, 0.08)',
        },
        header: {
          borderBottom: '1px solid #f3f4f6',
          paddingBottom: '12px',
          marginBottom: isMobile ? '12px' : '16px',
        },
        body: {
          padding: isMobile ? '12px' : undefined,
        }
      }}
    >
      <UserProfile userId={userId} mode="modal" onClose={onClose} />
    </Modal>
  );
};
export default UserProfileModal;
