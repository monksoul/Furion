'use client';

import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { KeyRound } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { initializeSetup } from '@/lib/api/hooks';
import { SESSION_KEYS } from '@/lib/constants';
import { errorMessageKey, errorNextStepKey } from '@/lib/errors';
import {
  SetupFormSchema,
  setupErrorField,
  setupErrorFieldMessage,
  type SetupFormValues,
} from '@/components/account/setup-model';
import { replaceLocation } from '@/components/account/navigation';

/** 首次初始化表单属性 */
export interface SetupFormProps {
  /** 身份插件标识 */
  providerId: string;
  /** 初始化成功后的登录地址 */
  loginHref: string;
}

/** 首次初始化表单 */
export function SetupForm({ providerId, loginHref }: SetupFormProps) {
  const t = useTranslations();
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const form = useForm<SetupFormValues>({
    resolver: zodResolver(SetupFormSchema),
    defaultValues: { token: '', username: '', displayName: '', password: '', confirmPassword: '' },
    mode: 'onSubmit',
  });

  const onSubmit = form.handleSubmit(async (values) => {
    setSubmitting(true);
    setError(null);
    form.clearErrors();
    try {
      await initializeSetup(providerId, {
        token: values.token,
        username: values.username,
        displayName: values.displayName.length > 0 ? values.displayName : undefined,
        password: values.password,
      });
      try {
        window.sessionStorage.setItem(SESSION_KEYS.flash, 'auth.setupComplete');
      } catch {
        void 0;
      }
      replaceLocation(loginHref);
    } catch (submitError) {
      setError(submitError);
      const field = setupErrorField(submitError);
      if (field !== null) form.setError(field, { message: setupErrorFieldMessage(submitError) });
    } finally {
      setSubmitting(false);
    }
  });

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
        name="token"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('setup.tokenLabel')}
            placeholder={t('setup.tokenPlaceholder')}
            description={t('setup.tokenHint')}
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={submitting}
            autoComplete="off"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: t(fieldState.error.message ?? 'validation.setupTokenRequired') }
                : undefined
            }
          />
        )}
      />
      <Controller
        control={form.control}
        name="username"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('setup.usernameLabel')}
            placeholder={t('setup.usernamePlaceholder')}
            description={t('setup.usernameHint')}
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={submitting}
            autoComplete="username"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: t(fieldState.error.message ?? 'validation.usernameRequired') }
                : undefined
            }
          />
        )}
      />
      <Controller
        control={form.control}
        name="displayName"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('setup.displayNameLabel')}
            placeholder={t('setup.displayNamePlaceholder')}
            value={field.value}
            onChange={field.onChange}
            isOptional
            isDisabled={submitting}
            autoComplete="nickname"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: t(fieldState.error.message ?? 'validation.displayNameTooLong') }
                : undefined
            }
          />
        )}
      />
      <Controller
        control={form.control}
        name="password"
        render={({ field, fieldState }) => (
          <TextInput
            label={t('setup.passwordLabel')}
            placeholder={t('setup.passwordPlaceholder')}
            description={t('setup.passwordHint')}
            type="password"
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={submitting}
            autoComplete="new-password"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: t(fieldState.error.message ?? 'validation.passwordRequired') }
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
            label={t('setup.confirmPasswordLabel')}
            placeholder={t('setup.confirmPasswordPlaceholder')}
            type="password"
            value={field.value}
            onChange={field.onChange}
            isRequired
            isDisabled={submitting}
            autoComplete="new-password"
            width="100%"
            status={
              fieldState.error
                ? { type: 'error', message: t(fieldState.error.message ?? 'validation.setupConfirmPasswordRequired') }
                : undefined
            }
          />
        )}
      />
      {error !== null ? (
        <Banner
          role="alert"
          status="error"
          title={t(errorMessageKey(error))}
          description={t(errorNextStepKey(error))}
          container="card"
          collapsible={false}
        />
      ) : null}
      <Button
        type="submit"
        variant="primary"
        label={submitting ? t('setup.submitting') : t('setup.submit')}
        icon={<Icon icon={KeyRound} size="sm" />}
        isLoading={submitting}
        isDisabled={submitting}
        width="100%"
      />
    </VStack>
  );
}
