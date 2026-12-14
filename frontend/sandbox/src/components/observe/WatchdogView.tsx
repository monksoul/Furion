'use client';

import { useMemo } from 'react';
import { useTranslations } from 'next-intl';
import { AlertTriangle, ShieldAlert } from 'lucide-react';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { Banner } from '@astryxdesign/core/Banner';
import { Code } from '@astryxdesign/core/Code';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { HStack } from '@astryxdesign/core/HStack';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Section } from '@astryxdesign/core/Section';
import { Selector } from '@astryxdesign/core/Selector';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { usePlugins, useWatchdog } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import { formatDateTime, formatDuration } from '@/lib/format';
import { pluginDisplayName, pluginNameMap } from '@/lib/observability';
import { setQueryValue, useQueryParams } from '@/lib/query';
import { useDesktop } from '@/lib/media';
import { useTableDensity } from '@/hooks/use-table-density';
import { useSession } from '@/stores/session';
import { ObserveToolbar } from '@/components/observe/ObserveToolbar';

/** 看门狗明细单类条数选项 */
const WATCHDOG_LIMITS = [20, 50, 100, 200] as const;

/** 看门狗明细单类条数默认值 */
const DEFAULT_WATCHDOG_LIMIT = 100;

/** 读取地址里的单类条数 */
function readLimit(params: URLSearchParams): number {
  const parsed = Number(params.get('limit'));
  return (WATCHDOG_LIMITS as readonly number[]).includes(parsed) ? parsed : DEFAULT_WATCHDOG_LIMIT;
}

