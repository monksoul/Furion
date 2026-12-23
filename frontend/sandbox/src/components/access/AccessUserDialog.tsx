'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import type { AccessUser } from '@/lib/api/schemas';

/** 用户表单值 */
export interface AccessUserFormValues {
  /** 用户名 */
  username: string;
  /** 显示名 */
  displayName: string;
  /** 邮箱 */
  email: string;
  /** 明文口令 */
  password: string;
  /** 是否启用 */
  isEnabled: boolean;
}

/** 用户对话框属性 */
export interface AccessUserDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 编辑的用户，为空时新建 */
  user: AccessUser | null;
  /** 启停状态不可改的原因，为空时允许改 */
  statusLockReason: 'self' | 'protected' | null;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (values: AccessUserFormValues) => void;
}

/** 空表单值 */
const EMPTY: AccessUserFormValues = { username: '', displayName: '', email: '', password: '', isEnabled: true };

/** 用户新建与编辑对话框 */
export function AccessUserDialog({
  isOpen,
  onOpenChange,
  user,
  statusLockReason,
  isSaving,
  saveError,
  onSave,
}: AccessUserDialogProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const [values, setValues] = useState<AccessUserFormValues>(EMPTY);

  useEffect(() => {
    setValues(
      user === null
        ? EMPTY
        : {
            username: user.username,
            displayName: user.displayName,
            email: user.email ?? '',
            password: '',
            isEnabled: user.isEnabled,
          },
    );
  }, [user, isOpen]);

  const isCreate = user === null;
  const statusLockMessage =
    statusLockReason === 'self'
      ? t('statusLockedSelf')
      : statusLockReason === 'protected'
        ? t('statusLockedProtected')
        : undefined;

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={isCreate ? t('createUser') : t('editUser')}
      footer={
        <HStack gap={2} justify="end">
          <Button label={common('cancel')} variant="secondary" onClick={() => onOpenChange(false)} />
          <Button
            label={common('save')}
            variant="primary"
            isLoading={isSaving}
            isDisabled={isSaving}
            onClick={() => onSave(values)}
          />
        </HStack>
      }
    >
      <VStack gap={3} width="100%">
        <TextInput
          label={t('username')}
          value={values.username}
          isDisabled={isSaving || !isCreate}
          isRequired={isCreate}
          width="100%"
          onChange={(next) => setValues((current) => ({ ...current, username: next }))}
        />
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
        {isCreate ? (
          <TextInput
            label={t('password')}
            type="password"
            value={values.password}
            isDisabled={isSaving}
            isRequired
            width="100%"
            onChange={(next) => setValues((current) => ({ ...current, password: next }))}
          />
        ) : (
          <CheckboxInput
            label={t('enabled')}
            value={values.isEnabled}
            isDisabled={isSaving || statusLockMessage !== undefined}
            description={statusLockMessage}
            onChange={(checked) => setValues((current) => ({ ...current, isEnabled: checked }))}
          />
        )}
        {saveError !== undefined && saveError !== null ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}
