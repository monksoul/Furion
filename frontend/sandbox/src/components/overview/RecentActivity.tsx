'use client';

import { useTranslations } from 'next-intl';
import { Activity } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Card } from '@astryxdesign/core/Card';
import { Button } from '@astryxdesign/core/Button';
import { Text } from '@astryxdesign/core/Text';
import { Heading } from '@astryxdesign/core/Heading';
import { Icon } from '@astryxdesign/core/Icon';
import { List } from '@astryxdesign/core/List';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useEvents } from '@/lib/api/hooks';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { EventFeedRow } from '@/components/common/buffer/EventRow';

/** 最近活动面板属性。 */
export interface RecentActivityProps {
  /** 当前语言。 */
  locale: string;
}

/**
 * 最新事件与完整观测入口
 *
 * 一行一条，级别用状态点加文字表示，时间按用户本地时区显示。
 * 行尾说明优先给出被操作插件，再给出发布者，格式为“目标 ← 发布者”。
 */
export function RecentActivity({ locale }: RecentActivityProps) {
  const t = useTranslations('overview');
  const common = useTranslations('common');
  const events = useEvents(null, null, null, 1, null);
  const base = useAdminBase(locale);

  return (
    <Card padding={5}>
      <VStack gap={3}>
        <HStack gap={3} vAlign="start" justify="between" wrap="wrap">
          <VStack gap={1}>
            <Heading level={2}>{t('activityTitle')}</Heading>
            <Text type="supporting" color="secondary">{t('activityDescription')}</Text>
          </VStack>
          <Button
            label={t('viewAll')}
            variant="ghost"
            size="sm"
            onClick={() => goToQueryUrl(consoleHref(base, locale, 'observe?view=events'))}
          />
        </HStack>
        <AsyncSection
          isLoading={events.isLoading}
          isValidating={events.isValidating}
          error={events.error}
          hasData={events.data !== undefined}
          isEmpty={(events.data?.items.length ?? 0) === 0}
          onRetry={() => void events.mutate()}
          skeleton={<LoadingSection rows={3} compact />}
          empty={<EmptyState title={t('activityEmpty')} description={t('activityEmptyDescription')} icon={<Icon icon={Activity} size="lg" color="secondary" />} isCompact />}
        >
          <VStack gap={2}>
            <List hasDividers density="compact">
              {(events.data?.items ?? []).slice(0, 6).map((event, index) => (
                <EventFeedRow key={event.timestampUtc + ':' + index} event={event} locale={locale} hostLabel={common('hostScope')} />
              ))}
            </List>
          </VStack>
        </AsyncSection>
      </VStack>
    </Card>
  );
}
