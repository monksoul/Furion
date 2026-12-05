'use client';

import { KeyRound, RefreshCw, Search } from 'lucide-react';
import { useTranslations } from 'next-intl';
import { HStack } from '@astryxdesign/core/HStack';
import { VStack } from '@astryxdesign/core/VStack';
import { Toolbar } from '@astryxdesign/core/Toolbar';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import type { ConfigSectionsState } from '@/components/runtime/config/use-config-sections';

/** 配置工具栏属性 */
export interface ConfigToolbarProps {
  /** 节筛选与键搜索状态 */
  sections: ConfigSectionsState;
  /** 存储形态文案 */
  storageLabel: string | null;
  /** 是否桌面宽度 */
  desktop: boolean;
  /** 重新读取配置 */
  onRefresh: () => void;
  /** 是否正在刷新 */
  isRefreshing: boolean;
}

/** 配置工具栏 */
export function ConfigToolbar({ sections, storageLabel, desktop, onRefresh, isRefreshing }: ConfigToolbarProps) {
  const t = useTranslations('runtime');
  const common = useTranslations('common');
  const searchField = (
    <TextInput
      ref={sections.searchRef}
      label={t('searchKeys')}
      isLabelHidden
      placeholder={t('searchKeys')}
      value={sections.keySearch}
      onChange={sections.setKeySearch}
      startIcon={<Icon icon={Search} size="sm" />}
      hasClear
      width={desktop ? 260 : '100%'}
      size="sm"
    />
  );
  const sectionField = (
    <Selector
      presentation="adaptive"
      label={t('section')}
      isLabelHidden
      options={sections.sectionOptions}
      value={sections.section ?? ''}
      onChange={sections.selectSection}
      width={desktop ? 200 : '100%'}
      size="sm"
    />
  );
  const storageState = (
    <HStack gap={1} vAlign="center">
      <Icon icon={KeyRound} size="sm" color="secondary" />
      <Text type="supporting">{storageLabel ?? '—'}</Text>
    </HStack>
  );
  const refreshButton = (
    <IconButton
      label={common('refresh')}
      tooltip={common('refresh')}
      variant="ghost"
      size="sm"
      isLoading={isRefreshing}
      icon={<Icon icon={RefreshCw} size="sm" />}
      onClick={onRefresh}
    />
  );

  return (
    <Toolbar
      label={common('filters')}
      size="sm"
      startContent={
        desktop ? (
          <HStack gap={2} vAlign="center" wrap="wrap" width="100%">
            {searchField}
            {sectionField}
          </HStack>
        ) : (
          <VStack gap={2} width="100%">
            {searchField}
            {sectionField}
            <HStack gap={1} vAlign="center" justify="between">
              {storageState}
              {refreshButton}
            </HStack>
          </VStack>
        )
      }
      endContent={
        desktop ? (
          <HStack gap={2} vAlign="center">
            {storageState}
            {refreshButton}
          </HStack>
        ) : undefined
      }
    />
  );
}
