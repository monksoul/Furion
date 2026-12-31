'use client';

import { useEffect, useMemo, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { EyeOff, Inbox, Search } from 'lucide-react';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Selector } from '@astryxdesign/core/Selector';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Section } from '@astryxdesign/core/Section';
import { useEvents, useEventCaptureEnabled, usePlugins } from '@/lib/api/hooks';
import { consoleHref } from '@/lib/api/base';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { levelFilterOptions, normalizeLevelFilter, pluginDisplayName, pluginNameMap } from '@/lib/observability';
import { useAdminBase } from '@/lib/location';
import { useDesktop } from '@/lib/media';
import {
  goToQueryUrl,
  readPage,
  setQueryValue,
  useDebouncedValue,
  useQueryParams,
  useResetPageOnFilterChange,
  useUrlDraft,
} from '@/lib/query';
import { useSession } from '@/stores/session';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { useFocusSearch } from '@/hooks/use-focus-search';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { PagedBufferView } from '@/components/common/buffer/PagedBufferView';
import { useBufferPaging } from '@/components/common/buffer/use-buffer-paging';
import { EventsTable } from '@/components/observe/EventsTable';
import { EventsMobileList } from '@/components/observe/EventsMobileList';
import { EventPayloadDialog } from '@/components/observe/EventPayloadDialog';
import type { EventRow } from '@/lib/api/schemas';

/** 事件视图属性 */
export interface EventsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 事件缓冲视图 */
export function EventsView({ locale }: EventsViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const params = useQueryParams();
  const pluginFilter = params.get('plugin');
  const levelFilter = normalizeLevelFilter(params.get('level'));
  const rawEventType = params.get('eventType');
  const eventTypeFilter = rawEventType !== null && rawEventType.trim().length > 0 ? rawEventType.trim() : null;
  const page = readPage(params);
  const visible = useDocumentVisible();
  const [auto, setAuto] = useState(false);
  const [selected, setSelected] = useState<EventRow | null>(null);
  const [eventTypeValue, setEventTypeValue] = useUrlDraft('eventType', params);
  const debouncedEventType = useDebouncedValue(eventTypeValue, 250);
  const searchRef = useRef<HTMLInputElement>(null);
  const desktop = useDesktop();
  const account = useSession((state) => state.account);
  const canSettings = account?.capabilities.settingsView === true;
  const plugins = usePlugins(account?.capabilities.pluginsView === true);
  const pluginNames = useMemo(() => pluginNameMap(plugins.data?.items), [plugins.data?.items]);
  const base = useAdminBase(locale);
  const events = useEvents(pluginFilter, levelFilter, eventTypeFilter, page, auto && visible ? AUTO_REFRESH_MS : null);
  useFocusSearch(searchRef);
  const captureEnabled = useEventCaptureEnabled(events.data?.captureEnabled, canSettings);
  const paging = useBufferPaging(events.data, page, common('pagination'));

  useEffect(() => {
    const trimmed = debouncedEventType.trim();
    setQueryValue('eventType', trimmed.length > 0 ? trimmed : null, 'replace');
  }, [debouncedEventType]);

  useResetPageOnFilterChange([pluginFilter, levelFilter, eventTypeFilter]);

  const pluginOptions = useMemo(() => {
    const ids = new Set<string>(events.data?.plugins ?? []);
    for (const item of events.data?.items ?? []) {
      if (item.pluginId !== null && item.pluginId.length > 0) ids.add(item.pluginId);
    }
    if (pluginFilter !== null && pluginFilter.length > 0) ids.add(pluginFilter);
    return [
      { value: '', label: t('allPlugins') },
      ...[...ids].map((plugin) => ({
        value: plugin,
        label: pluginDisplayName(plugin, pluginNames, common('hostScope')),
      })),
    ];
  }, [common, events.data, pluginFilter, pluginNames, t]);
  const levelOptions = levelFilterOptions(t('allLevels'), levelLabel);
  const items = events.data?.items ?? [];
  const captureAction = canSettings ? (
    <Button
      label={t('checkCaptureSetting')}
      variant="secondary"
      size="sm"
      onClick={() => goToQueryUrl(consoleHref(base, locale, 'runtime?view=config'))}
    />
  ) : undefined;
  const emptyState =
    captureEnabled === false ? (
      <EmptyState
        headingLevel={3}
        title={t('noEventsCaptureDisabled')}
        description={t('noEventsCaptureDisabledDescription')}
        actions={captureAction}
        icon={<Icon icon={EyeOff} size="lg" color="secondary" />}
        isCompact
      />
    ) : (
      <EmptyState
        headingLevel={3}
        title={t('noEvents')}
        description={t('noEventsDescription')}
        actions={captureAction}
        icon={<Icon icon={Inbox} size="lg" color="secondary" />}
        isCompact
      />
    );

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <Text type="supporting" color="secondary">
          {t('filterPluginHint')}
        </Text>
        <PagedBufferView
          title={t('eventsTitle')}
          filters={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <TextInput
                ref={searchRef}
                label={t('filterEventType')}
                isLabelHidden
                placeholder={t('filterEventTypePlaceholder')}
                value={eventTypeValue}
                onChange={setEventTypeValue}
                startIcon={<Icon icon={Search} size="sm" />}
                hasClear
                width={260}
                size="sm"
              />
              <Selector
                presentation="adaptive"
                label={t('filterPlugin')}
                isLabelHidden
                options={pluginOptions}
                value={pluginFilter ?? ''}
                onChange={(value) => setQueryValue('plugin', value.length > 0 ? value : null, 'replace')}
                width={200}
                size="sm"
              />
              <Selector
                presentation="adaptive"
                label={t('filterLevel')}
                isLabelHidden
                options={levelOptions}
                value={levelFilter ?? ''}
                onChange={(value) => setQueryValue('level', value.length > 0 ? value : null, 'replace')}
                width={160}
                size="sm"
              />
              <Switch
                label={t('autoRefresh')}
                value={auto}
                onChange={setAuto}
                size="sm"
                labelTooltip={t('autoRefreshHint')}
              />
            </HStack>
          }
          refresh={{
            label: common('refresh'),
            isRefreshing: events.isValidating,
            onRefresh: () => void events.mutate(),
          }}
          status={{
            isLoading: events.isLoading,
            isValidating: events.isValidating,
            error: events.error,
            hasData: events.data !== undefined,
            isEmpty: items.length === 0 && !paging.outOfRange,
            onRetry: () => void events.mutate(),
          }}
          empty={emptyState}
        >
          <VStack gap={3} width="100%">
            {captureEnabled === false && items.length > 0 ? (
              <Banner
                status="warning"
                title={t('noEventsCaptureDisabled')}
                description={t('noEventsCaptureDisabledDescription')}
                collapsible={false}
                endContent={captureAction}
              />
            ) : null}
            {desktop ? (
              <EventsTable
                items={items}
                paging={paging}
                locale={locale}
                onSelect={setSelected}
                pluginNames={pluginNames}
              />
            ) : (
              <EventsMobileList
                items={items}
                paging={paging}
                locale={locale}
                onSelect={setSelected}
                pluginNames={pluginNames}
              />
            )}
          </VStack>
        </PagedBufferView>
        <EventPayloadDialog
          event={selected}
          locale={locale}
          onClose={() => setSelected(null)}
          pluginNames={pluginNames}
        />
      </VStack>
    </Section>
  );
}
