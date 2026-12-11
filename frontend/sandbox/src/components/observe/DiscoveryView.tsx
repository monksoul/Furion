'use client';

import { useTranslations } from 'next-intl';
import { useMemo } from 'react';
import { AlertTriangle, CheckCircle2, History, Layers, SearchX } from 'lucide-react';
import { VStack } from '@astryxdesign/core/VStack';
import { HStack } from '@astryxdesign/core/HStack';
import { Grid } from '@astryxdesign/core/Grid';
import { Text } from '@astryxdesign/core/Text';
import { Selector } from '@astryxdesign/core/Selector';
import { Icon } from '@astryxdesign/core/Icon';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Code } from '@astryxdesign/core/Code';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Section } from '@astryxdesign/core/Section';
import { List, ListItem } from '@astryxdesign/core/List';
import { useDiscovery, usePlugins } from '@/lib/api/hooks';
import { formatDateTime, formatNumber } from '@/lib/format';
import { pluginDisplayName, pluginNameMap } from '@/lib/observability';
import { setQueryValue, useQueryParams } from '@/lib/query';
import { useDesktop } from '@/lib/media';
import { useTableDensity } from '@/hooks/use-table-density';
import { useSession } from '@/stores/session';
import { useDiscoveryDeclarationLabel, useDiscoveryStatusLabel } from '@/hooks/use-enum-label';
import { useFocusSearch } from '@/hooks/use-focus-search';
import type { DotTone } from '@/lib/status-tone';
import { MetricTile } from '@/components/common/MetricTile';
import { CopyButton } from '@/components/common/CopyButton';
import { StatusLabel } from '@/components/common/StatusLabel';
import { PagedBufferView } from '@/components/common/buffer/PagedBufferView';

/** 发现状态对应的状态点语气 */
function discoveryStatusDotTone(status: string): DotTone {
  if (status === 'failed') return 'error';
  if (status === 'active') return 'success';
  return 'neutral';
}

/** 发现视图属性 */
export interface DiscoveryViewProps {
  /** 当前语言 */
  locale: string;
}

