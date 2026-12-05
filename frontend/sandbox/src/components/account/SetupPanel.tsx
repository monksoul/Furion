'use client';

import type { ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { Languages } from 'lucide-react';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { switchLocale } from '@/lib/locale-switch';

/** 首次初始化卡片属性 */
export interface SetupPanelProps {
  /** 当前语言 */
  locale: string;
  /** 卡片正文 */
  children: ReactNode;
}

/** 首次初始化卡片 */
export function SetupPanel({ locale, children }: SetupPanelProps) {
  const t = useTranslations();

  return (
    <VStack gap={4}>
      <HStack gap={2} vAlign="start" justify="between" width="100%">
        <VStack gap={1}>
          <Heading level={1}>{t('setup.title')}</Heading>
          <Text type="supporting">{t('setup.subtitle')}</Text>
        </VStack>
        <IconButton
          label={t('commandBar.language')}
          tooltip={t('commandBar.language')}
          variant="ghost"
          size="sm"
          icon={<Icon icon={Languages} size="sm" />}
          onClick={() => switchLocale(locale)}
        />
      </HStack>
      {children}
    </VStack>
  );
}
