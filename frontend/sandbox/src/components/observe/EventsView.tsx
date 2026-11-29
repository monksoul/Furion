'use client';

import { useEffect, useRef, useState } from 'react';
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
import { useEvents, useEventCaptureEnabled } from '@/lib/api/hooks';
import { consoleHref } from '@/lib/api/base';
import { levelFilterOptions } from '@/lib/observability';
import { useAdminBase } from '@/lib/location';
import { useDesktop } from '@/lib/media';
import { goToQueryUrl, readPage, setQueryValue, useDebouncedValue, useQueryParams, useResetPageOnFilterChange, useUrlDraft } from '@/lib/query';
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

/** 事件视图属性。 */
export interface EventsViewProps {
  /** 当前语言，用于时间格式化。 */
  locale: string;
}

/**
 * 事件缓冲视图
 *
 * 事件表格只显示一页，筛选与分页由服务端完成。插件列以目标插件为主、
 * 发布者作次要说明；采集关闭时给出空态说明。
 */
export function EventsView({ locale }: EventsViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const params = useQueryParams();
  const pluginFilter = params.get('plugin');
  const levelFilter = params.get('level');
  const rawEventType = params.get('eventType');
  const eventTypeFilter = rawEventType !== null && rawEventType.trim().length > 0 ? rawEventType.trim() : null;
  const page = readPage(params);
  const visible = useDocumentVisible();
  const [auto, setAuto] = useState(false);
  const [selected, setSelected] = useState<EventRow | null>(null);
  // URL 是筛选值的最终来源；输入框保留本地草稿，写入 query 后光标不跳回旧值。
  const [eventTypeValue, setEventTypeValue] = useUrlDraft('eventType', params);
  const debouncedEventType = useDebouncedValue(eventTypeValue, 250);
  const searchRef = useRef<HTMLInputElement>(null);
  const desktop = useDesktop();
  const account = useSession((state) => state.account);
  const canSettings = account?.capabilities.settingsView === true;
  const base = useAdminBase(locale);
  const events = useEvents(pluginFilter, levelFilter, eventTypeFilter, page, auto && visible ? 5000 : null);
  useFocusSearch(searchRef);
  const captureEnabled = useEventCaptureEnabled(events.data?.captureEnabled, canSettings);
  const paging = useBufferPaging(events.data, page, common('pagination'));

  useEffect(() => {
    const trimmed = debouncedEventType.trim();
    setQueryValue('eventType', trimmed.length > 0 ? trimmed : null, 'replace');
  }, [debouncedEventType]);

  // 任一筛选变化都回到第一页，深链不会停在越界页码。
  useResetPageOnFilterChange([pluginFilter, levelFilter, eventTypeFilter]);

  const pluginOptions = [
    { value: '', label: t('allPlugins') },
    ...(events.data?.plugins ?? []).map((plugin) => ({ value: plugin, label: plugin }))
  ];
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
  const emptyState = captureEnabled === false ? (
    <EmptyState
      headingLevel={2}
      title={t('noEventsCaptureDisabled')}
      description={t('noEventsCaptureDisabledDescription')}
      actions={captureAction}
      icon={<Icon icon={EyeOff} size="lg" color="secondary" />}
      isCompact
    />
  ) : (
    <EmptyState
      headingLevel={2}
      title={t('noEvents')}
      description={t('noEventsDescription')}
      actions={captureAction}
      icon={<Icon icon={Inbox} size="lg" color="secondary" />}
      isCompact
    />
  );

  return (
    <VStack gap={3} width="100%">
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
            <Selector label={t('filterPlugin')} isLabelHidden options={pluginOptions} value={pluginFilter ?? ''} onChange={(value) => setQueryValue('plugin', value.length > 0 ? value : null, 'replace')} width={200} size="sm" />
            <Selector label={t('filterLevel')} isLabelHidden options={levelOptions} value={levelFilter ?? ''} onChange={(value) => setQueryValue('level', value.length > 0 ? value : null, 'replace')} width={160} size="sm" />
            <Switch label={t('autoRefresh')} value={auto} onChange={setAuto} size="sm" labelTooltip={t('autoRefreshHint')} />
          </HStack>
        }
        refresh={{ label: common('refresh'), isRefreshing: events.isValidating, onRefresh: () => void events.mutate() }}
        status={{
          isLoading: events.isLoading,
          isValidating: events.isValidating,
          error: events.error,
          hasData: events.data !== undefined,
          isEmpty: items.length === 0,
          onRetry: () => void events.mutate()
        }}
        empty={
          <VStack gap={2}>
            <Text type="supporting" color="secondary">{t('filterPluginHint')}</Text>
            {emptyState}
          </VStack>
        }
      >
        <VStack gap={3} width="100%">
          <Text type="supporting" color="secondary">{t('filterPluginHint')}</Text>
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
            <EventsTable items={items} paging={paging} locale={locale} onSelect={setSelected} />
          ) : (
            <EventsMobileList items={items} paging={paging} locale={locale} onSelect={setSelected} />
          )}
        </VStack>
      </PagedBufferView>
      <EventPayloadDialog event={selected} locale={locale} onClose={() => setSelected(null)} />
    </VStack>
  );
}
