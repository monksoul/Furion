'use client';

import { useTranslations } from 'next-intl';
import { ScrollText } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useAudits } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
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
  type AuditLimit
} from '@/components/plugins/audits/AuditsToolbar';
import { AuditsTable } from '@/components/plugins/audits/AuditsTable';
import { AuditsMobileList } from '@/components/plugins/audits/AuditsMobileList';

/** 审计视图属性。 */
export interface AuditsViewProps {
  /** 当前语言，用于时间格式化。 */
  locale: string;
}

/**
 * 读取地址里的单次读取条数。
 *
 * 只接受工具栏给出的四档；缺失或非法值回到宿主默认 100。
 */
function readLimit(params: URLSearchParams): AuditLimit {
  const parsed = Number(params.get('limit'));
  return (AUDIT_LIMITS as readonly number[]).includes(parsed) ? (parsed as AuditLimit) : DEFAULT_AUDIT_LIMIT;
}

/**
 * 审计存储不可用。
 *
 * `/plugins/audits` 的 503 是审计存储缺失的空 body 响应，与权限和网络错误分开呈现。
 */
function isStorageUnavailable(error: unknown): boolean {
  return error instanceof ApiError && error.status === 503;
}

/**
 * 宿主未提供审计接口。
 *
 * 404 表示当前宿主版本没有该端点；按能力缺失呈现，不当作权限或网络错误。
 */
function isEndpointMissing(error: unknown): boolean {
  return error instanceof ApiError && error.status === 404;
}

/**
 * 插件管理审计视图
 *
 * 只读台账，从新到旧展示动作、操作者与落盘状态码。条数是单次读取上限而不是总数；
 * 状态码只代表动作落盘时的记录，页面顶部单列说明它与最终响应的差异。
 * 审计存储不可用（503 空 body）时给专用错误态与重试入口，不按通用网络错误处理。
 */
export function AuditsView({ locale }: AuditsViewProps) {
  const t = useTranslations('plugins.audits');
  const params = useQueryParams();
  const desktop = useDesktop();
  const account = useSession((state) => state.account);
  const canView = account?.capabilities.pluginsView === true;
  const limit = readLimit(params);
  const audits = useAudits(limit, canView);
  const entries = audits.data ?? [];
  const storageUnavailable = isStorageUnavailable(audits.error);
  const endpointMissing = isEndpointMissing(audits.error);
  // 存储不可用或接口缺失且没有旧数据时只显示专用错误态，不叠加空态。
  const showList = !((storageUnavailable || endpointMissing) && entries.length === 0);

  const changeLimit = (next: AuditLimit): void => {
    setQueryValue('limit', next === DEFAULT_AUDIT_LIMIT ? null : String(next), 'replace');
  };
  const retry = (): void => { void audits.mutate(); };

  return (
    <CapabilityGate capability="pluginsView" locale={locale}>
      <VStack gap={4} width="100%">
        <Card padding={5}>
          <VStack gap={3}>
            <VStack gap={1}>
              <Heading level={2}>{t('title')}</Heading>
              <Text type="supporting" color="secondary">{t('description')}</Text>
            </VStack>
            <Banner status="info" title={t('statusNoteTitle')} description={t('statusNote')} collapsible={false} />
            <AuditsToolbar
              limit={limit}
              onLimitChange={changeLimit}
              isRefreshing={audits.isValidating}
              onRefresh={retry}
            />
            {storageUnavailable ? (
              <Banner
                role="alert"
                status="error"
                title={t('storageUnavailableTitle')}
                description={t('storageUnavailableDescription')}
                collapsible={false}
                endContent={(
                  <Button
                    label={t('storageUnavailableRetry')}
                    variant="secondary"
                    size="sm"
                    isLoading={audits.isValidating}
                    onClick={retry}
                  />
                )}
              />
            ) : null}
            {endpointMissing ? (
              <Banner
                status="warning"
                title={t('unsupportedTitle')}
                description={t('unsupportedDescription')}
                collapsible={false}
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
                empty={(
                  <EmptyState
                    title={t('emptyTitle')}
                    description={t('emptyDescription')}
                    icon={<Icon icon={ScrollText} size="lg" color="secondary" />}
                    isCompact
                  />
                )}
              >
                {desktop
                  ? <AuditsTable entries={entries} locale={locale} />
                  : <AuditsMobileList entries={entries} locale={locale} />}
              </AsyncSection>
            ) : null}
            <Text type="supporting" color="secondary">{t('retentionNote')}</Text>
          </VStack>
        </Card>
      </VStack>
    </CapabilityGate>
  );
}
