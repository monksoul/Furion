'use client';

import { ListItem } from '@astryxdesign/core/List';
import { VStack } from '@astryxdesign/core/VStack';
import { Text } from '@astryxdesign/core/Text';
import { formatDateTime } from '@/lib/format';
import { eventPluginIdentity, pluginDisplayName } from '@/lib/observability';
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
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 事件行的插件列 */
export function EventPluginCell({
  publisherId,
  targetId,
  hostLabel,
  publisherLabel,
  pluginNames,
}: EventPluginCellProps) {
  const identity = eventPluginIdentity(publisherId, targetId, hostLabel);
  return (
    <VStack gap={0.5}>
      <Text type="body" maxLines={1}>
        {identity.primary === null ? hostLabel : pluginDisplayName(identity.primary, pluginNames, hostLabel)}
      </Text>
      {identity.publisher !== null ? (
        <Text type="supporting" color="secondary" maxLines={1}>
          {publisherLabel}: {pluginDisplayName(identity.publisher, pluginNames, hostLabel)}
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
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 把事件的标识拼成单行主体 */
function eventSubject(event: EventRow, hostLabel: string, pluginNames?: ReadonlyMap<string, string>): string {
  const publisher = pluginDisplayName(event.pluginId, pluginNames, hostLabel);
  if (event.targetPluginId === null || event.targetPluginId.length === 0) return publisher;
  const target = pluginDisplayName(event.targetPluginId, pluginNames, hostLabel);
  return target === publisher ? publisher : target + ' ← ' + publisher;
}

/** 单条事件行 */
export function EventFeedRow({ event, locale, hostLabel, pluginNames }: EventFeedRowProps) {
  const levelLabel = useLogLevelLabel();
  return (
    <ListItem
      startContent={<LogLevelBadge level={event.level} label={levelLabel(event.level)} />}
      label={<Text maxLines={1}>{event.message}</Text>}
      description={event.eventType + ' · ' + eventSubject(event, hostLabel, pluginNames)}
      endContent={
        <Text type="supporting" hasTabularNumbers maxLines={1}>
          {formatDateTime(event.timestampUtc, locale)}
        </Text>
      }
    />
  );
}
