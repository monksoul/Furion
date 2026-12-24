'use client';

import { useTranslations } from 'next-intl';
import { Link2 } from 'lucide-react';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack } from '@astryxdesign/core/HStack';
import { Table, pixel } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { useDesktop } from '@/lib/media';
import { useTableDensity } from '@/hooks/use-table-density';
import { PluginDetailCard } from '@/components/plugins/detail/PluginDetailCard';
import type { PluginDetail } from '@/lib/api/schemas';

/** 端点安全约束 */
function EndpointSecurity({
  endpoint,
  t,
}: {
  endpoint: PluginDetail['endpoints'][number];
  t: ReturnType<typeof useTranslations<'plugins'>>;
}) {
  const callers = endpoint.interopCallers ?? [];
  const realms = endpoint.realms ?? [];
  const hasIntegrity = endpoint.integrity !== null && endpoint.integrity !== undefined && endpoint.integrity.length > 0;
  if (!hasIntegrity && endpoint.interopOnly !== true && callers.length === 0 && realms.length === 0) {
    return (
      <Text type="supporting" color="secondary">
        —
      </Text>
    );
  }
  return (
    <VStack gap={1}>
      {hasIntegrity ? (
        <Text type="supporting" color="secondary">
          {t('endpointIntegrity')}: {endpoint.integrity}
        </Text>
      ) : null}
      {endpoint.interopOnly === true ? (
        <Text type="supporting" color="secondary">
          {t('endpointInteropOnly')}
        </Text>
      ) : null}
      {callers.length > 0 ? (
        <Text type="supporting" color="secondary">
          {t('endpointInteropCallers')}: {callers.join(', ')}
        </Text>
      ) : null}
      {realms.length > 0 ? (
        <Text type="supporting" color="secondary">
          {t('endpointRealms')}: {realms.join(', ')}
        </Text>
      ) : null}
    </VStack>
  );
}

/** 端点属性 */
export interface PluginEndpointsCardProps {
  /** 插件公开端点 */
  endpoints: PluginDetail['endpoints'];
}

/** 插件端点 */
export function PluginEndpointsCard({ endpoints }: PluginEndpointsCardProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const desktop = useDesktop();
  const density = useTableDensity();

  return (
    <PluginDetailCard title={t('endpoints')} description={t('endpointsDescription')} count={endpoints.length}>
      {endpoints.length === 0 ? (
        <EmptyState title={t('noEndpoints')} icon={<Icon icon={Link2} size="lg" color="secondary" />} isCompact />
      ) : desktop ? (
        <Table
          data={endpoints}
          density={density}
          dividers="rows"
          columns={[
            {
              key: 'method',
              header: t('endpointMethod'),
              width: pixel(96),
              renderCell: (row) => (
                <Text type="code" maxLines={1}>
                  {row.method}
                </Text>
              ),
            },
            {
              key: 'path',
              header: t('endpointPath'),
              renderCell: (row) => (
                <Text type="code" maxLines={1}>
                  {row.path}
                </Text>
              ),
            },
            {
              key: 'description',
              header: t('endpointDescription'),
              renderCell: (row) =>
                row.description === null || row.description === undefined || row.description.length === 0 ? (
                  '—'
                ) : (
                  <Text type="supporting" maxLines={2}>
                    {row.description}
                  </Text>
                ),
            },
            {
              key: 'security',
              header: t('endpointSecurity'),
              renderCell: (row) => <EndpointSecurity endpoint={row} t={t} />,
            },
            {
              key: 'permission',
              header: t('endpointPermission'),
              renderCell: (row) =>
                row.permission === null ? (
                  '—'
                ) : (
                  <Text type="code" maxLines={1}>
                    {row.permission}
                  </Text>
                ),
            },
            {
              key: 'access',
              header: t('endpointAccess'),
              width: pixel(120),
              renderCell: (row) =>
                row.anonymous
                  ? t('endpointAccessAnonymous')
                  : row.permission === null
                    ? t('endpointAccessAuthenticated')
                    : t('endpointAccessPermission'),
            },
            {
              key: 'anonymous',
              header: t('endpointAnonymous'),
              width: pixel(112),
              renderCell: (row) => (row.anonymous ? common('yes') : common('no')),
            },
          ]}
        />
      ) : (
        <List hasDividers density={density}>
          {endpoints.map((endpoint, index) => (
            <ListItem
              key={endpoint.method + ':' + endpoint.path + ':' + index}
              label={
                <Text type="code" maxLines={1}>
                  {endpoint.method} {endpoint.path}
                </Text>
              }
              description={
                <VStack gap={1}>
                  <Text type="supporting" color="secondary" maxLines={2}>
                    {t('endpointDescription')}:{' '}
                    {endpoint.description === null ||
                    endpoint.description === undefined ||
                    endpoint.description.length === 0
                      ? '—'
                      : endpoint.description}
                  </Text>
                  <HStack gap={2} vAlign="center" wrap="wrap">
                    <Text type="supporting" color="secondary">
                      {t('endpointPermission')}: {endpoint.permission ?? '—'}
                    </Text>
                    <Text type="supporting" color="secondary">
                      {t('endpointAccess')}:{' '}
                      {endpoint.anonymous
                        ? t('endpointAccessAnonymous')
                        : endpoint.permission === null
                          ? t('endpointAccessAuthenticated')
                          : t('endpointAccessPermission')}
                    </Text>
                  </HStack>
                  <EndpointSecurity endpoint={endpoint} t={t} />
                </VStack>
              }
            />
          ))}
        </List>
      )}
    </PluginDetailCard>
  );
}
