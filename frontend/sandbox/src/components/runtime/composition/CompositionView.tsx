'use client';

import { useMemo } from 'react';
import { useTranslations } from 'next-intl';
import { Boxes, Layers3 } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { Collapsible } from '@astryxdesign/core/Collapsible';
import { Divider } from '@astryxdesign/core/Divider';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { Section } from '@astryxdesign/core/Section';
import { StackItem } from '@astryxdesign/core/Stack';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useComposition, usePlugins } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import type { ServiceRegistration } from '@/lib/api/schemas';
import { pluginDisplayName, pluginNameMap } from '@/lib/observability';
import { useDesktop } from '@/lib/media';
import { useTableDensity } from '@/hooks/use-table-density';
import { useSession } from '@/stores/session';
import type { Density } from '@/stores/preferences';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { RefreshToolbar } from '@/components/common/RefreshToolbar';

/** 服务注册分组属性 */
interface ServiceGroup {
  /** 程序集简单名 */
  assembly: string;
  /** 该程序集下的注册记录 */
  rows: ServiceRegistration[];
}

/** 按程序集把服务注册分组并按程序集名排序 */
function groupServicesByAssembly(services: ServiceRegistration[], unknownLabel: string): ServiceGroup[] {
  const buckets = new Map<string, ServiceRegistration[]>();
  for (const service of services) {
    const assembly = service.serviceAssemblyName.length > 0 ? service.serviceAssemblyName : unknownLabel;
    const bucket = buckets.get(assembly);
    if (bucket === undefined) buckets.set(assembly, [service]);
    else bucket.push(service);
  }
  return Array.from(buckets.entries())
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([assembly, rows]) => ({ assembly, rows }));
}

/** 服务注册表格与列表属性 */
interface ServiceListProps {
  /** 该分组的服务注册记录 */
  services: ServiceRegistration[];
  /** 是否桌面宽度 */
  desktop: boolean;
  /** 表格密度 */
  density: Density;
  /** 来源展示名 */
  sourceLabel: (source: string) => string;
  /** 生命周期展示名 */
  lifetimeLabel: (lifetime: string) => string;
}

/** 单个程序集下的服务注册表格与列表 */
function ServiceList({ services, desktop, density, sourceLabel, lifetimeLabel }: ServiceListProps) {
  const t = useTranslations('runtime');
  return desktop ? (
    <Table
      data={services}
      density={density}
      dividers="rows"
      hasHover
      textOverflow="truncate"
      columns={[
        {
          key: 'serviceTypeName',
          header: t('compositionServiceType'),
          renderCell: (row) => (
            <Text type="code" maxLines={1}>
              {row.serviceTypeName}
            </Text>
          ),
        },
        {
          key: 'implementationTypeName',
          header: t('compositionImplementation'),
          renderCell: (row) => (
            <Text type="code" maxLines={1}>
              {row.implementationTypeName ?? t('compositionFactoryRegistration')}
            </Text>
          ),
        },
        {
          key: 'lifetime',
          header: t('compositionLifetime'),
          width: pixel(110),
          renderCell: (row) => <Badge variant="neutral" label={lifetimeLabel(row.lifetime)} />,
        },
        {
          key: 'source',
          header: t('compositionSource'),
          width: pixel(110),
          renderCell: (row) => <Badge variant="neutral" label={sourceLabel(row.source)} />,
        },
        {
          key: 'count',
          header: t('compositionCount'),
          width: pixel(90),
          renderCell: (row) => (
            <Text type="body" hasTabularNumbers>
              {row.count}
            </Text>
          ),
        },
      ]}
    />
  ) : (
    <List hasDividers density={density}>
      {services.map((row, index) => (
        <ListItem
          key={row.serviceTypeName + '|' + row.lifetime + '|' + row.source + '|' + index}
          startContent={<Icon icon={Layers3} size="sm" color="secondary" />}
          label={
            <Text type="code" maxLines={1}>
              {row.serviceTypeName}
            </Text>
          }
          description={
            <VStack gap={0.5}>
              <Text type="supporting" color="secondary">
                {t('compositionImplementation')}: {row.implementationTypeName ?? t('compositionFactoryRegistration')}
              </Text>
              <Text type="supporting" color="secondary">
                {t('compositionLifetime')}: {lifetimeLabel(row.lifetime)} · {t('compositionSource')}:{' '}
                {sourceLabel(row.source)} · {t('compositionCount')}: {row.count}
              </Text>
            </VStack>
          }
        />
      ))}
    </List>
  );
}

