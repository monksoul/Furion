'use client';

import { ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { eventPluginIdentity } from '@/lib/observability';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { EventRow } from '@/lib/api/schemas';

/** 事件行插件列属性。 */
export interface EventPluginCellProps {
  /** 事件发布者插件标识；宿主自身事件为 null。 */
  publisherId: string | null;
  /** 事件目标插件标识；普通事件为 null。 */
  targetId: string | null;
  /** 宿主范围文案。 */
  hostLabel: string;
  /** 发布者字段标签文案。 */
  publisherLabel: string;
}

/**
 * 事件行的插件列
 *
 * 生命周期事件以被操作插件为主标识，发布者在下一行单独说明；
 * 主标识与发布者相同时只显示一个标识。
 */
export function EventPluginCell({ publisherId, targetId, hostLabel, publisherLabel }: EventPluginCellProps) {
  const identity = eventPluginIdentity(publisherId, targetId);
  return (
    <VStack gap={0.5}>
      <Text type="body" maxLines={1}>{identity.primary ?? hostLabel}</Text>
      {identity.publisher !== null ? (
        <Text type="supporting" color="secondary" maxLines={1}>
          {publisherLabel}: {identity.publisher}
        </Text>
      ) : null}
    </VStack>
  );
}

/** 最近活动事件行属性。 */
export interface EventFeedRowProps {
  /** 单条事件。 */
  event: EventRow;
  /** 当前语言，用于时间格式化。 */
  locale: string;
  /** 宿主范围文案。 */
  hostLabel: string;
}

/** 把事件的标识拼成单行主体：目标优先，发布者不同时以左箭头补充。 */
function eventSubject(event: EventRow, hostLabel: string): string {
  const publisher = event.pluginId ?? hostLabel;
  const target = event.targetPluginId ?? null;
  return target === null || target === publisher ? publisher : target + ' ← ' + publisher;
}

/**
 * 最近活动的事件行
 *
 * 级别用与观测页一致的级别徽标；说明行给出事件类型与插件主体，时间按本地时区显示。
 */
export function EventFeedRow({ event, locale, hostLabel }: EventFeedRowProps) {
  const levelLabel = useLogLevelLabel();
  return (
    <ListItem
      startContent={<LogLevelBadge level={event.level} label={levelLabel(event.level)} />}
      label={<Text maxLines={1}>{event.message}</Text>}
      description={event.eventType + ' · ' + eventSubject(event, hostLabel)}
      endContent={
        <Text type="supporting" hasTabularNumbers>
          {formatDateTime(event.timestampUtc, locale)}
        </Text>
      }
    />
  );
}
