'use client';

import { useTranslations } from 'next-intl';
import { Text } from '@astryxdesign/core/Text';
import { Button } from '@astryxdesign/core/Button';
import { Table, pixel, proportional } from '@astryxdesign/core/Table';
import { formatDateTime } from '@/lib/format';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { useTableDensity } from '@/hooks/use-table-density';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import { EventPluginCell } from '@/components/common/buffer/EventRow';
import type { BufferPaging } from '@/components/common/buffer/use-buffer-paging';
import type { EventRow } from '@/lib/api/schemas';

/** 事件表格属性 */
export interface EventsTableProps {
  /** 当前页事件行 */
  items: EventRow[];
  /** 分页信息 */
  paging: BufferPaging;
  /** 当前语言 */
  locale: string;
  /** 查看某行负载 */
  onSelect: (event: EventRow | null) => void;
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 事件表格 */
export function EventsTable({ items, paging, locale, onSelect, pluginNames }: EventsTableProps) {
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
          header: t('eventTime'),
          width: pixel(200),
          renderCell: (row) => (
            <Text type="body" hasTabularNumbers maxLines={1}>
              {formatDateTime(String(row.timestampUtc ?? ''), locale)}
            </Text>
          ),
        },
        {
          key: 'pluginId',
          header: t('eventPlugin'),
          width: pixel(160),
          renderCell: (row) => (
            <EventPluginCell
              publisherId={typeof row.pluginId === 'string' ? row.pluginId : null}
              targetId={typeof row.targetPluginId === 'string' ? row.targetPluginId : null}
              hostLabel={common('hostScope')}
              publisherLabel={t('eventPublisher')}
              pluginNames={pluginNames}
            />
          ),
        },
        {
          key: 'eventType',
          header: t('eventType'),
          width: proportional(2, { minWidth: 260 }),
          renderCell: (row) => (
            <Text type="code" maxLines={1}>
              {String(row.eventType ?? '')}
            </Text>
          ),
        },
        {
          key: 'level',
          header: t('eventLevel'),
          width: pixel(110),
          renderCell: (row) => (
            <LogLevelBadge level={String(row.level ?? '')} label={levelLabel(String(row.level ?? ''))} />
          ),
        },
        {
          key: 'message',
          header: t('eventMessage'),
          renderCell: (row) => (
            <Text type="body" maxLines={2}>
              {String(row.message ?? '')}
            </Text>
          ),
        },
        {
          key: 'data',
          header: common('actions'),
          width: pixel(110),
          renderCell: (row) =>
            row.data === null ? (
              '—'
            ) : (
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