/** 发现记录视图 */
export function DiscoveryView({ locale }: DiscoveryViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const params = useQueryParams();
  const pluginFilter = params.get('plugin');
  const account = useSession((state) => state.account);
  const pluginList = usePlugins(account?.capabilities.pluginsView === true);
  const discovery = useDiscovery(pluginFilter);
  const desktop = useDesktop();
  const density = useTableDensity();
  const statusLabel = useDiscoveryStatusLabel();
  const declarationLabel = useDiscoveryDeclarationLabel();
  useFocusSearch();
  const records = useMemo(() => discovery.data?.items ?? [], [discovery.data?.items]);
  const summary = discovery.data?.summary;
  const pluginNames = useMemo(() => pluginNameMap(pluginList.data?.items), [pluginList.data?.items]);
  const pluginOptions = useMemo(() => {
    const ids = new Set<string>(discovery.data?.plugins ?? []);
    for (const record of records) {
      ids.add(record.pluginId);
    }
    return [
      { value: '', label: t('allPlugins') },
      ...[...ids]
        .filter((pluginId) => pluginId.length > 0)
        .sort()
        .map((pluginId) => ({
          value: pluginId,
          label: pluginDisplayName(pluginId, pluginNames, common('hostScope')),
        })),
    ];
  }, [common, discovery.data?.plugins, pluginNames, records, t]);
  const pluginLabel = (pluginId: string): string => pluginDisplayName(pluginId, pluginNames, common('hostScope'));

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <Text type="supporting" color="secondary">
          {t('discoveryScopeHint')}
        </Text>
        <PagedBufferView
          title={t('discoveryTitle')}
          filters={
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
              <Text type="supporting" color="secondary">
                {t('generatedAt')}: {summary !== undefined ? formatDateTime(summary.generatedAtUtc, locale) : '—'}
              </Text>
            </HStack>
          }
          refresh={{
            label: common('refresh'),
            isRefreshing: discovery.isValidating,
            onRefresh: () => void discovery.mutate(),
          }}
          status={{
            isLoading: discovery.isLoading,
            isValidating: discovery.isValidating,
            error: discovery.error,
            hasData: discovery.data !== undefined,
            isEmpty: false,
            onRetry: () => void discovery.mutate(),
          }}
          empty={null}
        >
          <VStack gap={3} width="100%">
            {pluginFilter !== null ? (
              <Text type="supporting" color="secondary">
                {t('discoveryFilterHint', { plugin: pluginLabel(pluginFilter) })}
              </Text>
            ) : null}

            {summary !== undefined ? (
              <Grid columns={{ minWidth: 160, max: 4, repeat: 'fit' }} gap={3}>
                <MetricTile
                  label={t('summaryTotal')}
                  value={formatNumber(summary.total, locale)}
                  icon={<Icon icon={Layers} size="sm" color="secondary" />}
                />
                <MetricTile
                  label={t('summaryActive')}
                  value={formatNumber(summary.active, locale)}
                  icon={<Icon icon={CheckCircle2} size="sm" color={summary.active > 0 ? 'success' : 'secondary'} />}
                />
                <MetricTile
                  label={t('summarySuperseded')}
                  value={formatNumber(summary.superseded, locale)}
                  icon={<Icon icon={History} size="sm" color="secondary" />}
                />
                <MetricTile
                  label={t('failed')}
                  value={formatNumber(summary.failed, locale)}
                  icon={<Icon icon={AlertTriangle} size="sm" color={summary.failed > 0 ? 'warning' : 'secondary'} />}
                />
              </Grid>
            ) : null}

            {records.length === 0 ? (
              <EmptyState
                headingLevel={3}
                title={t('noDiscovery')}
                description={t('noDiscoveryDescription')}
                icon={<Icon icon={SearchX} size="lg" color="secondary" />}
                isCompact
              />
            ) : desktop ? (
              <Table
                data={records}
                density={density}
                dividers="rows"
                hasHover
                textOverflow="truncate"
                columns={[
                  {
                    key: 'pluginId',
                    header: t('filterPlugin'),
                    width: pixel(140),
                    renderCell: (row) => (
                      <Text type="body" maxLines={1}>
                        {pluginLabel(String(row.pluginId ?? ''))}
                      </Text>
                    ),
                  },
                  {
                    key: 'family',
                    header: t('discoveryFamily'),
                    width: pixel(150),
                    renderCell: (row) => (
                      <Text type="code" maxLines={1}>
                        {String(row.family ?? '')}
                      </Text>
                    ),
                  },
                  {
                    key: 'contractTypeName',
                    header: t('discoveryContract'),
                    renderCell: (row) => (
                      <Text type="code" maxLines={1}>
                        {String(row.contractTypeName ?? '—')}
                      </Text>
                    ),
                  },
                  {
                    key: 'implementationTypeName',
                    header: t('discoveryImplementation'),
                    renderCell: (row) => (
                      <Text type="code" maxLines={1}>
                        {String(row.implementationTypeName ?? '')}
                      </Text>
                    ),
                  },
                  {
                    key: 'sourceAssembly',
                    header: t('discoveryAssembly'),
                    width: pixel(150),
                    renderCell: (row) => (
                      <Text type="body" maxLines={1}>
                        {String(row.sourceAssembly ?? '')}
                      </Text>
                    ),
                  },
                  {
                    key: 'declarationKind',
                    header: t('discoveryDeclaration'),
                    width: pixel(120),
                    renderCell: (row) => (
                      <Text type="body" maxLines={1}>
                        {declarationLabel(String(row.declarationKind ?? ''))}
                      </Text>
                    ),
                  },
                  {
                    key: 'status',
                    header: t('discoveryStatus'),
                    width: pixel(100),
                    renderCell: (row) => (
                      <StatusLabel
                        label={statusLabel(String(row.status ?? ''))}
                        tone={discoveryStatusDotTone(String(row.status ?? ''))}
                      />
                    ),
                  },
                  {
                    key: 'failureCode',
                    header: t('discoveryFailure'),
                    width: pixel(180),
                    renderCell: (row) =>
                      row.failureCode === null ? (
                        '—'
                      ) : (
                        <HStack gap={1} vAlign="center">
                          <Code>{String(row.failureCode)}</Code>
                          <CopyButton text={String(row.failureCode)} label={t('failureCode')} />
                        </HStack>
                      ),
                  },
                  {
                    key: 'timestampUtc',
                    header: t('discoveryTime'),
                    width: pixel(200),
                    renderCell: (row) => (
                      <Text type="body" hasTabularNumbers maxLines={1}>
                        {formatDateTime(String(row.timestampUtc ?? ''), locale)}
                      </Text>
                    ),
                  },
                ]}
              />
            ) : (
              <List hasDividers density={density}>
                {records.map((record, index) => (
                  <ListItem
                    key={record.timestampUtc + ':' + index}
                    label={
                      <HStack as="span" gap={2} vAlign="center" wrap="wrap">
                        <Text weight="semibold" maxLines={1}>
                          {pluginLabel(record.pluginId)}
                        </Text>
                        <Text type="code" maxLines={1}>
                          {record.family}
                        </Text>
                        <StatusLabel label={statusLabel(record.status)} tone={discoveryStatusDotTone(record.status)} />
                      </HStack>
                    }
                    description={
                      <VStack gap={1}>
                        <Text type="code" maxLines={1}>
                          {record.contractTypeName ?? '—'}
                        </Text>
                        <Text type="code" maxLines={1}>
                          {record.implementationTypeName}
                        </Text>
                        <Text type="supporting" color="secondary" maxLines={1}>
                          {declarationLabel(record.declarationKind)} · {record.sourceAssembly}
                        </Text>
                        <HStack gap={2} vAlign="center" wrap="wrap">
                          <Text type="supporting" color="secondary" hasTabularNumbers>
                            {formatDateTime(record.timestampUtc, locale)}
                          </Text>
                          {record.failureCode === null ? null : (
                            <HStack gap={1} vAlign="center">
                              <Code>{record.failureCode}</Code>
                              <CopyButton text={record.failureCode} label={t('failureCode')} />
                            </HStack>
                          )}
                        </HStack>
                      </VStack>
                    }
                  />
                ))}
              </List>
            )}
          </VStack>
        </PagedBufferView>
      </VStack>
    </Section>
  );
}