/** 模块装配快照视图 */
export function CompositionView() {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const account = useSession((state) => state.account);
  const plugins = usePlugins(account?.capabilities.pluginsView === true);
  const composition = useComposition(true);
  const desktop = useDesktop();
  const density = useTableDensity();
  const pluginNames = useMemo(() => pluginNameMap(plugins.data?.items), [plugins.data?.items]);
  const modules = composition.data?.modules ?? [];
  const services = useMemo(() => composition.data?.services ?? [], [composition.data?.services]);
  const serviceGroups = useMemo(
    () => groupServicesByAssembly(services, t('compositionServiceAssemblyUnknown')),
    [services, t],
  );
  const unsupported = composition.error instanceof ApiError && composition.error.status === 404;
  const pluginLabel = (pluginId: string): string => pluginDisplayName(pluginId, pluginNames, common('hostScope'));
  const sourceLabel = (source: string): string => {
    switch (source.toLowerCase()) {
      case 'platform':
        return t('compositionSourcePlatform');
      case 'host':
        return t('compositionSourceHost');
      case 'plugin':
        return t('compositionSourcePlugin');
      case 'unknown':
        return t('compositionSourceUnknown');
      default:
        return source;
    }
  };
  const lifetimeLabel = (lifetime: string): string => {
    switch (lifetime.toLowerCase()) {
      case 'singleton':
        return t('compositionLifetimeSingleton');
      case 'scoped':
        return t('compositionLifetimeScoped');
      case 'transient':
        return t('compositionLifetimeTransient');
      default:
        return lifetime;
    }
  };

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <RefreshToolbar
          label={t('compositionView')}
          startContent={
            <Text type="supporting" color="secondary">
              {t('compositionScopeHint')}
            </Text>
          }
          refreshLabel={common('refresh')}
          isRefreshing={composition.isValidating}
          onRefresh={() => void composition.mutate()}
        />
        {unsupported ? (
          <EmptyState
            title={t('compositionUnsupportedTitle')}
            description={t('compositionUnsupportedDescription')}
            icon={<Icon icon={Layers3} size="lg" color="secondary" />}
            isCompact
          />
        ) : (
          <AsyncSection
            isLoading={composition.isLoading}
            isValidating={composition.isValidating}
            error={composition.error}
            hasData={composition.data !== undefined}
            isEmpty={modules.length === 0 && services.length === 0}
            onRetry={() => void composition.mutate()}
            skeleton={<LoadingSection rows={6} compact />}
            empty={
              <EmptyState
                title={t('compositionEmpty')}
                description={t('compositionEmptyDescription')}
                icon={<Icon icon={Layers3} size="lg" color="secondary" />}
                isCompact
              />
            }
          >
            <VStack gap={5} width="100%">
              <VStack gap={2} width="100%">
                <VStack gap={0.5}>
                  <Heading level={3}>
                    {t('compositionModulesTitle')} <Badge variant="neutral" label={String(modules.length)} />
                  </Heading>
                  <Text type="supporting" color="secondary">
                    {t('compositionModulesDescription')}
                  </Text>
                </VStack>
                {modules.length === 0 ? (
                  <EmptyState title={t('compositionNoModules')} isCompact />
                ) : desktop ? (
                  <Table
                    data={modules}
                    density={density}
                    dividers="rows"
                    hasHover
                    textOverflow="truncate"
                    columns={[
                      {
                        key: 'index',
                        header: t('compositionIndex'),
                        width: pixel(80),
                        renderCell: (row) => (
                          <Text type="body" hasTabularNumbers>
                            {row.index}
                          </Text>
                        ),
                      },
                      {
                        key: 'moduleTypeName',
                        header: t('compositionModuleType'),
                        renderCell: (row) => (
                          <Text type="code" maxLines={1}>
                            {row.moduleTypeName}
                          </Text>
                        ),
                      },
                      {
                        key: 'assemblyName',
                        header: t('compositionAssembly'),
                        width: pixel(160),
                        renderCell: (row) => (
                          <Text type="code" maxLines={1}>
                            {row.assemblyName}
                          </Text>
                        ),
                      },
                      {
                        key: 'pluginId',
                        header: t('compositionPlugin'),
                        width: pixel(150),
                        renderCell: (row) => (
                          <Text type="body" maxLines={1}>
                            {row.pluginId === null ? common('hostScope') : pluginLabel(row.pluginId)}
                          </Text>
                        ),
                      },
                      {
                        key: 'source',
                        header: t('compositionSource'),
                        width: pixel(110),
                        renderCell: (row) => <Badge variant="neutral" label={sourceLabel(row.source)} />,
                      },
                      {
                        key: 'ordering',
                        header: t('compositionOrdering'),
                        renderCell: (row) =>
                          row.afterTypeNames.length === 0 && row.beforeTypeNames.length === 0 ? (
                            <Text type="supporting" color="secondary">
                              —
                            </Text>
                          ) : (
                            <VStack gap={0.5}>
                              {row.afterTypeNames.length > 0 ? (
                                <Text type="supporting" color="secondary">
                                  {t('compositionAfterTypes', { names: row.afterTypeNames.join(', ') })}
                                </Text>
                              ) : null}
                              {row.beforeTypeNames.length > 0 ? (
                                <Text type="supporting" color="secondary">
                                  {t('compositionBeforeTypes', { names: row.beforeTypeNames.join(', ') })}
                                </Text>
                              ) : null}
                            </VStack>
                          ),
                      },
                    ]}
                  />
                ) : (
                  <List hasDividers density={density}>
                    {modules.map((row) => (
                      <ListItem
                        key={row.index}
                        startContent={<Icon icon={Boxes} size="sm" color="secondary" />}
                        label={
                          <Text type="code" maxLines={1}>
                            {row.moduleTypeName}
                          </Text>
                        }
                        description={
                          <VStack gap={0.5}>
                            <Text type="supporting" color="secondary">
                              {t('compositionIndex')}: {row.index} · {t('compositionSource')}: {sourceLabel(row.source)}
                            </Text>
                            <Text type="supporting" color="secondary">
                              {row.pluginId === null ? common('hostScope') : pluginLabel(row.pluginId)} ·{' '}
                              {row.assemblyName}
                            </Text>
                            {row.afterTypeNames.length > 0 ? (
                              <Text type="supporting" color="secondary">
                                {t('compositionAfterTypes', { names: row.afterTypeNames.join(', ') })}
                              </Text>
                            ) : null}
                            {row.beforeTypeNames.length > 0 ? (
                              <Text type="supporting" color="secondary">
                                {t('compositionBeforeTypes', { names: row.beforeTypeNames.join(', ') })}
                              </Text>
                            ) : null}
                          </VStack>
                        }
                      />
                    ))}
                  </List>
                )}
              </VStack>

              <VStack gap={2} width="100%">
                <VStack gap={0.5}>
                  <Heading level={3}>
                    {t('compositionServicesTitle')} <Badge variant="neutral" label={String(services.length)} />
                  </Heading>
                  <Text type="supporting" color="secondary">
                    {t('compositionServicesDescription')}
                  </Text>
                </VStack>
                {serviceGroups.length === 0 ? (
                  <EmptyState title={t('compositionNoServices')} isCompact />
                ) : (
                  <VStack gap={4} width="100%">
                    {serviceGroups.map((group) => (
                      <Collapsible
                        key={group.assembly}
                        defaultIsOpen={false}
                        trigger={
                          <HStack gap={2} vAlign="center" width="100%">
                            <Text type="body" weight="bold">
                              {group.assembly}
                            </Text>
                            <Badge
                              variant="neutral"
                              label={t('compositionServiceGroupCount', { count: group.rows.length })}
                            />
                            <StackItem size="fill">
                              <Divider />
                            </StackItem>
                          </HStack>
                        }
                      >
                        <VStack paddingBlockStart={2} width="100%">
                          <ServiceList
                            services={group.rows}
                            desktop={desktop}
                            density={density}
                            sourceLabel={sourceLabel}
                            lifetimeLabel={lifetimeLabel}
                          />
                        </VStack>
                      </Collapsible>
                    ))}
                  </VStack>
                )}
              </VStack>
            </VStack>
          </AsyncSection>
        )}
      </VStack>
    </Section>
  );
}
