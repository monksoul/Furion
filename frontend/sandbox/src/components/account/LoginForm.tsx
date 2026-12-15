'use client';

import { useEffect, useMemo, useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslations } from 'next-intl';
import { LogIn } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { getApiBase } from '@/lib/api/base';
import { useAuthProviders } from '@/lib/api/hooks';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { BaiqianSupport } from '@/components/common/BaiqianSupport';
import { useAdminBase } from '@/lib/location';
import {
  LoginSchema,
  externalChallengeHref,
  externalLoginCallbackHref,
  loginErrorMessage,
  type LoginValues,
} from '@/components/account/login-model';
import { useLoginSubmit } from '@/components/account/use-login-submit';
import { readRememberedUsername } from '@/lib/auth/remembered-username';
import { assignLocation } from '@/components/account/navigation';

/** 登录表单属性 */
export interface LoginFormProps {
  /** 当前语言 */
  locale: string;
  /** 登录成功后跳回的站内地址 */
  returnTo: string;
}

/** 登录表单 */
export function LoginForm({ locale, returnTo }: LoginFormProps) {
  const t = useTranslations();
  const base = useAdminBase(locale);
  const providers = useAuthProviders();
  const [providerId, setProviderId] = useState<string | null>(null);
  const [remember, setRemember] = useState(false);
  const [redirecting, setRedirecting] = useState(false);
  const options = useMemo(
    () => (providers.data ?? []).map((provider) => ({ value: provider.pluginId, label: provider.displayName })),
    [providers.data],
  );
  const firstProvider = providers.data?.[0];
  const activeProviderId = providerId ?? firstProvider?.pluginId ?? null;
  const activeProvider = providers.data?.find((provider) => provider.pluginId === activeProviderId);
  const isChallenge = activeProvider?.supportsChallenge === true;
  const form = useForm<LoginValues>({
    resolver: zodResolver(LoginSchema),
    defaultValues: { username: '', password: '' },
    mode: 'onSubmit',
  });
  const { submitting, error, submit } = useLoginSubmit(activeProviderId, returnTo, remember);
  const onSubmit = form.handleSubmit((values) => void submit(values));

  const startExternalLogin = (): void => {
    if (activeProvider === undefined || !activeProvider.supportsChallenge) return;
    setRedirecting(true);
    const callbackHref = externalLoginCallbackHref(base, locale, returnTo);
    assignLocation(externalChallengeHref(activeProvider.pluginId, getApiBase(), callbackHref));
  };

  useEffect(() => {
    const saved = readRememberedUsername();
    if (saved !== null) {
      form.setValue('username', saved);
      setRemember(true);
    }
  }, [form]);

  if (providers.isLoading) return <LoadingSection rows={2} compact />;
  if (providers.error !== undefined && providers.error !== null) {
    return (
      <ErrorState
        error={providers.error}
        onRetry={() => void providers.mutate()}
        isRetrying={providers.isValidating}
        compact
      />
    );
  }
  if (providers.data === undefined) return <LoadingSection rows={2} compact />;
  if (options.length === 0) {
    return (
      <EmptyState
        headingLevel={2}
        title={t('auth.noProvidersTitle')}
        description={t('auth.noProvidersMessage')}
        icon={<Icon icon={LogIn} size="lg" color="secondary" />}
        isCompact
        actions={
          <Button
            label={t('common.retry')}
            variant="secondary"
            isLoading={providers.isValidating}
            onClick={() => void providers.mutate()}
          />
        }
      />
    );
  }

  return (
    <VStack
      gap={4}
      as="form"
      onSubmit={(event) => {
        event.preventDefault();
        if (!isChallenge) void onSubmit(event);
      }}
    >
      {options.length === 1 && firstProvider !== undefined ? (
        <Text type="supporting">{t('auth.providerSingle', { provider: firstProvider.displayName })}</Text>
      ) : null}
      {options.length > 1 ? (
        <Selector
          presentation="adaptive"
          label={t('auth.providerLabel')}
          options={options}
          value={activeProviderId ?? ''}
          onChange={(value: string) => {
            setProviderId(value);
            setRedirecting(false);
          }}
          width="100%"
        />
      ) : null}
      {!isChallenge ? (
        <>
          <Controller
            control={form.control}
            name="username"
            render={({ field, fieldState }) => (
              <TextInput
                label={t('account.username')}
                placeholder={t('auth.usernamePlaceholder')}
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
            name="password"
            render={({ field, fieldState }) => (
              <TextInput
                label={t('auth.passwordLabel')}
                placeholder={t('auth.passwordPlaceholder')}
                type="password"
                value={field.value}
                onChange={field.onChange}
                isRequired
                isDisabled={submitting}
                autoComplete="current-password"
                width="100%"
                status={
                  fieldState.error
                    ? { type: 'error', message: t(fieldState.error.message ?? 'validation.passwordRequired') }
                    : undefined
                }
              />
            )}
          />
        </>
      ) : activeProvider !== undefined ? (
        <Text type="supporting">{t('auth.externalLoginHint', { provider: activeProvider.displayName })}</Text>
      ) : null}
      {error !== null ? (
        <Banner role="alert" status="error" title={loginErrorMessage(error, t)} container="card" collapsible={false} />
      ) : null}
      {!isChallenge ? (
        <CheckboxInput
          label={t('auth.rememberMe')}
          description={t('auth.rememberMeHint')}
          value={remember}
          onChange={setRemember}
          size="sm"
        />
      ) : null}
      {isChallenge ? (
        <Button
          type="button"
          variant="primary"
          label={
            redirecting
              ? t('auth.redirecting')
              : t('auth.continueWithProvider', { provider: activeProvider?.displayName ?? '' })
          }
          icon={<Icon icon={LogIn} size="sm" />}
          isLoading={redirecting}
          isDisabled={activeProvider === undefined || redirecting}
          onClick={startExternalLogin}
          width="100%"
        />
      ) : (
        <Button
          type="submit"
          variant="primary"
          label={submitting ? t('auth.signingIn') : t('auth.signIn')}
          icon={<Icon icon={LogIn} size="sm" />}
          isLoading={submitting}
          isDisabled={activeProviderId === null || submitting}
          width="100%"
        />
      )}
      <HStack gap={1} vAlign="center" justify="center" width="100%">
        <BaiqianSupport />
      </HStack>
    </VStack>
  );
}
