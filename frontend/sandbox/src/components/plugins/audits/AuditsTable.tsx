'use client';

import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { Table, pixel, proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { pluginDisplayName } from '@/lib/observability';
import { useTableDensity } from '@/hooks/use-table-density';
import { CopyButton } from '@/components/common/CopyButton';
import { AuditOutcomeBadge } from '@/components/plugins/audits/AuditOutcomeBadge';
import type { AuditEntry } from '@/lib/api/schemas';

/** 审计记录表格属性 */
export interface AuditsTableProps {
  /** 审计记录 */
  entries: AuditEntry[];
  /** 当前语言 */
  locale: string;
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 审计记录表格 */
export function AuditsTable({ entries, locale, pluginNames }: AuditsTableProps) {
  const t = useTranslations('plugins.audits');
  const common = useTranslations('common');
  const density = useTableDensity();
  const rows = entries.map((entry, index) => ({ ...entry, __rowId: index }));
  return (
    <Table
      data={rows}
      density={density}
      dividers="rows"
      hasHover
      textOverflow="truncate"
      columns={[
        {
          key: 'timestampUtc',
          header: t('columnTime'),
          width: pixel(200),
          renderCell: (row) => (
            <Text type="body" hasTabularNumbers maxLines={1}>
              {formatDateTime(String(row.timestampUtc ?? ''), locale)}
            </Text>
          ),
        },
        {
          key: 'operator',
          header: t('columnOperator'),
          width: proportional(1, { minWidth: 90 }),
          renderCell: (row) => (
            <Text type="body" maxLines={1}>
              {String(row.operator ?? '')}
            </Text>
          ),
        },
        {
          key: 'action',
          header: t('columnAction'),
          width: proportional(1, { minWidth: 130 }),
          renderCell: (row) => (
            <Text type="code" maxLines={1}>
              {String(row.action ?? '')}
            </Text>
          ),
        },
        {
          key: 'target',
          header: t('columnTarget'),
          width: pixel(200),
          renderCell: (row) => {
            const action = String(row.action ?? '');
            const target = typeof row.target === 'string' && row.target.length > 0 ? row.target : null;
            if (target === null) {
              return (
                <Text type="supporting" color="secondary">
                  {action.startsWith('Host.') ? common('hostScope') : '—'}
                </Text>
              );
            }
            return (
              <Text type="body" maxLines={1}>
                {pluginDisplayName(target, pluginNames, common('hostScope'))}
              </Text>
            );
          },
        },
        {
          key: 'outcome',
          header: t('columnOutcome'),
          width: pixel(100),
          renderCell: (row) => <AuditOutcomeBadge outcome={String(row.outcome ?? '')} statusCode={row.statusCode} />,
        },
        {
          key: 'statusCode',
          header: t('columnStatusCode'),
          width: pixel(80),
          renderCell: (row) => (
            <Text type="body" hasTabularNumbers>
              {String(row.statusCode ?? '')}
            </Text>
          ),
        },
        {
          key: 'requestId',
          header: t('columnRequestId'),
          width: proportional(2, { minWidth: 170 }),
          renderCell: (row) =>
            typeof row.requestId !== 'string' || row.requestId.length === 0 ? (
              <Text type="supporting" color="secondary">
                —
              </Text>
            ) : (
              <HStack gap={1} vAlign="center">
                <Text type="code" maxLines={1}>
                  {row.requestId}
                </Text>
                <CopyButton text={row.requestId} label={t('copyRequestId')} />
              </HStack>
            ),
        },
      ]}
    />
  );
}
