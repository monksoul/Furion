'use client';

import { useTranslations } from 'next-intl';
import { AppWindow } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Icon } from '@astryxdesign/core/Icon';
import { VStack } from '@astryxdesign/core/VStack';
import { openObserveLogsWindow } from '@/lib/app-window';
import { readQueryView } from '@/lib/query-view';
import { useQueryParams } from '@/lib/query';
import { usePreferences } from '@/stores/preferences';
import { PageLayout } from '@/components/common/PageLayout';
import { QueryTabs } from '@/components/common/QueryTabs';
import { QueryViewNotice } from '@/components/common/QueryViewNotice';
import { CapabilityGate } from '@/components/common/CapabilityGate';
import { EventsView } from '@/components/observe/EventsView';
import { LogsView } from '@/components/observe/LogsView';
import { DiscoveryView } from '@/components/observe/DiscoveryView';
import { MetricsView } from '@/components/observe/MetricsView';
import { WatchdogView } from '@/components/observe/WatchdogView';

/** 观测工作区属性 */
interface ObserveViewProps {
  /** 当前语言 */
  locale: string;
}

/** 观测视图白名单 */
const VIEWS = ['events', 'logs', 'discovery', 'metrics', 'watchdog'] as const;

/** 各视图的页头文案键 */
const VIEW_DESCRIPTION_KEYS = {
  events: 'eventsDescription',
  logs: 'logsDescription',
  discovery: 'discoveryDescription',
  metrics: 'metricsDescription',
  watchdog: 'watchdogDescription',
} as const;

/** 观测工作区 */
export function ObserveView({ locale }: ObserveViewProps) {
  const t = useTranslations('observe');
  const pluginsT = useTranslations('plugins');
  const params = useQueryParams();
  const windowMode = usePreferences((state) => state.windowMode);
  const parsed = readQueryView(params.get('view'), VIEWS, 'events');
  const view = parsed.view;
  return (
    <CapabilityGate capability="observabilityView" locale={locale}>
      <PageLayout
        title={t('title')}
        description={t(VIEW_DESCRIPTION_KEYS[view])}
        actions={
          windowMode && view === 'logs' ? (
            <Button
              label={pluginsT('actions.openInApp')}
              variant="primary"
              size="sm"
              icon={<Icon icon={AppWindow} size="sm" />}
              onClick={() => openObserveLogsWindow(t('logsView'))}
            />
          ) : undefined
        }
        headerExtra={
          <VStack gap={2} width="100%">
            <QueryTabs
              label={t('title')}
              value={view}
              tabs={[
                { value: 'events', label: t('eventsView') },
                { value: 'logs', label: t('logsView') },
                { value: 'discovery', label: t('discoveryView') },
                { value: 'metrics', label: t('metricsView') },
                { value: 'watchdog', label: t('watchdogView') },
              ]}
            />
            {parsed.unknown ? (
              <QueryViewNotice
                titleKey="common.noticeUnknownView"
                descriptionKey="common.noticeUnknownViewDescription"
              />
            ) : null}
          </VStack>
        }
      >
        {view === 'logs' ? <LogsView locale={locale} /> : null}
        {view === 'discovery' ? <DiscoveryView locale={locale} /> : null}
        {view === 'metrics' ? <MetricsView locale={locale} /> : null}
        {view === 'watchdog' ? <WatchdogView locale={locale} /> : null}
        {view === 'events' ? <EventsView locale={locale} /> : null}
      </PageLayout>
    </CapabilityGate>
  );
}
