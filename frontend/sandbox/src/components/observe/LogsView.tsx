'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { ScrollText, Search } from 'lucide-react';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Selector } from '@astryxdesign/core/Selector';
import { Switch } from '@astryxdesign/core/Switch';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Icon } from '@astryxdesign/core/Icon';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Section } from '@astryxdesign/core/Section';
import { useLogs } from '@/lib/api/hooks';
import { AUTO_REFRESH_MS } from '@/lib/constants';
import { useDesktop } from '@/lib/media';
import { levelFilterOptions, normalizeLevelFilter } from '@/lib/observability';
import {
  readPage,
  setQueryValue,
  useDebouncedValue,
  useQueryParams,
  useResetPageOnFilterChange,
  useUrlDraft,
} from '@/lib/query';
import { useDocumentVisible } from '@/hooks/use-document-visible';
import { useFocusSearch } from '@/hooks/use-focus-search';
import { useLogLevelLabel } from '@/hooks/use-log-level-label';
import { PagedBufferView } from '@/components/common/buffer/PagedBufferView';
import { useBufferPaging } from '@/components/common/buffer/use-buffer-paging';
import { LogsTable } from '@/components/observe/LogsTable';
import { LogsMobileList } from '@/components/observe/LogsMobileList';
import { LogDetailDialog } from '@/components/observe/LogDetailDialog';
import type { LogRow } from '@/lib/api/schemas';

/** 日志视图属性 */
export interface LogsViewProps {
  /** 当前语言 */
  locale: string;
}

/** 日志缓冲视图 */
export function LogsView({ locale }: LogsViewProps) {
  const t = useTranslations('observe');
  const common = useTranslations('common');
  const levelLabel = useLogLevelLabel();
  const params = useQueryParams();
  const levelFilter = normalizeLevelFilter(params.get('level'));
  const queryFilter = params.get('q');
  const page = readPage(params);
  const visible = useDocumentVisible();
  const [auto, setAuto] = useState(false);
  const [selected, setSelected] = useState<LogRow | null>(null);
  const [search, setSearch] = useUrlDraft('q', params);
  const debounced = useDebouncedValue(search, 250);
  const desktop = useDesktop();
  const logs = useLogs(levelFilter, queryFilter, page, auto && visible ? AUTO_REFRESH_MS : null);
  const searchRef = useRef<HTMLInputElement>(null);
  useFocusSearch(searchRef);
  const paging = useBufferPaging(logs.data, page, common('pagination'));

  useEffect(() => {
    setQueryValue('q', debounced.length > 0 ? debounced : null, 'replace');
  }, [debounced]);

  useResetPageOnFilterChange([levelFilter, queryFilter]);

  const levelOptions = levelFilterOptions(t('allLevels'), levelLabel);
  const items = logs.data?.items ?? [];

  return (
    <Section variant="transparent" padding={4}>
      <VStack gap={3} width="100%">
        <Text type="supporting" color="secondary">
          {t('logExceptionHint')}
        </Text>
        <PagedBufferView
          title={t('logsTitle')}
          filters={
            <HStack gap={2} vAlign="center" wrap="wrap">
              <TextInput
                ref={searchRef}
                label={t('filterSearch')}
                isLabelHidden
                placeholder={t('filterSearch')}
                value={search}
                onChange={setSearch}
                startIcon={<Icon icon={Search} size="sm" />}
                hasClear
                width={260}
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
          refresh={{ label: common('refresh'), isRefreshing: logs.isValidating, onRefresh: () => void logs.mutate() }}
          status={{
            isLoading: logs.isLoading,
            isValidating: logs.isValidating,
            error: logs.error,
            hasData: logs.data !== undefined,
            isEmpty: items.length === 0 && !paging.outOfRange,
            onRetry: () => void logs.mutate(),
          }}
          empty={
            <EmptyState
              headingLevel={3}
              title={t('noLogs')}
              description={t('noLogsDescription')}
              icon={<Icon icon={ScrollText} size="lg" color="secondary" />}
              isCompact
            />
          }
        >
          {desktop ? (
            <LogsTable items={items} paging={paging} locale={locale} onSelect={setSelected} />
          ) : (
            <LogsMobileList items={items} paging={paging} locale={locale} onSelect={setSelected} />
          )}
        </PagedBufferView>
        <LogDetailDialog log={selected} locale={locale} onClose={() => setSelected(null)} />
      </VStack>
    </Section>
  );
}
