'use client';

import { ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { eventPluginIdentity, BRAIN_PUBLISHER_ID } from '@/lib/observability';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { LogLevelBadge } from '@/components/common/LogLevelBadge';
import type { EventRow } from '@/lib/api/schemas';

/** 事件行插件列属性 */
export interface EventPluginCellProps {
  /** 事件发布者插件标识 */
  publisherId: string | null;
  /** 事件目标插件标识 */
  targetId: string | null;
  /** 宿主范围文案 */
  hostLabel: string;
  /** 发布者字段标签文案 */
  publisherLabel: string;
}

/** 事件行的插件列 */
export function EventPluginCell({ publisherId, targetId, hostLabel, publisherLabel }: EventPluginCellProps) {
  const identity = eventPluginIdentity(publisherId, targetId, hostLabel);
  return (
    <VStack gap={0.5}>
      <Text type="body" maxLines={1}>
        {identity.primary ?? hostLabel}
      </Text>
      {identity.publisher !== null ? (
        <Text type="supporting" color="secondary" maxLines={1}>
          {publisherLabel}: {identity.publisher}
        </Text>
      ) : null}
    </VStack>
  );
}

/** 最近活动事件行属性 */
export interface EventFeedRowProps {
  /** 单条事件 */
  event: EventRow;
  /** 当前语言 */
  locale: string;
  /** 宿主范围文案 */
  hostLabel: string;
}

/** 把事件的标识拼成单行主体 */
function eventSubject(event: EventRow, hostLabel: string): string {
  const publisher = event.pluginId === BRAIN_PUBLISHER_ID ? hostLabel : (event.pluginId ?? hostLabel);
  const target = event.targetPluginId === BRAIN_PUBLISHER_ID ? hostLabel : (event.targetPluginId ?? null);
  return target === null || target === publisher ? publisher : target + ' ← ' + publisher;
}

/** 单条事件行 */
export function EventFeedRow({ event, locale, hostLabel }: EventFeedRowProps) {
  const levelLabel = useLogLevelLabel();
  return (
    <ListItem
      startContent={<LogLevelBadge level={event.level} label={levelLabel(event.level)} />}
      label={<Text maxLines={1}>{event.message}</Text>}
      description={event.eventType + ' · ' + eventSubject(event, hostLabel)}
      endContent={
        <Text type="supporting" hasTabularNumbers maxLines={1}>
          {formatDateTime(event.timestampUtc, locale)}
        </Text>
      }
    />
  );
}
