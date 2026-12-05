'use client';

import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { formatDateTime } from '@/lib/format';
import { pluginDisplayName } from '@/lib/observability';
import { useTableDensity } from '@/hooks/use-table-density';
import { CopyButton } from '@/components/common/CopyButton';
import { AuditOutcomeBadge } from '@/components/plugins/audits/AuditOutcomeBadge';
import type { AuditEntry } from '@/lib/api/schemas';

/** 审计记录窄屏列表属性 */
export interface AuditsMobileListProps {
  /** 审计记录 */
  entries: AuditEntry[];
  /** 当前语言 */
  locale: string;
  /** 插件标识到展示名称的映射 */
  pluginNames?: ReadonlyMap<string, string>;
}

/** 审计记录窄屏列表 */
export function AuditsMobileList({ entries, locale, pluginNames }: AuditsMobileListProps) {
  const t = useTranslations('plugins.audits');
  const common = useTranslations('common');
  const density = useTableDensity();
  const targetLabel = (action: string, target: string | null): string => {
    if (target !== null && target.length > 0) return pluginDisplayName(target, pluginNames, common('hostScope'));
    return action.startsWith('Host.') ? common('hostScope') : '—';
  };
  return (
    <List hasDividers density={density}>
      {entries.map((entry, index) => (
        <ListItem
          key={entry.timestampUtc + ':' + index}
          label={
            <HStack as="span" gap={2} vAlign="center" wrap="wrap">
              <Text type="body" hasTabularNumbers>
                {formatDateTime(entry.timestampUtc, locale)}
              </Text>
              <AuditOutcomeBadge outcome={entry.outcome} statusCode={entry.statusCode} />
            </HStack>
          }
          description={
            <VStack gap={1}>
              <Text type="body" maxLines={1}>
                {entry.operator} · {entry.action}
              </Text>
              <Text type="supporting" color="secondary" maxLines={1}>
                {targetLabel(entry.action, entry.target)} · {t('columnStatusCode')}: {entry.statusCode}
              </Text>
              {entry.requestId === null ? null : (
                <HStack gap={1} vAlign="center">
                  <Text type="code" maxLines={1}>
                    {entry.requestId}
                  </Text>
                  <CopyButton text={entry.requestId} label={t('copyRequestId')} />
                </HStack>
              )}
            </VStack>
          }
        />
      ))}
    </List>
  );
}
