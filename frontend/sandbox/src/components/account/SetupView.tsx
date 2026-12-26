'use client';

import { useMemo, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { AppShell } from '@astryxdesign/core/AppShell';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Center } from '@astryxdesign/core/Center';
import { Divider } from '@astryxdesign/core/Divider';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { KeyRound } from 'lucide-react';
import { consoleHref } from '@/lib/api/base';
import { useAuthProviders, useFirstSetupStatus } from '@/lib/api/hooks';
import { useAdminBase } from '@/lib/location';
import { useQueryParams } from '@/lib/query';
import { ErrorState } from '@/components/common/ErrorState';
import { LoadingSection } from '@/components/common/LoadingSection';
import { SetupForm } from '@/components/account/SetupForm';
import { SetupPanel } from '@/components/account/SetupPanel';
import { setupLoginHref } from '@/components/account/setup-model';

/** 首次初始化页属性 */
export interface SetupViewProps {
  /** 当前语言 */
  locale: string;
}

/** 首次初始化页 */
export function SetupView({ locale }: SetupViewProps) {
  const t = useTranslations();
  const base = useAdminBase(locale);
  const params = useQueryParams();
  const providers = useAuthProviders();
  const setupProviderIds = useMemo(
    () => providers.data?.filter((provider) => provider.supportsSetup).map((provider) => provider.pluginId) ?? null,
    [providers.data],
  );
  const status = useFirstSetupStatus(setupProviderIds);
  const loginHref = useMemo(() => setupLoginHref(base, locale, params.get('returnTo')), [base, locale, params]);
  const overviewHref = useMemo(() => consoleHref(base, locale, 'overview'), [base, locale]);
  let content: ReactNode;

  if (providers.isLoading) {
    content = <LoadingSection rows={2} compact />;
  } else if (providers.error !== undefined && providers.error !== null) {
    content = (
      <VStack gap={3}>
        <ErrorState
          error={providers.error}
          onRetry={() => void providers.mutate()}
          isRetrying={providers.isValidating}
          compact
        />
        <Button label={t('setup.goLogin')} variant="secondary" href={loginHref} width="100%" />
      </VStack>
    );
  } else if (providers.data === undefined) {
    content = <LoadingSection rows={2} compact />;
  } else if (providers.data.length === 0) {
    content = (
      <EmptyState
        headingLevel={2}
        title={t('setup.noProvidersTitle')}
        description={t('setup.noProvidersDescription')}
        icon={<Icon icon={KeyRound} size="lg" color="secondary" />}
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
  } else if (status.isLoading) {
    content = <LoadingSection rows={2} compact />;
  } else if (status.error !== undefined && status.error !== null) {
    content = (
      <VStack gap={3}>
        <Banner
          role="alert"
          status="error"
          title={t('setup.statusErrorTitle')}
          description={t('setup.statusErrorDescription')}
          container="card"
          collapsible={false}
          endContent={
            <Button
              label={t('setup.retryStatus')}
              variant="secondary"
              size="sm"
              isLoading={status.isValidating}
              onClick={() => void status.mutate()}
            />
          }
        />
        <Button label={t('setup.goLogin')} variant="secondary" href={loginHref} width="100%" />
      </VStack>
    );
  } else if (status.data === undefined || status.data === null) {
    content = (
      <VStack gap={3}>
        <Banner
          role="alert"
          status="error"
          title={t('setup.statusErrorTitle')}
          description={t('setup.statusErrorDescription')}
          container="card"
          collapsible={false}
          endContent={
            <Button
              label={t('setup.retryStatus')}
              variant="secondary"
              size="sm"
              isLoading={status.isValidating}
              onClick={() => void status.mutate()}
            />
          }
        />
        <Button label={t('setup.goLogin')} variant="secondary" href={loginHref} width="100%" />
      </VStack>
    );
  } else if (!status.data.status.setupRequired) {
    content = (
      <VStack gap={4}>
        <Banner
          status="success"
          title={t('setup.completedTitle')}
          description={t('setup.completedDescription')}
          container="card"
          collapsible={false}
        />
        <HStack gap={2} wrap="wrap">
          <Button label={t('setup.goLogin')} variant="primary" href={loginHref} />
          <Button label={t('setup.goOverview')} variant="secondary" href={overviewHref} />
        </HStack>
      </VStack>
    );
  } else if (!status.data.status.setupAvailable) {
    content = (
      <VStack gap={4}>
        <Banner
          status="warning"
          title={t('setup.tokenUnavailableTitle')}
          description={t('setup.tokenUnavailableDescription')}
          container="card"
          collapsible={false}
          endContent={
            <Button
              label={t('setup.retryStatus')}
              variant="secondary"
              size="sm"
              isLoading={status.isValidating}
              onClick={() => void status.mutate()}
            />
          }
        />
      </VStack>
    );
  } else {
    content = (
      <VStack gap={4}>
        <Text type="supporting">{t('setup.intro')}</Text>
        <SetupForm providerId={status.data.providerId} loginHref={loginHref} />
        <Divider />
        <Text type="supporting">{t('setup.signInNote')}</Text>
      </VStack>
    );
  }

  const panel = <SetupPanel locale={locale}>{content}</SetupPanel>;

  return (
    <AppShell variant="wash">
      <Center axis="both" minHeight="100dvh" padding={5} width="100%">
        <VStack gap={4} width="100%" maxWidth={520}>
          <Card elevation="low">{panel}</Card>
        </VStack>
      </Center>
    </AppShell>
  );
}
