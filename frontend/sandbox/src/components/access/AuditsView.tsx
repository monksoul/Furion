'use client';

import { useTranslations } from 'next-intl';
import { useMemo } from 'react';
import { ScrollText } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Section } from '@astryxdesign/core/Section';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useAudits, usePlugins } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import { pluginNameMap } from '@/lib/observability';
import { useDesktop } from '@/lib/media';
import { setQueryValue, useQueryParams } from '@/lib/query';
import { useSession } from '@/stores/session';
import { AsyncSection } from '@/components/common/AsyncSection';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { LoadingSection } from '@/components/common/LoadingSection';
import {
  AUDIT_LIMITS,
  AuditsToolbar,
  DEFAULT_AUDIT_LIMIT,
  type AuditLimit,
} from '@/components/access/audits/AuditsToolbar';
import { AuditsTable } from '@/components/access/audits/AuditsTable';
import { AuditsMobileList } from '@/components/access/audits/AuditsMobileList';

/** 审计视图属性 */
export interface AuditsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 读取地址里的读取条数 */
function readLimit(params: URLSearchParams): AuditLimit {
  const parsed = Number(params.get('limit'));
  return (AUDIT_LIMITS as readonly number[]).includes(parsed) ? (parsed as AuditLimit) : DEFAULT_AUDIT_LIMIT;
}

/** 是否审计存储不可用（503） */
function isStorageUnavailable(error: unknown): boolean {
  return error instanceof ApiError && error.status === 503;
}

/** 是否宿主没有审计接口（404） */
function isEndpointMissing(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}

/** 插件管理审计视图 */
export function AuditsView({ locale }: AuditsViewProps) {
  const t = useTranslations('access.audits');
  const params = useQueryParams();
  const desktop = useDesktop();
  const account = useSession((state) => state.account);
  const canView = account?.capabilities.auditsView === true;
  const canViewPlugins = account?.capabilities.pluginsView === true;
  const limit = readLimit(params);
  const audits = useAudits(limit, canView);
  const plugins = usePlugins(canViewPlugins);
  const pluginNames = useMemo(() => pluginNameMap(plugins.data?.items), [plugins.data?.items]);
  const entries = audits.data ?? [];
  const storageUnavailable = isStorageUnavailable(audits.error);
  const endpointMissing = isEndpointMissing(audits.error);
  const showList = !((storageUnavailable || endpointMissing) && entries.length === 0);

  const changeLimit = (next: AuditLimit): void => {
    setQueryValue('limit', next === DEFAULT_AUDIT_LIMIT ? null : String(next), 'replace');
  };
  const retry = (): void => {
    void audits.mutate();
  };

  return (
    <CapabilityGate capability="auditsView" locale={locale}>
      <Section variant="transparent" padding={4}>
        <VStack gap={3} width="100%">
          <HStack gap={3} justify="between" vAlign="center" wrap="wrap" width="100%">
            <Text type="supporting" color="secondary">
              {t('description')}
            </Text>
            <AuditsToolbar
              limit={limit}
              onLimitChange={changeLimit}
              isRefreshing={audits.isValidating}
              onRefresh={retry}
            />
          </HStack>
          <Banner status="info" title={t('statusNoteTitle')} description={t('statusNote')} collapsible={false} />
          <Text type="supporting" color="secondary">
            {t('scopeNote')}
          </Text>
          {endpointMissing ? (
            <Banner
              status="warning"
              title={t('unsupportedTitle')}
              description={t('unsupportedDescription')}
              collapsible={false}
            />
          ) : null}
          {storageUnavailable ? (
            <Banner
              role="alert"
              status="error"
              title={t('storageUnavailableTitle')}
              description={t('storageUnavailableDescription')}
              collapsible={false}
              endContent={
                <Button
                  label={t('storageUnavailableRetry')}
                  variant="secondary"
                  size="sm"
                  isLoading={audits.isValidating}
                  onClick={retry}
                />
              }
            />
          ) : null}
          {showList ? (
            <AsyncSection
              isLoading={audits.isLoading}
              isValidating={audits.isValidating}
              error={storageUnavailable || endpointMissing ? undefined : audits.error}
              hasData={audits.data !== undefined}
              isEmpty={entries.length === 0}
              onRetry={retry}
              skeleton={<LoadingSection rows={6} compact />}
              empty={
                <EmptyState
                  title={t('emptyTitle')}
                  description={t('emptyDescription')}
                  icon={<Icon icon={ScrollText} size="lg" color="secondary" />}
                  isCompact
                />
              }
            >
              {desktop ? (
                <AuditsTable entries={entries} locale={locale} pluginNames={pluginNames} />
              ) : (
                <AuditsMobileList entries={entries} locale={locale} pluginNames={pluginNames} />
              )}
            </AsyncSection>
          ) : null}
          <Text type="supporting" color="secondary">
            {t('retentionNote')}
          </Text>
        </VStack>
      </Section>
    </CapabilityGate>
  );
}
