'use client';

import { useTranslations } from 'next-intl';
import { useMemo } from 'react';
import { Activity, EyeOff } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Icon } from '@astryxdesign/core/Icon';
import { List } from '@astryxdesign/core/List';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';
import { useEventCaptureEnabled, useEvents, usePlugins } from '@/lib/api/hooks';
import { pluginNameMap } from '@/lib/observability';
import { useSession } from '@/stores/session';
import { AsyncSection } from '@/components/common/AsyncSection';
import { LoadingSection } from '@/components/common/LoadingSection';
import { PageSection } from '@/components/common/PageSection';
import { EventFeedRow } from '@/components/common/buffer/EventRow';

/** 最近活动面板属性 */
export interface RecentActivityProps {
  /** 当前语言 */
  locale: string;
}

/** 最近活动面板 */
export function RecentActivity({ locale }: RecentActivityProps) {
  const t = useTranslations('overview');
  const observe = useTranslations('observe');
  const common = useTranslations('common');
  const events = useEvents(null, null, null, 1, null);
  const account = useSession((state) => state.account);
  const plugins = usePlugins(account?.capabilities.pluginsView === true);
  const pluginNames = useMemo(() => pluginNameMap(plugins.data?.items), [plugins.data?.items]);
  const base = useAdminBase(locale);
  const canSettings = account?.capabilities.settingsView === true;
  const captureEnabled = useEventCaptureEnabled(events.data?.captureEnabled, canSettings);

  return (
    <PageSection
      title={t('activityTitle')}
      description={t('activityDescription')}
      action={
        <Button
          label={t('viewAll')}
          variant="ghost"
          size="sm"
          onClick={() => goToQueryUrl(consoleHref(base, locale, 'observe?view=events'))}
        />
      }
    >
      <AsyncSection
        isLoading={events.isLoading}
        isValidating={events.isValidating}
        error={events.error}
        hasData={events.data !== undefined}
        isEmpty={(events.data?.items.length ?? 0) === 0}
        onRetry={() => void events.mutate()}
        skeleton={<LoadingSection rows={3} compact />}
        empty={
          captureEnabled === false ? (
            <EmptyState
              title={observe('noEventsCaptureDisabled')}
              description={observe('noEventsCaptureDisabledDescription')}
              icon={<Icon icon={EyeOff} size="lg" color="secondary" />}
              actions={
                canSettings ? (
                  <Button
                    label={observe('checkCaptureSetting')}
                    variant="secondary"
                    size="sm"
                    onClick={() => goToQueryUrl(consoleHref(base, locale, 'runtime?view=config'))}
                  />
                ) : undefined
              }
              isCompact
            />
          ) : (
            <EmptyState
              title={t('activityEmpty')}
              description={t('activityEmptyDescription')}
              icon={<Icon icon={Activity} size="lg" color="secondary" />}
              isCompact
            />
          )
        }
      >
        <List hasDividers density="compact">
          {(events.data?.items ?? []).slice(0, 6).map((event, index) => (
            <EventFeedRow
              key={event.timestampUtc + ':' + index}
              event={event}
              locale={locale}
              hostLabel={common('hostScope')}
              pluginNames={pluginNames}
            />
          ))}
        </List>
      </AsyncSection>
    </PageSection>
  );
}
