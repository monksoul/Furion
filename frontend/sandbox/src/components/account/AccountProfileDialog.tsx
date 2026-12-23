'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';

/** 资料表单值 */
export interface AccountProfileFormValues {
  /** 显示名 */
  displayName: string;
  /** 邮箱 */
  email: string;
}

/** 资料编辑对话框属性 */
export interface AccountProfileDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 当前显示名 */
  displayName: string;
  /** 当前邮箱 */
  email: string;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (values: AccountProfileFormValues) => void;
}

/** 本人资料编辑对话框 */
export function AccountProfileDialog({
  isOpen,
  onOpenChange,
  displayName,
  email,
  isSaving,
  saveError,
  onSave,
}: AccountProfileDialogProps) {
  const t = useTranslations('account');
  const common = useTranslations('common');
  const [values, setValues] = useState<AccountProfileFormValues>({ displayName, email });

  useEffect(() => {
    setValues({ displayName, email });
  }, [displayName, email, isOpen]);

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={t('editProfileTitle')}
      size="form"
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={common('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={isSaving || values.displayName.trim().length === 0}
            onClick={() => onSave(values)}
          />
        </HStack>
      }
    >
      <VStack gap={3} width="100%">
        <TextInput
          label={t('displayName')}
          value={values.displayName}
          isDisabled={isSaving}
          isRequired
          width="100%"
          onChange={(next) => setValues((current) => ({ ...current, displayName: next }))}
        />
        <TextInput
          label={t('email')}
          value={values.email}
          isDisabled={isSaving}
          width="100%"
          onChange={(next) => setValues((current) => ({ ...current, email: next }))}
        />
        {saveError !== undefined && saveError !== null ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}
