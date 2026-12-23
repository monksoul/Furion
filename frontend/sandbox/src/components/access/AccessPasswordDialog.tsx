'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';

/** 重置口令对话框属性 */
export interface AccessPasswordDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 目标用户名 */
  username: string;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (newPassword: string) => void;
}

/** 重置口令对话框 */
export function AccessPasswordDialog({
  isOpen,
  onOpenChange,
  username,
  isSaving,
  saveError,
  onSave,
}: AccessPasswordDialogProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const [password, setPassword] = useState('');

  useEffect(() => {
    setPassword('');
  }, [isOpen]);

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={t('resetPassword')}
      subtitle={username}
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={common('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={isSaving || password.length === 0}
            onClick={() => onSave(password)}
          />
        </HStack>
      }
    >
      <VStack gap={3} width="100%">
        <TextInput
          label={t('newPassword')}
          type="password"
          value={password}
          isDisabled={isSaving}
          isRequired
          width="100%"
          onChange={setPassword}
        />
        {saveError !== undefined && saveError !== null ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}
