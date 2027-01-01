'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { AppDialog } from '@/components/common/AppDialog';
import { ErrorState } from '@/components/common/ErrorState';
import { errorMessageKey } from '@/lib/errors';
import { serverErrorField } from '@/lib/server-field-errors';
import type { AccessRole } from '@/lib/api/schemas';

/** 服务端角色字段名到表单字段名 */
const ROLE_FIELD_ALIASES: Readonly<Record<string, string>> = {
  name: 'name',
  description: 'description',
};

/** 角色表单值 */
export interface AccessRoleFormValues {
  /** 角色名 */
  name: string;
  /** 角色描述 */
  description: string;
}

/** 角色对话框属性 */
export interface AccessRoleDialogProps {
  /** 是否打开 */
  isOpen: boolean;
  /** 打开状态变化回调 */
  onOpenChange: (open: boolean) => void;
  /** 编辑的角色，为空时新建 */
  role: AccessRole | null;
  /** 保存中 */
  isSaving: boolean;
  /** 保存错误 */
  saveError: unknown;
  /** 保存回调 */
  onSave: (values: AccessRoleFormValues) => void;
}

/** 角色新建与编辑对话框 */
export function AccessRoleDialog({ isOpen, onOpenChange, role, isSaving, saveError, onSave }: AccessRoleDialogProps) {
  const t = useTranslations('access');
  const common = useTranslations('common');
  const rootT = useTranslations();
  const [values, setValues] = useState<AccessRoleFormValues>({ name: '', description: '' });

  useEffect(() => {
    setValues(role === null ? { name: '', description: '' } : { name: role.name, description: role.description ?? '' });
  }, [role, isOpen]);

  const hasSaveError = saveError !== undefined && saveError !== null;
  const errorField = hasSaveError ? serverErrorField(saveError, ROLE_FIELD_ALIASES) : null;
  const errorText = hasSaveError ? rootT(errorMessageKey(saveError)) : undefined;
  const fieldStatus = (field: string) =>
    errorField === field && errorText !== undefined ? { type: 'error' as const, message: errorText } : undefined;

  return (
    <AppDialog
      isOpen={isOpen}
      onOpenChange={onOpenChange}
      title={role === null ? t('createRole') : t('editRole')}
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
          label={t('roleName')}
          value={values.name}
          isDisabled={isSaving}
          isRequired
          width="100%"
          status={fieldStatus('name')}
          onChange={(next) => setValues((current) => ({ ...current, name: next }))}
        />
        <TextInput
          label={t('roleDescription')}
          value={values.description}
          isDisabled={isSaving}
          width="100%"
          status={fieldStatus('description')}
          onChange={(next) => setValues((current) => ({ ...current, description: next }))}
        />
        {hasSaveError ? <ErrorState error={saveError} compact /> : null}
      </VStack>
    </AppDialog>
  );
}
