'use client';

import { useEffect, useRef, useState } from 'react';
import { useTranslations } from 'next-intl';
import { Search, SlidersHorizontal } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { Popover } from '@astryxdesign/core/Popover';
import { Selector } from '@astryxdesign/core/Selector';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { VStack } from '@astryxdesign/core/VStack';
import { useDebouncedValue } from '@/lib/query';
import { useDesktop } from '@/lib/media';
import { useFocusSearch } from '@/hooks/use-focus-search';
import { usePreferences } from '@/stores/preferences';
import type { FeedSource } from '@/lib/api/schemas';

/** 源工具栏属性 */
export interface FeedSourcesToolbarProps {
  /** 启用的源 */
  enabledSources: FeedSource[];
  /** 当前源过滤，空为全部 */
  activeSourceId: string | null;
  /** 能否信任未签名包与系统插件 */
  canTrust: boolean;
  /** 能否安装 */
  canInstall: boolean;
  /** 能否升级 */
  canUpgrade: boolean;
  /** 防抖后的搜索词回调 */
  onQueryChange: (query: string) => void;
  /** 源过滤回调 */
  onSourceChange: (sourceId: string) => void;
}

/** 源搜索与安装选项工具栏 */
export function FeedSourcesToolbar({
  enabledSources,
  activeSourceId,
  canTrust,
  canInstall,
  canUpgrade,
  onQueryChange,
  onSourceChange,
}: FeedSourcesToolbarProps) {
  const t = useTranslations('plugins.sources');
  const installT = useTranslations('plugins.installForm');
  const desktop = useDesktop();
  const inputRef = useRef<HTMLInputElement>(null);
  useFocusSearch(inputRef);
  const [queryInput, setQueryInput] = useState('');
  const [optionsOpen, setOptionsOpen] = useState(false);
  const debouncedQuery = useDebouncedValue(queryInput.trim(), 250);
  const allowUnsigned = usePreferences((state) => state.feedAllowUnsigned);
  const setAllowUnsigned = usePreferences((state) => state.setFeedAllowUnsigned);
  const confirmSystem = usePreferences((state) => state.feedConfirmSystem);
  const setConfirmSystem = usePreferences((state) => state.setFeedConfirmSystem);

  useEffect(() => {
    onQueryChange(debouncedQuery);
  }, [debouncedQuery, onQueryChange]);

  const searchField = (
    <TextInput
      ref={inputRef}
      label={t('searchLabel')}
      isLabelHidden
      placeholder={t('searchPlaceholder')}
      value={queryInput}
      onChange={setQueryInput}
      startIcon={<Icon icon={Search} size="sm" />}
      hasClear
      width={desktop ? 280 : '100%'}
      size="sm"
    />
  );

  const sourceSelector = (
    <Selector
      presentation="adaptive"
      label={t('sourceFilter')}
      isLabelHidden
      options={[
        { value: '', label: t('allSources') },
        ...enabledSources.map((source) => ({ value: source.id, label: source.name })),
      ]}
      value={activeSourceId ?? ''}
      onChange={onSourceChange}
      width={desktop ? 180 : '100%'}
      size="sm"
    />
  );

  const optionsControl =
    canTrust && (canInstall || canUpgrade) ? (
      <Popover
        label={t('installOptions')}
        placement="below"
        alignment="end"
        presentation="adaptive"
        width={320}
        padding={3}
        isOpen={optionsOpen}
        onOpenChange={setOptionsOpen}
        content={
          <VStack gap={3} width="100%">
            <VStack gap={1}>
              <Text type="body" weight="semibold">
                {t('installOptions')}
              </Text>
              <Text type="supporting" color="secondary">
                {t('optionsHint')}
              </Text>
            </VStack>
            <CheckboxInput
              label={installT('allowUnsigned')}
              description={t('allowUnsignedHint')}
              value={allowUnsigned}
              onChange={setAllowUnsigned}
            />
            <CheckboxInput
              label={installT('confirmSystem')}
              description={installT('confirmSystemHint')}
              value={confirmSystem}
              onChange={setConfirmSystem}
            />
          </VStack>
        }
      >
        <Button
          label={t('installOptions')}
          variant="secondary"
          size="sm"
          icon={<Icon icon={SlidersHorizontal} size="sm" />}
        />
      </Popover>
    ) : null;

  return (
    <Toolbar
      label={t('searchLabel')}
      size="sm"
      startContent={
        desktop ? (
          <HStack gap={2} vAlign="center" wrap="wrap" width="100%">
            {searchField}
            {sourceSelector}
            {optionsControl}
          </HStack>
        ) : (
          <VStack gap={2} width="100%">
            {searchField}
            {sourceSelector}
            {optionsControl !== null ? (
              <HStack gap={2} vAlign="center" hAlign="start" wrap="wrap" width="100%">
                {optionsControl}
              </HStack>
            ) : null}
          </VStack>
        )
      }
    />
  );
}
