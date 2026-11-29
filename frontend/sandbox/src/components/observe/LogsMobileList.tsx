'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { formatDateTime } from '@/lib/format';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { useTableDensity } from '@/hooks/use-table-density';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { BufferPaging } from '@/components/common/buffer/use-buffer-paging';
import type { LogRow } from '@/lib/api/schemas';

/** 日志窄屏列表属性。 */
export interface LogsMobileListProps {
  /** 服务端返回的当前页日志行。 */
  items: LogRow[];
  /** 服务端分页信息。 */
  paging: BufferPaging;
  /** 当前语言，用于时间格式化。 */
  locale: string;
  /** 查看某行详情；行不存在时传 null。 */
  onSelect: (row: LogRow | null) => void;
}

/**
 * 日志窄屏列表
 *
 * 表格在窄屏降级为列表，行内容与表格列一致；分页使用紧凑样式。
 */
export function LogsMobileList({ items, paging, locale, onSelect }: LogsMobileListProps) {
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const density = useTableDensity();
  return (
    <Card padding={5}>
      <VStack gap={3} width="100%">
        <List hasDividers density={density}>
          {items.map((item, index) => (
            <ListItem
              key={item.timestampUtc + ':' + index}
              label={
                <HStack as="span" gap={2} vAlign="center" wrap="wrap">
                  <LogLevelBadge level={item.level} label={levelLabel(item.level)} />
                  <Text type="body" hasTabularNumbers>{formatDateTime(item.timestampUtc, locale)}</Text>
                </HStack>
              }
              description={
                <VStack gap={1}>
                  <Text type="body" maxLines={2}>{item.message}</Text>
                  {item.exception === null ? null : <Text type="supporting" color="secondary" maxLines={2}>{item.exception}</Text>}
                  <Text type="supporting" color="secondary" maxLines={1}>{item.category}</Text>
                </VStack>
              }
              endContent={(
                <Button label={common('details')} variant="ghost" size="sm" onClick={() => onSelect(item)} />
              )}
            />
          ))}
        </List>
        {paging.showPagination ? (
          <Pagination
            page={paging.currentPage}
            totalItems={paging.total}
            pageSize={paging.pageSize}
            variant="compact"
            size="sm"
            label={common('pagination')}
            onChange={paging.goToPage}
          />
        ) : null}
      </VStack>
    </Card>
  );
}
