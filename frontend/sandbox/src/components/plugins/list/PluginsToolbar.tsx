'use client';

import { useRef, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { FilterX, Search } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { VStack } from '@astryxdesign/core/VStack';
import { useFocusSearch } from '@/hooks/use-focus-search';
import { usePluginSlotLabel, usePluginStateLabel } from '@/hooks/use-enum-label';
import type { usePluginFilters } from '@/hooks/use-plugin-filters';
import type { PluginRow } from '@/lib/api/schemas';

/** 状态筛选项 */
const STATES: PluginRow['state'][] = ['enabled', 'disabled', 'failed', 'installed', 'unknown'];
/** 槽位筛选项 */
const SLOTS = ['plugin', 'admin', 'root', 'fixed', 'unknown'];

interface FilterSelector {
  key: 'state' | 'source' | 'slot' | 'system';
  label: string;
  options: Array<{ value: string; label: string }>;
  value: string;
  onChange: (value: string) => void;
}

/** 插件列表工具栏属性 */
export interface PluginsToolbarProps {
  /** 筛选状态与动作 */
  filters: ReturnType<typeof usePluginFilters>;
  /** 筛选结果数量 */
  count: number | null;
  /** 是否桌面整页形态 */
  showTable: boolean;
  /** 工具栏末尾动作 */
  action?: ReactNode;
}

/** 插件列表工具栏 */
export function PluginsToolbar({ filters, count, showTable, action }: PluginsToolbarProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const stateLabel = usePluginStateLabel();
  const slotLabel = usePluginSlotLabel();
  const inputRef = useRef<HTMLInputElement>(null);
  useFocusSearch(inputRef);

  const selectors: FilterSelector[] = [
    {
      key: 'state',
      label: t('filterState'),
      options: [
        { value: '', label: t('allStates') },
        ...STATES.map((state) => ({ value: state, label: stateLabel(state) })),
      ],
      value: filters.filters.state ?? '',
      onChange: (value) => filters.setFilter('state', value),
    },
    {
      key: 'source',
      label: t('filterSource'),
      options: [
        { value: '', label: t('allSources') },
        { value: 'installed', label: t('sourceInstalled') },
        { value: 'developer', label: t('sourceDeveloper') },
      ],
      value: filters.filters.source ?? '',
      onChange: (value) => filters.setFilter('source', value),
    },
    {
      key: 'slot',
      label: t('filterSlot'),
      options: [{ value: '', label: t('allSlots') }, ...SLOTS.map((slot) => ({ value: slot, label: slotLabel(slot) }))],
      value: filters.filters.slot ?? '',
      onChange: (value) => filters.setFilter('slot', value),
    },
    {
      key: 'system',
      label: t('filterSystem'),
      options: [
        { value: '', label: common('all') },
        { value: 'true', label: t('systemOnly') },
        { value: 'false', label: t('nonSystem') },
      ],
      value: filters.filters.system === null ? '' : String(filters.filters.system),
      onChange: (value) => filters.setFilter('system', value),
    },
  ];

  const selectorControls = selectors.map((selector) => (
    <Selector
      presentation="adaptive"
      key={selector.key}
      label={selector.label}
      isLabelHidden
      options={selector.options}
      value={selector.value}
      onChange={selector.onChange}
      width={showTable ? 160 : '100%'}
      size="sm"
    />
  ));

  const searchField = (
    <TextInput
      ref={inputRef}
      label={t('searchPlaceholder')}
      isLabelHidden
      placeholder={t('searchPlaceholder')}
      value={filters.query}
      onChange={filters.setQuery}
      startIcon={<Icon icon={Search} size="sm" />}
      hasClear
      width={showTable ? 260 : '100%'}
      size="sm"
    />
  );
  const countLabel =
    count !== null ? (
      <Text type="supporting" color="secondary">
        {t('resultCount', { count })}
      </Text>
    ) : null;
  const resetButton = (
    <Button
      label={t('resetFilters')}
      variant="ghost"
      size="sm"
      icon={<Icon icon={FilterX} size="sm" />}
      onClick={filters.reset}
    />
  );

  return (
    <Toolbar
      label={common('filters')}
      size="sm"
      startContent={
        showTable ? (
          <HStack gap={2} vAlign="center" wrap="wrap" width="100%">
            {searchField}
            {selectorControls}
          </HStack>
        ) : (
          <VStack gap={2} width="100%">
            {searchField}
            <Grid columns={{ minWidth: 150, max: 2, repeat: 'fit' }} gap={2} width="100%">
              {selectorControls}
            </Grid>
            <HStack gap={2} vAlign="center" justify="between" wrap="wrap" width="100%">
              {countLabel}
              <HStack gap={2} vAlign="center" wrap="wrap">
                {resetButton}
                {action}
              </HStack>
            </HStack>
          </VStack>
        )
      }
      endContent={
        showTable ? (
          <HStack gap={2} vAlign="center">
            {countLabel}
            {resetButton}
            {action}
          </HStack>
        ) : undefined
      }
    />
  );
}
