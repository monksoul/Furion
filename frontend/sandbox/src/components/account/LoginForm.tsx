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
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { VStack } from '@astryxdesign/core/VStack';
import { useAuthProviders } from '@/lib/api/hooks';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { LoginSchema, loginErrorMessage, type LoginValues } from '@/components/account/login-model';
import { useLoginSubmit } from '@/components/account/use-login-submit';
import { readRememberedUsername } from '@/lib/auth/remembered-username';

/** 登录表单属性 */
export interface LoginFormProps {
  /** 登录成功后跳回的站内地址 */
  returnTo: string;
}

/** 登录表单 */
export function LoginForm({ returnTo }: LoginFormProps) {
  const t = useTranslations();
  const providers = useAuthProviders();
  const [providerId, setProviderId] = useState<string | null>(null);
  const [remember, setRemember] = useState(false);
  const options = useMemo(
    () => (providers.data ?? []).map((provider) => ({ value: provider.pluginId, label: provider.displayName })),
    [providers.data],
  );
  const firstProvider = providers.data?.[0];
  const activeProvider = providerId ?? firstProvider?.pluginId ?? null;
  const form = useForm<LoginValues>({
    resolver: zodResolver(LoginSchema),
    defaultValues: { username: '', password: '' },
    mode: 'onSubmit',
  });
  const { submitting, error, submit } = useLoginSubmit(activeProvider, returnTo, remember);
  const onSubmit = form.handleSubmit((values) => void submit(values));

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
        void onSubmit(event);
      }}
    >
      {options.length === 1 && firstProvider !== undefined ? (
        <Text type="supporting">{t('auth.providerSingle', { provider: firstProvider.displayName })}</Text>
      ) : null}
      {options.length > 1 ? (
        <Selector
          label={t('auth.providerLabel')}
          options={options}
          value={activeProvider ?? ''}
          onChange={(value: string) => setProviderId(value)}
          width="100%"
        />
      ) : null}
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
      {error !== null ? (
        <Banner role="alert" status="error" title={loginErrorMessage(error, t)} container="card" collapsible={false} />
      ) : null}
      <CheckboxInput label={t('auth.rememberMe')} value={remember} onChange={setRemember} size="sm" />
      <Button
        type="submit"
        variant="primary"
        label={submitting ? t('auth.signingIn') : t('auth.signIn')}
        icon={<Icon icon={LogIn} size="sm" />}
        isLoading={submitting}
        isDisabled={activeProvider === null || submitting}
        width="100%"
      />
      <HStack gap={1} vAlign="center" justify="center" width="100%">
        <Text type="supporting" color="secondary">
          {t('auth.poweredBy')}
        </Text>
        <Link href="https://baiqian.com" target="_blank" rel="noopener noreferrer" label="baiqian" isStandalone>
          <img src="../../baiqian.svg" alt="" width={51} height={16} draggable={false} decoding="async" />
        </Link>
      </HStack>
    </VStack>
  );
}