/** 看门狗明细视图 */
export function WatchdogView({ locale }: { locale: string }) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const params = useQueryParams();
  const pluginFilter = params.get('plugin');
  const limit = readLimit(params);
  const account = useSession((state) => state.account);
  const plugins = usePlugins(account?.capabilities.pluginsView === true);
  const watchdog = useWatchdog(pluginFilter, limit);
  const desktop = useDesktop();
  const density = useTableDensity();
  const pluginNames = useMemo(() => pluginNameMap(plugins.data?.items), [plugins.data?.items]);
  const timeouts = watchdog.data?.timeouts ?? [];
  const guards = watchdog.data?.guards ?? [];
  const unsupported = watchdog.error instanceof ApiError && watchdog.error.status === 404;
  const pluginLabel = (pluginId: string): string => pluginDisplayName(pluginId, pluginNames, common('hostScope'));
  const dispositionLabel = (disposition: string): string => {
    switch (disposition.toLowerCase()) {
      case 'canceled':
        return t('watchdogDispositionCanceled');
      case 'abandoned':
        return t('watchdogDispositionAbandoned');
      case 'gatewaytimeout':
        return t('watchdogDispositionGatewayTimeout');
      case 'hardabort':
        return t('watchdogDispositionHardAbort');
      case 'unknown':
        return t('watchdogDispositionUnknown');
      default:
        return disposition;
    }
  };
  const pluginIds = new Set<string>();
  for (const plugin of plugins.data?.items ?? []) pluginIds.add(plugin.pluginId);
  for (const row of timeouts) pluginIds.add(row.pluginId);
  for (const row of guards) pluginIds.add(row.pluginId);
  const pluginOptions = [
    { value: '', label: t('allPlugins') },
    ...[...pluginIds]
      .sort((left, right) => left.localeCompare(right))
      .map((pluginId) => ({
        value: pluginId,
        label: pluginDisplayName(pluginId, pluginNames, common('hostScope')),
      })),
  ];
  const limitOptions = WATCHDOG_LIMITS.map((value) => ({
    value: String(value),
    label: t('watchdogLimitOption', { count: value }),
  }));

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <Text type="supporting" color="secondary">
          {t('watchdogScopeHint')}
        </Text>
        <ObserveToolbar
          label={t('watchdogView')}
          refreshLabel={common('refresh')}
          isRefreshing={watchdog.isValidating}
          onRefresh={() => void watchdog.mutate()}
          startContent={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <Selector
                presentation="adaptive"
                label={t('filterPlugin')}
                isLabelHidden
                options={pluginOptions}
                value={pluginFilter ?? ''}
                onChange={(value) => setQueryValue('plugin', value.length > 0 ? value : null, 'replace')}
                width={200}
                size="sm"
              />
              <Selector
                presentation="adaptive"
                label={t('watchdogLimit')}
                isLabelHidden
                options={limitOptions}
                value={String(limit)}
                onChange={(value) =>
                  setQueryValue('limit', value === String(DEFAULT_WATCHDOG_LIMIT) ? null : value, 'replace')
                }
                width={120}
                size="sm"
              />
            </HStack>
          }
        />
        {unsupported ? (
          <Banner
            status="warning"
            title={t('watchdogUnsupportedTitle')}
            description={t('watchdogUnsupportedDescription')}
            collapsible={false}
          />
        ) : (
          <AsyncSection
            isLoading={watchdog.isLoading}
            isValidating={watchdog.isValidating}
            error={watchdog.error}
            hasData={watchdog.data !== undefined}
            isEmpty={timeouts.length === 0 && guards.length === 0}
            onRetry={() => void watchdog.mutate()}
            skeleton={<LoadingSection rows={6} compact />}
            empty={
              <EmptyState
                title={t('watchdogEmpty')}
                description={t('watchdogEmptyDescription')}
                icon={<Icon icon={ShieldAlert} size="lg" color="secondary" />}
                isCompact
              />
            }
          >
            <VStack gap={4} width="100%">
              <VStack gap={2} width="100%">
                <VStack gap={0.5}>
                  <Heading level={3}>{t('watchdogTimeoutsTitle')}</Heading>
                  <Text type="supporting" color="secondary">
                    {t('watchdogTimeoutsDescription')}
                  </Text>
                </VStack>
                {timeouts.length === 0 ? (
                  <EmptyState
                    title={t('watchdogNoTimeouts')}
                    description={t('watchdogNoTimeoutsDescription')}
                    icon={<Icon icon={AlertTriangle} size="lg" color="secondary" />}
                    isCompact
                  />
                ) : desktop ? (
                  <Table
                    data={timeouts}
                    density={density}
                    dividers="rows"
                    hasHover
                    textOverflow="truncate"
                    columns={[
                      {
                        key: 'pluginId',
                        header: t('watchdogPlugin'),
                        width: pixel(150),
                        renderCell: (row) => (
                          <Text type="body" maxLines={1}>
                            {pluginLabel(row.pluginId)}
                          </Text>
                        ),
                      },
                      {
                        key: 'phase',
                        header: t('watchdogPhase'),
                        width: pixel(140),
                        renderCell: (row) => (
                          <Text type="code" maxLines={1}>
                            {row.phase}
                          </Text>
                        ),
                      },
                      {
                        key: 'timeoutMs',
                        header: t('watchdogTimeoutMs'),
                        width: pixel(120),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers>
                            {formatDuration(row.timeoutMs, locale)}
                          </Text>
                        ),
                      },
                      {
                        key: 'elapsedMs',
                        header: t('watchdogElapsedMs'),
                        width: pixel(120),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers>
                            {formatDuration(row.elapsedMs, locale)}
                          </Text>
                        ),
                      },
                      {
                        key: 'disposition',
                        header: t('watchdogDisposition'),
                        width: pixel(140),
                        renderCell: (row) => (
                          <Text type="body" maxLines={1}>
                            {dispositionLabel(row.disposition)}
                          </Text>
                        ),
                      },
                      {
                        key: 'resourcesReleased',
                        header: t('watchdogResourcesReleased'),
                        width: pixel(120),
                        renderCell: (row) => (row.resourcesReleased ? common('yes') : common('no')),
                      },
                      {
                        key: 'timestampUtc',
                        header: t('watchdogTimestamp'),
                        width: pixel(200),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers maxLines={1}>
                            {formatDateTime(row.timestampUtc, locale)}
                          </Text>
                        ),
                      },
                    ]}
                  />
                ) : (
                  <List hasDividers density={density}>
                    {timeouts.map((row, index) => (
                      <ListItem
                        key={row.pluginId + ':' + row.timestampUtc + ':' + index}
                        label={
                          <HStack gap={2} vAlign="center" wrap="wrap">
                            <Text weight="semibold" maxLines={1}>
                              {pluginLabel(row.pluginId)}
                            </Text>
                            <Text type="code" maxLines={1}>
                              {row.phase}
                            </Text>
                          </HStack>
                        }
                        description={
                          <VStack gap={1}>
                            <Text type="supporting" color="secondary">
                              {t('watchdogTimeoutMs')}: {formatDuration(row.timeoutMs, locale)} ·{' '}
                              {t('watchdogElapsedMs')}: {formatDuration(row.elapsedMs, locale)}
                            </Text>
                            <Text type="supporting" color="secondary">
                              {t('watchdogDisposition')}: {dispositionLabel(row.disposition)} ·{' '}
                              {t('watchdogResourcesReleased')}: {row.resourcesReleased ? common('yes') : common('no')}
                            </Text>
                            <Text type="supporting" color="secondary" hasTabularNumbers>
                              {formatDateTime(row.timestampUtc, locale)}
                            </Text>
                          </VStack>
                        }
                      />
                    ))}
                  </List>
                )}
              </VStack>

              <VStack gap={2} width="100%">
                <VStack gap={0.5}>
                  <Heading level={3}>{t('watchdogGuardsTitle')}</Heading>
                  <Text type="supporting" color="secondary">
                    {t('watchdogGuardsDescription')}
                  </Text>
                </VStack>
                {guards.length === 0 ? (
                  <EmptyState
                    title={t('watchdogNoGuards')}
                    description={t('watchdogNoGuardsDescription')}
                    icon={<Icon icon={ShieldAlert} size="lg" color="secondary" />}
                    isCompact
                  />
                ) : desktop ? (
                  <Table
                    data={guards}
                    density={density}
                    dividers="rows"
                    hasHover
                    textOverflow="truncate"
                    columns={[
                      {
                        key: 'pluginId',
                        header: t('watchdogPlugin'),
                        width: pixel(150),
                        renderCell: (row) => (
                          <Text type="body" maxLines={1}>
                            {pluginLabel(row.pluginId)}
                          </Text>
                        ),
                      },
                      {
                        key: 'phase',
                        header: t('watchdogPhase'),
                        width: pixel(140),
                        renderCell: (row) => (
                          <Text type="code" maxLines={1}>
                            {row.phase}
                          </Text>
                        ),
                      },
                      {
                        key: 'scope',
                        header: t('watchdogScope'),
                        width: pixel(160),
                        renderCell: (row) => (
                          <Text type="code" maxLines={1}>
                            {row.scope}
                          </Text>
                        ),
                      },
                      {
                        key: 'startedAtUtc',
                        header: t('watchdogStartedAt'),
                        width: pixel(200),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers maxLines={1}>
                            {formatDateTime(row.startedAtUtc, locale)}
                          </Text>
                        ),
                      },
                      {
                        key: 'deadlineUtc',
                        header: t('watchdogDeadline'),
                        width: pixel(200),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers maxLines={1}>
                            {formatDateTime(row.deadlineUtc, locale)}
                          </Text>
                        ),
                      },
                    ]}
                  />
                ) : (
                  <List hasDividers density={density}>
                    {guards.map((row, index) => (
                      <ListItem
                        key={row.pluginId + ':' + row.startedAtUtc + ':' + index}
                        label={
                          <HStack gap={2} vAlign="center" wrap="wrap">
                            <Text weight="semibold" maxLines={1}>
                              {pluginLabel(row.pluginId)}
                            </Text>
                            <Code>{row.phase}</Code>
                          </HStack>
                        }
                        description={
                          <VStack gap={1}>
                            <Text type="supporting" color="secondary">
                              {t('watchdogScope')}: {row.scope}
                            </Text>
                            <Text type="supporting" color="secondary" hasTabularNumbers>
                              {t('watchdogStartedAt')}: {formatDateTime(row.startedAtUtc, locale)}
                            </Text>
                            <Text type="supporting" color="secondary" hasTabularNumbers>
                              {t('watchdogDeadline')}: {formatDateTime(row.deadlineUtc, locale)}
                            </Text>
                          </VStack>
                        }
                      />
                    ))}
                  </List>
                )}
              </VStack>
            </VStack>
          </AsyncSection>
        )}
      </VStack>
    </Section>
  );
}
