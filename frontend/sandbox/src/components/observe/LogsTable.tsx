'use client';

import { useTranslations } from 'next-intl';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { Button } from '@astryxdesign/core/Button';
import { Table, pixel } from '@astryxdesign/core/Table';
import { formatDateTime } from '@/lib/format';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { useTableDensity } from '@/hooks/use-table-density';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { BufferPaging } from '@/components/common/buffer/use-buffer-paging';
import type { LogRow } from '@/lib/api/schemas';

/** 日志表格属性 */
export interface LogsTableProps {
  /** 当前页日志行 */
  items: LogRow[];
  /** 分页信息 */
  paging: BufferPaging;
  /** 当前语言 */
  locale: string;
  /** 查看某行详情 */
  onSelect: (row: LogRow | null) => void;
}

/** 日志表格 */
export function LogsTable({ items, paging, locale, onSelect }: LogsTableProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const density = useTableDensity();
  const rows = items.map((item, index) => ({ ...item, __rowId: index }));
  return (
    <Table
      plugins={paging.showPagination ? { pagination: paging.pagination } : undefined}
      data={rows}
      density={density}
      dividers="rows"
      hasHover
      textOverflow="truncate"
      rowIndexStart={(paging.currentPage - 1) * paging.pageSize + 1}
      rowCount={paging.total}
      columns={[
        {
          key: 'timestampUtc',
          header: t('logTime'),
          width: pixel(200),
          renderCell: (row) => (
            <Text type="body" hasTabularNumbers maxLines={1}>
              {formatDateTime(String(row.timestampUtc ?? ''), locale)}
            </Text>
          ),
        },
        {
          key: 'level',
          header: t('logLevel'),
          width: pixel(110),
          renderCell: (row) => (
            <LogLevelBadge level={String(row.level ?? '')} label={levelLabel(String(row.level ?? ''))} />
          ),
        },
        {
          key: 'category',
          header: t('logCategory'),
          width: pixel(200),
          renderCell: (row) => (
            <Text type="body" maxLines={1}>
              {String(row.category ?? '')}
            </Text>
          ),
        },
        {
          key: 'message',
          header: t('logMessage'),
          renderCell: (row) => (
            <VStack gap={0.5}>
              <Text type="body" maxLines={1}>
                {String(row.message ?? '')}
              </Text>
              {row.exception === null || row.exception === undefined ? null : (
                <Text type="supporting" color="secondary" maxLines={1}>
                  {String(row.exception)}
                </Text>
              )}
            </VStack>
          ),
        },
        {
          key: 'exception',
          header: common('actions'),
          width: pixel(110),
          renderCell: (row) => (
            <Button
              label={common('details')}
              variant="ghost"
              size="sm"
              onClick={() => onSelect(items[Number(row.__rowId)] ?? null)}
            />
          ),
        },
      ]}
    />
  );
}
