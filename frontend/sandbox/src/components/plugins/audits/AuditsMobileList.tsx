'use client';

import { useTranslations } from 'next-intl';
import { Card } from '@astryxdesign/core/Card';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { formatDateTime } from '@/lib/format';
import { useTableDensity } from '@/hooks/use-table-density';
import { CopyButton } from '@/components/common/CopyButton';
import { AuditOutcomeBadge } from '@/components/plugins/audits/AuditOutcomeBadge';
import type { AuditEntry } from '@/lib/api/schemas';

/** 审计记录窄屏列表属性。 */
export interface AuditsMobileListProps {
  /** 审计记录，宿主已按时间从新到旧排序。 */
  entries: AuditEntry[];
  /** 当前语言，用于时间格式化。 */
  locale: string;
}

/**
 * 审计记录窄屏列表
 *
 * 表格在窄屏降级为列表：时间与结果为主行，操作者、动作、目标与状态码在说明区，
 * 请求标识保留复制入口。
 */
export function AuditsMobileList({ entries, locale }: AuditsMobileListProps) {
  const t = useTranslations('plugins.audits');
  const density = useTableDensity();
  return (
    <Card padding={5}>
      <List hasDividers density={density}>
        {entries.map((entry, index) => (
          <ListItem
            key={entry.timestampUtc + ':' + index}
            label={(
              <HStack as="span" gap={2} vAlign="center" wrap="wrap">
                <Text type="body" hasTabularNumbers>{formatDateTime(entry.timestampUtc, locale)}</Text>
                <AuditOutcomeBadge outcome={entry.outcome} />
              </HStack>
            )}
            description={(
              <VStack gap={1}>
                <Text type="body" maxLines={1}>{entry.operator} · {entry.action}</Text>
                <Text type="supporting" color="secondary" maxLines={1}>
                  {entry.target ?? '—'} · {t('columnStatusCode')}: {entry.statusCode}
                </Text>
                {entry.requestId === null ? null : (
                  <HStack gap={1} vAlign="center">
                    <Text type="code" maxLines={1}>{entry.requestId}</Text>
                    <CopyButton text={entry.requestId} label={t('copyRequestId')} />
                  </HStack>
                )}
              </VStack>
            )}
          />
        ))}
      </List>
    </Card>
  );
}
