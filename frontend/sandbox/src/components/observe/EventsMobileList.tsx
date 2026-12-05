'use client';

import { useTranslations } from 'next-intl';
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
import { EventPluginCell } from '@/components/common/buffer/EventRow';
import type { BufferPaging } from '@/components/common/buffer/use-buffer-paging';
import type { EventRow } from '@/lib/api/schemas';

/** 事件窄屏列表属性 */
export interface EventsMobileListProps {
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

/** 事件窄屏列表 */
export function EventsMobileList({ items, paging, locale, onSelect, pluginNames }: EventsMobileListProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const density = useTableDensity();

  return (
    <VStack gap={3} width="100%">
      <List hasDividers density={density}>
        {items.map((item, index) => (
          <ListItem
            key={item.timestampUtc + ':' + index}
            label={
              <HStack as="span" gap={2} vAlign="center" wrap="wrap">
                <LogLevelBadge level={item.level} label={levelLabel(item.level)} />
                <Text type="body" hasTabularNumbers>
                  {formatDateTime(item.timestampUtc, locale)}
                </Text>
              </HStack>
            }
            description={
              <VStack gap={1}>
                <EventPluginCell
                  publisherId={item.pluginId ?? null}
                  targetId={item.targetPluginId ?? null}
                  hostLabel={common('hostScope')}
                  publisherLabel={t('eventPublisher')}
                  pluginNames={pluginNames}
                />
                <Text type="code" maxLines={1}>
                  {item.eventType}
                </Text>
                <Text type="body" maxLines={3}>
                  {item.message}
                </Text>
              </VStack>
            }
            endContent={
              item.data === null ? null : (
                <Button label={common('details')} variant="ghost" size="sm" onClick={() => onSelect(item)} />
              )
            }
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
  );
}
