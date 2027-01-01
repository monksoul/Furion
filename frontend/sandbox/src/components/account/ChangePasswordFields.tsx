'use client';

import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Button } from '@astryxdesign/core/Button';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useChangePassword } from '@/lib/api/hooks';
import { ChangePasswordSchema, type ChangePasswordValues } from '@/lib/account/password';
import { ErrorState } from '@/components/common/ErrorState';
import { clearSession } from '@/lib/auth/session';
import { clearSessionScopedState } from '@/lib/auth/session-cleanup';
import { SESSION_KEYS } from '@/lib/constants';
import { useSession } from '@/stores/session';
import { consoleHref } from '@/lib/api/base';
import { assignLocation } from '@/components/account/navigation';

/** 自助改密表单属性 */
export interface ChangePasswordFieldsProps {
  /** 当前语言 */
  locale: string;
  /** 控制台挂载前缀 */
  base: string;
  /** 提交按钮是否通栏显示 */
  submitFullWidth?: boolean;
}

/** 自助改密表单 */
export function ChangePasswordFields({ locale, base, submitFullWidth = false }: ChangePasswordFieldsProps) {
  const t = useTranslations('account');
  const errors = useTranslations();
  const mutation = useChangePassword();
  const [submitError, setSubmitError] = useState<unknown>(null);
  const form = useForm<ChangePasswordValues>({
    resolver: zodResolver(ChangePasswordSchema),
    defaultValues: { currentPassword: '', newPassword: '', confirmPassword: '' },
    mode: 'onSubmit',
  });

  const onSubmit = form.handleSubmit(
    async (values) => {
      setSubmitError(null);
      try {
        await mutation.trigger({ currentPassword: values.currentPassword, newPassword: values.newPassword });
        form.reset();
        clearSession();
        useSession.getState().setAnonymous();
        clearSessionScopedState();
        try {
          window.sessionStorage.setItem(SESSION_KEYS.flash, 'auth.passwordChanged');
        } catch {
          void 0;
        }
        assignLocation(consoleHref(base, locale, 'login'));
      } catch (error) {
        setSubmitError(error);
      }
    },
    (invalid) => {
      const first = Object.keys(invalid)[0];
      if (first !== undefined) form.setFocus(first as keyof ChangePasswordValues);
    },
  );

  return (
    <VStack
      gap={4}
      as="form"
      onSubmit={(event) => {
        event.preventDefault();
        void onSubmit(event);
      }}
    >
      <Controller
        control={form.control}
        name="currentPassword"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('currentPassword')}
            type="password"
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={mutation.isMutating}
            autoComplete="current-password"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: errors(fieldState.error.message ?? 'validation.currentPasswordRequired') }
                : undefined
            }
          />
        )}
      />
      <Controller
        control={form.control}
        name="newPassword"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('newPassword')}
            type="password"
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={mutation.isMutating}
            autoComplete="new-password"
            width="100%"
            description={t('passwordHint')}
            status={
              fieldState.error
                ? { type: 'error', message: errors(fieldState.error.message ?? 'validation.newPasswordRequired') }
                : undefined
            }
          />
        )}
      />
      <Controller
        control={form.control}
        name="confirmPassword"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('confirmPassword')}
            type="password"
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={mutation.isMutating}
            autoComplete="new-password"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: errors(fieldState.error.message ?? 'validation.confirmPasswordRequired') }
                : undefined
            }
          />
        )}
      />
      {submitError !== null ? <ErrorState error={submitError} compact /> : null}
      {submitFullWidth ? (
        <Button
          type="submit"
          variant="primary"
          label={mutation.isMutating ? t('changePasswordSubmitting') : t('changePassword')}
          isLoading={mutation.isMutating}
          isDisabled={mutation.isMutating}
          width="100%"
        />
      ) : (
        <HStack justify="start">
          <Button
            type="submit"
            variant="primary"
            label={mutation.isMutating ? t('changePasswordSubmitting') : t('changePassword')}
            isLoading={mutation.isMutating}
            isDisabled={mutation.isMutating}
          />
        </HStack>
      )}
    </VStack>
  );
}
